using System;
using UnityEngine;

namespace MeowDeep
{
    // Incubators return fallen cats. In a crew, a fallen cat leaves its soul behind: a teammate carries the
    // soul in the paws to an incubator and pays its price. Alone, the cat pays the incubator in advance on the
    // floor. Its next death returns it to the capsule on that floor or to the saved entry from a later floor.
    public sealed partial class Expedition
    {
        // Runs for every death on the host after the body has gone limp.
        void Fallen(CrewMember actor, Vector3 launch)
        {
            if (IsSolo)
            {
                if (!actor.rebirthPaid) return;
                var entry = State.entry;
                if (!string.IsNullOrEmpty(entry?.soloIncubatorEntry))
                {
                    string previous = entry.soloIncubatorEntry;
                    entry.soloIncubatorEntry = null;
                    try { if (entryOnDisk != null) entryOnDisk = SaveEntry(entryOnDisk, entry); }
                    catch (Exception error) when (StorageFailure(error))
                    {
                        entry.soloIncubatorEntry = previous;
                        StorageMessage(error);
                        return;
                    }
                }
                actor.rebirthPaid = false;
                actor.rebirthIn = ActorTuning.RebirthDelay;
                return;
            }
            SpillLoot(actor, launch);
            RemoveSouls(actor.id);
            var soul = SpawnLoot(LootKinds.Soul, actor.id);
            if (soul == null) return;
            soul.position = DeadRelease(actor) + Vector3.up * .3f;
            soul.rotation = Quaternion.identity;
            soul.velocity = Vector3.up * 2.4f + ActorTuning.Horizontal(launch) * .25f;
            soul.spin = new Vector3(.8f, 2.5f, .4f);
            soul.loose = true;
            soul.toss++;
            BroadcastSoon();
        }

        // Every non-artifact item in the quick slots falls out of a cat that dies or leaves.
        void SpillLoot(CrewMember actor, Vector3 launch)
        {
            for (int slot = 0; slot < Hotbar.Size; slot++)
            {
                if (!LootKinds.Parse(actor.quickSlots[slot], out var kind, out var tag)) continue;
                actor.quickSlots[slot] = null;
                var loot = SpawnLoot(kind, tag);
                if (loot == null)
                {
                    if (KeyRules.IsKey(LootKinds.Slot(kind, tag), out int chest)) KeyRules.Return(State, chest);
                    continue;
                }
                float side = (slot - 1) * .9f;
                var flat = Quaternion.Euler(0, actor.yaw, 0);
                loot.position = DeadRelease(actor) + flat * new Vector3(side * .2f, .1f, 0);
                loot.rotation = flat;
                loot.velocity = flat * new Vector3(side, 1.6f, .5f) + ActorTuning.Horizontal(launch) * .3f;
                loot.spin = flat * new Vector3(2f, 1f, side);
                loot.loose = true;
                loot.toss++;
            }
            if (LootKinds.InPaws(actor) == null && actor.selectedSlot != Hotbar.Hands &&
                string.IsNullOrEmpty(actor.quickSlots[actor.selectedSlot - 1])) actor.selectedSlot = Hotbar.Hands;
            BroadcastSoon();
        }

        void RemoveSouls(string crewId)
        {
            RemoveLoot(entry => entry.kind == LootKinds.Soul && entry.tag == crewId);
            string soul = LootKinds.SoulOf(crewId);
            foreach (var member in State.crew) ClearSlots(member, item => item == soul);
            foreach (var member in State.absent) ClearSlots(member, item => item == soul);
        }

        static void ClearSlots(CrewMember member, Predicate<string> match)
        {
            for (int slot = 0; slot < Hotbar.Size; slot++)
            {
                if (member.quickSlots[slot] == null || !match(member.quickSlots[slot])) continue;
                member.quickSlots[slot] = null;
                if (member.selectedSlot == slot + 1) member.selectedSlot = Hotbar.Hands;
            }
        }

        // A new floor, the lobby or a reset of the polygon returns every cat, so souls and payments expire.
        // The lobby's test cube stays in the lobby, and gate keys stay on their floor.
        void ForgetSouls()
        {
            State.loot = Array.Empty<Loot>();
            State.nextLoot = 0;
            foreach (var member in State.crew) ResetRebirth(member);
            foreach (var member in State.absent) ResetRebirth(member);

            static void ResetRebirth(CrewMember member)
            {
                ClearSlots(member, item => LootKinds.IsSoul(item, out _) || LootKinds.FloorOnly(item));
                member.rebirthPaid = false;
                member.rebirthIn = 0;
            }
        }

        RunCheckpoint ReadIncubatorEntry()
        {
            if (!IsSolo || string.IsNullOrEmpty(State.entry?.soloIncubatorEntry)) return null;
            try
            {
                var entry = JsonUtility.FromJson<RunCheckpoint>(State.entry.soloIncubatorEntry);
                return entry != null && entry.Valid() && !entry.finished && entry.runId == State.runId &&
                    entry.floor <= State.floor && string.IsNullOrEmpty(entry.soloIncubatorEntry) ? entry : null;
            }
            catch (ArgumentException) { return null; }
        }

