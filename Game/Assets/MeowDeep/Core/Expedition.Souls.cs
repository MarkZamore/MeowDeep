using System;
using UnityEngine;

namespace MeowDeep
{
    // The floor's incubator stays active for the entire crew after a single payment.
    public sealed partial class Expedition
    {
        // Runs for every death on the host after the body has gone limp.
        void Fallen(CrewMember actor, Vector3 launch)
        {
            if (!IsSolo) SpillLoot(actor, launch);
            if (ScheduleRebirth(actor) || IsSolo) return;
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
            State.incubatorActive = false;
            State.incubatorPoint = Vector3.zero;
            State.incubatorYaw = 0f;
            foreach (var member in State.crew) ResetRebirth(member);
            foreach (var member in State.absent) ResetRebirth(member);

            static void ResetRebirth(CrewMember member)
            {
                ClearSlots(member, item => LootKinds.IsSoul(item, out _) || LootKinds.FloorOnly(item));
                member.rebirthPaid = false;
                member.rebirthPoint = Vector3.zero;
                member.rebirthYaw = member.rebirthIn = 0f;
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
            if (saved != null) saved.coins = actor.coins - price;
            entry.incubatorActive = true;
            if (IsSolo)
            {
                entry.soloIncubatorEntry = null;
                entry.soloIncubatorEntry = JsonUtility.ToJson(entry);
            }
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
            if (State.entry?.incubatorActive != true && ReadIncubatorEntry()?.floor != map.floor) return;
            var incubator = map.GetComponentInChildren<Incubator>();
            if (incubator) ActivateIncubator(incubator);
        }

        void UseIncubator(CrewMember actor, Incubator incubator)
        {
            if (!incubator || actor?.CanAct != true || State.incubatorActive || actor.coins < incubator.Price ||
                !RememberIncubator(actor, incubator.Price)) return;
            actor.SetCoins(actor.coins - incubator.Price);
            ActivateIncubator(incubator);
            Soundscape.Pickup(incubator.Cradle);
            BroadcastSoon();
        }

        void ActivateIncubator(Incubator incubator)
        {
            State.incubatorActive = true;
            State.incubatorPoint = incubator.Cradle;
            State.incubatorYaw = incubator.Facing;
            foreach (var member in State.crew)
            {
                member.rebirthPaid = true;
                if (member.hp <= 0 && member.participated) ScheduleRebirth(member);
            }
        }

        bool ScheduleRebirth(CrewMember actor)
        {
            if (!State.incubatorActive) return false;
            actor.rebirthPaid = true;
            actor.rebirthPoint = State.incubatorPoint;
            actor.rebirthYaw = State.incubatorYaw;
            if (actor.rebirthIn <= 0f) actor.rebirthIn = ActorTuning.RebirthDelay;
            State.defeatRemaining = -1;
            return true;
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
            if (member.rebirthIn > 0f) return;
            if (TryIncubatorSpot(member.rebirthPoint, member.rebirthYaw, out var point)) Revive(member, point, member.rebirthYaw);
            else member.rebirthIn = .2f;
        }

        bool TryIncubatorSpot(Vector3 cradle, float yaw, out Vector3 point)
        {
            var map = WorldMap.Current;
            const float radius = ActorTuning.CapsuleRadius;
            const float height = ActorTuning.StandingHeight;
            int scenery = Physics.DefaultRaycastLayers & ~LayerMask.GetMask("Crew");
            for (int ring = 0; ring <= 5; ring++)
            for (int side = 0; side < (ring == 0 ? 1 : 8); side++)
            {
                var candidate = cradle + Quaternion.Euler(0f, yaw + side * 45f, 0f) * Vector3.forward * (.65f * ring);
                if (!Physics.Raycast(candidate + Vector3.up * .5f, Vector3.down, out var floor, 1.1f, scenery,
                    QueryTriggerInteraction.Ignore) || floor.normal.y < .65f) continue;
                var feet = floor.point + Vector3.up * .025f;
                if (map.InPit(feet) || Array.Exists(State.crew, member => member.hp > 0 &&
                    Mathf.Abs(feet.y - member.position.y) < height &&
                    ActorTuning.Horizontal(feet - member.position).sqrMagnitude < .55f * .55f)) continue;
                if (Physics.CheckCapsule(feet + Vector3.up * radius, feet + Vector3.up * (height - radius), radius,
                    scenery, QueryTriggerInteraction.Ignore)) continue;
                point = feet;
                return true;
            }
            point = default;
            return false;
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