        bool RememberIncubator(CrewMember actor, int price)
        {
            if (State.entry == null) return true;
            var entry = JsonUtility.FromJson<RunCheckpoint>(JsonUtility.ToJson(State.entry));
            var saved = Array.Find(entry.health, member => member.id == actor.id);
            if (saved == null) return false;
            saved.coins = actor.coins - price;
            entry.soloIncubatorEntry = null;
            entry.soloIncubatorEntry = JsonUtility.ToJson(entry);
            try { if (entryOnDisk != null) entryOnDisk = SaveEntry(entryOnDisk, entry); }
            catch (Exception error) when (StorageFailure(error))
            {
                StorageMessage(error);
                return false;
            }
            State.entry = entry;
            return true;
        }

        void RestoreIncubator(WorldMap map)
        {
            if (ReadIncubatorEntry()?.floor != map.floor) return;
            var incubator = map.GetComponentInChildren<Incubator>();
            var actor = State.Find(LocalId);
            if (!incubator || actor == null || actor.hp <= 0) return;
            actor.rebirthPaid = true;
            actor.rebirthPoint = incubator.Cradle;
            actor.rebirthYaw = incubator.Facing;
        }

        void UseIncubator(CrewMember actor, Incubator incubator)
        {
            if (!incubator || actor == null || !actor.CanAct) return;
            int price = incubator.Price;
            if (IsSolo)
            {
                if (actor.rebirthPaid || actor.coins < price) return;
                if (!RememberIncubator(actor, price)) return;
                actor.SetCoins(actor.coins - price);
                actor.rebirthPaid = true;
                actor.rebirthPoint = incubator.Cradle;
                actor.rebirthYaw = incubator.Facing;
                Soundscape.Pickup(incubator.Cradle);
                BroadcastSoon();
                return;
            }
            var fallen = SoulInPaws(actor);
            if (fallen == null || fallen.hp > 0 || actor.coins < price) return;
            actor.SetCoins(actor.coins - price);
            actor.quickSlots[actor.selectedSlot - 1] = null;
            actor.selectedSlot = Hotbar.Hands;
            Revive(fallen, incubator.Cradle, incubator.Facing);
        }

        // The crew member whose soul the cat holds in its paws, if that cat is still in the crew.
        internal CrewMember SoulInPaws(CrewMember actor)
        {
            return LootKinds.IsSoul(LootKinds.InPaws(actor), out var crewId) ? State.Find(crewId) : null;
        }

        void Revive(CrewMember member, Vector3 point, float yaw)
        {
            member.hp = 100;
            member.ResetReaction();
            member.position = point;
            member.yaw = Mathf.Repeat(yaw, 360f);
            member.pitch = 0;
            member.velocity = member.knockback = Vector3.zero;
            member.flash = member.hurt = member.crouchHold = member.emoteTime = 0;
            member.carryElapsed = member.noiseTravel = 0;
            member.stamina = ActorTuning.StaminaCapacity;
            member.height = ActorTuning.StandingHeight;
            member.emote = -1;
            member.leftArm = member.rightArm = default;
            member.grounded = true;
            member.crouched = member.sprinting = member.exhausted = false;
            member.biteProtection = ActorTuning.RebirthProtection;
            member.rebirthIn = 0;
            RemoveSouls(member.id);
            controls.Remove(member.id);
            State.defeatRemaining = -1;
            Soundscape.Pickup(point);
            BroadcastSoon();
        }

        void TickRebirth(CrewMember member, float dt)
        {
            if (member.hp > 0 || member.rebirthIn <= 0) return;
            member.rebirthIn = Mathf.Max(0, member.rebirthIn - dt);
            if (member.rebirthIn == 0) Revive(member, member.rebirthPoint, member.rebirthYaw);
        }

        bool DeveloperInWorld(string playerId, out CrewMember actor)
        {
            actor = State.Find(playerId);
            return IsHost && RadioLink.CanAdvance && !State.transitioning && actor != null && actor.dev &&
                State.phase == "Dungeon";
        }

        public string CheatCoins(string playerId, int coins)
        {
            if (!DeveloperInWorld(playerId, out var actor)) return "Требуются права разработчика в активной локации.";
            actor.SetCoins(Mathf.Max(0, coins));
            BroadcastSoon();
            return "Монет: " + actor.coins + ".";
        }

        // Places the incubator prefab two metres ahead, facing the cat. Only the host's scene gets it.
        public string CheatIncubator(string playerId)
        {
            if (!DeveloperInWorld(playerId, out var actor) || !InScene) return "Требуются права разработчика в активной локации.";
            var prefab = Resources.Load<GameObject>("MeowDeep/Incubator");
            if (!prefab) return "Префаб Resources/MeowDeep/Incubator не найден.";
            var ahead = Quaternion.Euler(0, actor.yaw, 0) * Vector3.forward;
            var spot = actor.position + ahead * 2.2f;
            if (Physics.Raycast(spot + Vector3.up * 1.5f, Vector3.down, out var ground, 4f,
                Physics.DefaultRaycastLayers & ~LayerMask.GetMask("Crew"), QueryTriggerInteraction.Ignore))
                spot.y = ground.point.y;
            var capsule = Instantiate(prefab, spot, Quaternion.LookRotation(-ahead), WorldMap.Current.transform);
            capsule.name = prefab.name + " (dev)";
            var incubator = capsule.GetComponentInChildren<Incubator>();
            return incubator ? "Инкубатор поставлен, цена " + incubator.Price + "." : "У префаба нет компонента Incubator.";
        }
    }
}
