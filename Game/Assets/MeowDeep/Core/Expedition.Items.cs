using System;
using UnityEngine;

namespace MeowDeep
{
    public static class RelicRules
    {
        internal const float BlindDuration = 2f;

        internal static float EffectInterval(int id) => id switch
        {
            1 => 6f,
            2 => 1.1f,
            5 => 6f,
            _ => 0f
        };

        public static bool Take(CrewMember actor, Relic item)
        {
            if (actor == null || actor.hp <= 0 || actor.held != 0 || item == null ||
                !item.active || !string.IsNullOrEmpty(item.owner)) return false;
            actor.held = item.id;
            actor.selectedSlot = Hotbar.Hands;
            item.owner = actor.id;
            return true;
        }

        static bool Held(CrewMember actor, Relic item) =>
            actor != null && actor.hp > 0 && item != null && item.active &&
            item.owner == actor.id && item.id == actor.held;

        static void Consume(CrewMember actor, Relic item)
        {
            actor.held = 0;
            item.owner = "";
            item.active = false;
        }

        public static bool Fuse(WorldState world, CrewMember actor, Relic item, int socket, ref int fusedParts)
        {
            if (world.floor != 5 || socket < 0 || socket >= 5 ||
                !Held(actor, item) || item.id < 1 || item.id > 5) return false;
            int place = 1 << socket;
            int part = 1 << (item.id - 1);
            if ((world.sockets & place) != 0 || (fusedParts & part) != 0) return false;
            world.sockets |= place;
            fusedParts |= part;
            // The fifth artifact wakes the altar. The last artifact appears after its ritual (RitualRules).
            Consume(actor, item);
            return true;
        }

        public static bool Offer(WorldState world, CrewMember actor, Relic item)
        {
            if (world.exitOpen || !Held(actor, item)) return false;
            bool assembling = world.floor == 5;
            if (world.floor == 0 || item.id != (assembling ? 6 : world.floor)) return false;
            if (assembling && world.sockets != 31) return false;
            Consume(actor, item);
            if (!assembling) world.delivered |= 1 << (item.id - 1);
            world.exitOpen = true;
            return true;
        }
    }

    public sealed partial class Expedition
    {
        static readonly string[] relicNames = { "", "hot", "noisy", "voice", "heavy", "flash", "key" };

        internal void UseItemInPaws(CrewMember actor)
        {
            if (!LootKinds.Parse(LootKinds.InPaws(actor), out var kind, out var tag)) return;
            if (kind == LootKinds.Potion && actor.hp < CrewMember.MaxHealth)
            {
                actor.hp = Mathf.Min(CrewMember.MaxHealth, actor.hp + 40);
                actor.quickSlots[actor.selectedSlot - 1] = null;
                actor.selectedSlot = Hotbar.Hands;
                BroadcastSoon();
            }
            if (kind == LootKinds.Club && actor.clubRecovery <= 0)
            {
                int hits = LootKinds.Remaining(tag.AsSpan(), LootKinds.ClubHits);
                if (hits == 0)
                {
                    LootKinds.WearInPaws(actor, kind, 0);
                    BroadcastSoon();
                    return;
                }
                actor.clubRecovery = ActorTuning.ClubRecovery;
                if (WatcherBrain.StunInFrontOf(actor)) LootKinds.WearInPaws(actor, kind, hits - 1);
                CrewMotion.Noise(actor.position, 3f);
                BroadcastSoon();
            }
        }

        internal static bool WearLanterns(WorldState state, float dt)
        {
            int spent = Mathf.RoundToInt(dt * LootKinds.LanternUnitsPerSecond);
            if (spent <= 0) return false;
            bool anyBroken = false, looseBroken = false;
            foreach (var actor in state.crew)
            {
                if (!actor.CanAct || actor.held != 0 || actor.selectedSlot == Hotbar.Hands ||
                    !LootKinds.TryLantern(actor.quickSlots[actor.selectedSlot - 1], out int remaining)) continue;
                LootKinds.WearInPaws(actor, LootKinds.Lantern, remaining - spent);
                anyBroken |= remaining <= spent;
            }
            foreach (var loot in state.loot)
            {
                if (loot.kind != LootKinds.Lantern) continue;
                int left = LootKinds.Remaining(loot.tag.AsSpan(), LootKinds.LanternSeconds * LootKinds.LanternUnitsPerSecond) - spent;
                loot.tag = LootKinds.DurabilityTag(Mathf.Max(0, left));
                looseBroken |= left <= 0;
            }
            if (looseBroken) state.loot = Array.FindAll(state.loot, item => item.kind != LootKinds.Lantern || item.tag != "0");
            return anyBroken || looseBroken;
        }

        void CreateItems(WorldMap map)
        {
            State.fusedParts = 0;
            if (map.floor < 1) { State.items = Array.Empty<Relic>(); return; }
            State.items = new Relic[6];
            for (int i = 0; i < 6; i++)
            {
                int id = i + 1;
                bool offered = i < 4 && (State.delivered & (1 << i)) != 0;
                bool available = map.floor < 5 ? id == map.floor : offered || id == 5;
                State.items[i] = new Relic
                {
                    id = id, active = available,
                    position = Home(map, id)
                };
            }
        }

        // Where an artifact rests at the start of the floor and returns when lost: a puzzle pedestal of the
        // scene that holds it, otherwise the spot of the floor art.
        internal static Vector3 Home(WorldMap map, int id)
        {
            var pedestal = PuzzlePedestal.Holding(id, map.gameObject.scene);
            if (pedestal) return pedestal.Spot;
            return id == 6 ? map.key : id - 1 < map.parts.Length ? map.parts[id - 1] : map.handIn;
        }

        Relic Item(int id) => Array.Find(State.items, value => value.id == id);

        static void Ring(Relic bell, CrewMember carrier)
        {
            bell.bellPulse++;
            CrewMotion.Noise(carrier.position, 12);
        }

        void Pick(CrewMember actor, int id)
        {
            var item = Item(id);
            // An artifact on the pedestal of an unsolved puzzle stays under its cover.
            if (PuzzlePedestal.Locks(item) || !RelicRules.Take(actor, item)) return;
            if (State.floor == 5 && id == 5) State.finalArtifactTaken = true;
            if (BarracksFinale.BeginPickup(State, id))
                EncounterDirector.For(WorldMap.Current)?.RetireKing(State);
            actor.carryElapsed = 0;
            Soundscape.Pickup(item.position);
            if (id == 2) Ring(item, actor);
            item.loose = false;
            item.velocity = item.spin = Vector3.zero;
            item.position = InHands(actor);
            BroadcastSoon();
        }

        static Vector3 InHands(CrewMember actor)
        {
            // In front of the face, where the first-person camera shows the paws.
            return CrewMotion.Face(actor) + CrewMotion.Look(actor) * new Vector3(.21f, -.24f, .52f);
        }

        bool InScene => !waitingForMap && WorldMap.Current && WorldMap.Current.floor == State.floor;

        // The paws, moved back toward the eyes when a wall is closer than the outstretched paws.
        Vector3 ReleasePoint(CrewMember actor, float radius)
        {
            Vector3 eyes = CrewMotion.Eyes(actor), paws = InHands(actor);
            if (!InScene) return paws;
            Vector3 reach = paws - eyes;
            float length = reach.magnitude;
            if (length > .001f && Physics.SphereCast(eyes, radius, reach / length, out var wall, length,
                Physics.DefaultRaycastLayers & ~LayerMask.GetMask("Crew"), QueryTriggerInteraction.Ignore))
                return eyes + reach / length * Mathf.Max(0f, wall.distance - .02f);
            return paws;
        }

        // Q: the item slips out of the paws and falls in front of the cat.
        public void Drop(string id)
        {
            if (!IsHost || !RadioLink.CanAdvance || State.phase == "Lobby") return;
            var actor = State.Find(id);
            if (actor == null) return;
            if (actor.held != 0) DropHeldItem(actor, Vector3.zero);
            else ReleaseFromPaws(actor, Vector3.zero, false);
        }

        // Q held and released: the longer the charge, the faster and farther the throw and the more stamina
        // it takes. A tired cat throws only as hard as its stamina pays for.
        public void Toss(string id, float charge)
        {
            if (!IsHost || !RadioLink.CanAdvance || State.phase == "Lobby" || !Finite(charge)) return;
            var actor = State.Find(id);
            if (actor == null || !actor.CanAct || LootKinds.PawsEmpty(actor)) return;
            bool heavy = actor.held == 4;
            charge = ActorTuning.AffordableToss(charge, actor.stamina, heavy);
            var aim = CrewMotion.Look(actor) * Vector3.forward;
            var throwVelocity = aim * ActorTuning.TossSpeed(charge, heavy) +
                Vector3.up * Mathf.Lerp(ActorTuning.TossMinLift, ActorTuning.TossMaxLift, charge) * (heavy ? ActorTuning.TossHeavyShare : 1f);
            bool thrown;
            if (actor.held != 0)
            {
                var item = Item(actor.held);
                thrown = item != null;
                if (thrown) Release(actor, item, throwVelocity, true, .16f);
            }
            else thrown = ReleaseFromPaws(actor, throwVelocity, true);
            if (thrown) ActorTuning.Spend(ref actor.stamina, ActorTuning.TossCost(charge, heavy));
        }

        void DropHeldItem(CrewMember actor, Vector3 extra)
        {
            if (actor.held == 0) return;
            var item = Item(actor.held);
            if (item == null || item.owner != actor.id) return;
            Release(actor, item, extra, false, .16f);
        }

        void Release(CrewMember actor, Relic item, Vector3 velocity, bool thrown, float radius)
        {
            item.owner = "";
            actor.held = 0;
            actor.carryElapsed = 0;
            Launch(item, actor, velocity, thrown, radius);
        }

        // Gives a released item its first pose and velocity. The host's item physics picks it up from here.
        void Launch(PhysicalItem item, CrewMember actor, Vector3 velocity, bool thrown, float radius)
        {
            var flat = Quaternion.Euler(0, actor.yaw, 0);
            var carried = ActorTuning.Horizontal(actor.velocity) + actor.knockback;
            if (WorldMap.Current && WorldMap.Current.HasPits &&
                UnityEngine.AI.NavMesh.SamplePosition(actor.position, out var ground, 1f, UnityEngine.AI.NavMesh.AllAreas))
            {
                item.safeFloor = ground.position;
                item.hasSafeFloor = true;
            }
            item.position = actor.hp > 0 ? ReleasePoint(actor, radius) : DeadRelease(actor);
            item.rotation = flat;
            item.velocity = velocity + carried * (thrown ? .6f : 1f) +
                (thrown ? Vector3.zero : flat * new Vector3(0, .35f, ActorTuning.DropForward));
            // A thrown item turns end over end; a dropped one only wobbles.
            item.spin = flat * new Vector3(thrown ? 7f : 1.6f, thrown ? 1.2f : .6f, 0);
            item.loose = true;
            item.toss++;
            BroadcastSoon();
        }

        static Vector3 DeadRelease(CrewMember actor)
        {
            var view = ActorStage.Body(actor);
            return (view ? view.BodyCenter : actor.position + Vector3.up * .4f) + Vector3.up * .15f;
        }

        // The item in the selected quick slot leaves the inventory and becomes a loose item.
        bool ReleaseFromPaws(CrewMember actor, Vector3 velocity, bool thrown)
        {
            string slot = LootKinds.InPaws(actor);
            if (slot == null || !LootKinds.Parse(slot, out var kind, out var tag)) return false;
            var loot = SpawnLoot(kind, tag);
            if (loot == null) return false;
            actor.quickSlots[actor.selectedSlot - 1] = null;
            actor.selectedSlot = Hotbar.Hands;
            Launch(loot, actor, velocity, thrown, LootKinds.Find(kind).radius);
            return true;
        }

        Loot SpawnLoot(string kind, string tag)
        {
            if (State.loot.Length >= LootKinds.MaxLoose) return null;
            var loot = new Loot { id = ++State.nextLoot, kind = kind, tag = tag ?? "" };
            Array.Resize(ref State.loot, State.loot.Length + 1);
            State.loot[State.loot.Length - 1] = loot;
            return loot;
        }

        Loot FindLoot(int id) => Array.Find(State.loot, entry => entry.id == id);

        // A loose practice item returns to safe footing if it falls out of the world.
        static void RestTestCube(Loot cube, WorldMap map)
        {
            var spot = map.spawns.Length > 0 ? map.spawns[0] : map.transform.position;
            if (Physics.Raycast(spot + Vector3.up * 2f, Vector3.down, out var ground, 4f,
                Physics.DefaultRaycastLayers & ~LayerMask.GetMask("Crew"), QueryTriggerInteraction.Ignore))
                spot = ground.point;
            cube.position = spot + Vector3.up * (LootKinds.Find(LootKinds.TestCube).radius + .02f);
            cube.rotation = Quaternion.Euler(0, 30, 0);
            cube.velocity = cube.spin = Vector3.zero;
            cube.loose = true;
            cube.toss++;
        }

        void RemoveLoot(Predicate<Loot> match)
        {
            if (Array.Exists(State.loot, match)) State.loot = Array.FindAll(State.loot, entry => !match(entry));
        }

        // E on a loose item: it goes into the first free quick slot, and into the paws if they are empty.
        bool PickLoot(CrewMember actor, int id)
        {
            var loot = FindLoot(id);
            int slot = Hotbar.FreeSlot(actor);
            if (loot == null || slot == 0) return false;
            actor.quickSlots[slot - 1] = LootKinds.Slot(loot.kind, loot.tag);
            if (actor.held == 0) actor.selectedSlot = slot;
            RemoveLoot(entry => entry.id == id);
            Soundscape.Pickup(loot.position);
            BroadcastSoon();
            return true;
        }

        void UseChest(CrewMember actor, Station target)
        {
            int index = target.index;
            if (!ChestRules.Opened(State, index))
            {
                if (ChestRules.Open(State, actor, index, EncounterDirector.WakeMimic))
                {
                    if (index == State.mimicChestIndex && WorldMap.Current.chests[index])
                        WorldMap.Current.chests[index].RevealMimic();
                    BroadcastSoon();
                }
                return;
            }
            int key = ChestRules.KeyAt(State, index);
            bool took = key >= 0 && KeyRules.KeyShown(State, key, true) ? KeyRules.Take(State, actor, key, true) :
                ChestRules.ClaimGear(State, actor, index);
            if (!took) return;
            Soundscape.Pickup(target.transform.position);
            BroadcastSoon();
        }

        // E at the gate: the cat puts in the keys it carries, and the gate opens once both are in.
        void UseGate(CrewMember actor, Station target)
        {
            bool changed = KeyRules.Insert(State, actor) > 0;
            if (changed) Soundscape.Pickup(target.transform.position);
            if (KeyRules.Unlocked(State) && !State.gateOpen) State.gateOpen = changed = true;
            if (changed) BroadcastSoon();
        }

        // The host sends a lost item back: an artifact to its cradle, a soul to the body it came from,
        // a gate key to its chest.
        internal void Recover(PhysicalItem item)
        {
            if (!IsHost || WorldMap.Current == null) return;
            if (item is Relic relic)
            {
                relic.position = Home(WorldMap.Current, relic.id);
                relic.rotation = Quaternion.identity;
                relic.loose = false;
            }
            else if (item is Loot { kind: LootKinds.TestCube } cube)
            {
                RestTestCube(cube, WorldMap.Current);
                BroadcastSoon();
                return;
            }
            else if (item is Loot { kind: LootKinds.GateKey } key)
            {
                RemoveLoot(entry => entry == key);
                if (KeyRules.IsKey(LootKinds.Slot(key.kind, key.tag), out int chest)) KeyRules.Return(State, chest);
                BroadcastSoon();
                return;
            }
            else if (item is Loot loot)
            {
                var owner = loot.kind == LootKinds.Soul ? State.Find(loot.tag) : null;
                if (owner == null) { RemoveLoot(entry => entry == loot); BroadcastSoon(); return; }
                loot.position = DeadRelease(owner) + Vector3.up * .4f;
                loot.rotation = Quaternion.identity;
            }
            item.velocity = item.spin = Vector3.zero;
            item.toss++;
            BroadcastSoon();
        }

        // Called by the host's item physics when a body strikes something hard enough to be heard.
        internal void Thud(PhysicalItem item, Vector3 at, float speed)
        {
            if (!IsHost) return;
            item.thud++;
            CrewMotion.Noise(at, Mathf.Clamp(speed * 1.6f, 3f, ActorTuning.DropNoise));
        }

        // Store the cushion contact and facing in the snapshot so a guest can place each fused relic independently.
        static void SeatRelic(Relic relic, Station socket)
        {
            relic.position = socket.transform.position;
            var seat = socket.kind == StationKind.HandIn ? socket.transform.Find("Halo") : socket.transform;
            if (seat && seat.TryGetComponent<Renderer>(out var cushion))
            {
                var bounds = cushion.bounds;
                relic.position = new Vector3(bounds.center.x, bounds.max.y, bounds.center.z);
            }
            relic.rotation = Quaternion.identity;
            var map = socket.GetComponentInParent<WorldMap>();
            if (!map || map.sockets.Length < 2) return;
            var center = Vector3.zero;
            foreach (var point in map.sockets) center += point;
            var outward = Vector3.ProjectOnPlane(relic.position - center / map.sockets.Length, Vector3.up).normalized;
            if (outward == Vector3.zero) return;
            // The face is local -Z. Leave room for the seal on the inner side of the cushion.
            relic.position += outward * .08f;
            relic.rotation = Quaternion.LookRotation(-outward, Vector3.up);
        }

        public void Interact(string id)
        {
            if (!IsHost || !RadioLink.CanAdvance || State.transitioning || BarracksFinale.Playing(State)) return;
            var actor = State.Find(id);
            if (actor == null || !actor.CanAct) return;
            var target = CrewMotion.Aim(actor);
            if (!target) return;
            if (State.phase == "Lobby")
            {
                if (target.kind == StationKind.Loot) PickLoot(actor, target.index);
                else if (id == LocalId && target.kind == StationKind.Departure) Depart();
                else if (id == LocalId && target.kind == StationKind.Slots)
                {
                    shown.Clear();
                    PanelRequested?.Invoke("Slots");
                }
                return;
            }
            // Doors are not used with the key: the paws push and pull their leaves (ReachArms).
            if (State.phase == VoiceRoom.Phase && target.kind == StationKind.Gate)
            {
                // The test room has no keys: the gate obeys the same words as by voice.
                if (target.GetComponent<FloorDoor>() is FloorDoor fixture)
                    fixture.Obey(State, State.gateOpen ? VoiceCommand.Lower : VoiceCommand.Raise, actor);
                BroadcastSoon();
                return;
            }
            if (State.phase != "Dungeon") return;
            switch (target.kind)
            {
                case StationKind.Gate:
                    UseGate(actor, target);
                    break;
                case StationKind.Chest:
                    UseChest(actor, target);
                    break;
                case StationKind.Key:
                case StationKind.Part:
                    Pick(actor, target.index);
                    break;
                case StationKind.Loot:
                    PickLoot(actor, target.index);
                    break;
                case StationKind.Incubator:
                    UseIncubator(actor, target.GetComponentInParent<Incubator>());
                    break;
                case StationKind.Vane:
                    var vane = target.GetComponentInParent<WeatherVane>();
                    if (vane && vane.Turn()) BroadcastSoon();
                    break;
                case StationKind.Socket:
                    var held = Item(actor.held);
                    if (RelicRules.Fuse(State, actor, held, target.index, ref State.fusedParts))
                    {
                        SeatRelic(held, target);
                        actor.carryElapsed = 0;
                        BroadcastSoon();
                    }
                    break;
                case StationKind.FinalLever:
                    if (target.TryGetComponent(out FinalLever lever)) lever.Toggle();
                    break;
                case StationKind.HandIn:
                    if (KeyRules.Unlocked(State) && FinalReceiver.Allows(target, State) &&
                        RelicRules.Offer(State, actor, Item(actor.held)))
                    {
                        if (State.floor < 5) SeatRelic(Item(State.floor), target);
                        actor.carryElapsed = 0;
                        BroadcastSoon();
                    }
                    break;
            }
        }

        void ApplyRelicEffect(CrewMember actor, float dt)
        {
            var item = Item(actor.held);
            if (item == null || item.owner != actor.id) return;
            item.position = InHands(actor);
            float interval = RelicRules.EffectInterval(item.id);
            if (interval <= 0f) return;
            float elapsed = actor.carryElapsed + dt;
            if (elapsed + .00005f < interval) { actor.carryElapsed = elapsed; return; }
            actor.carryElapsed = Mathf.Max(0, elapsed - interval);
            if (item.id == 1) Damage(actor.id, 10);
            else if (item.id == 2) Ring(item, actor);
            else
            {
                actor.flash = RelicRules.BlindDuration;
                BroadcastSoon();
            }
        }

        public string CheatArtifact(string playerId, string action, string argument)
        {
            var actor = State.Find(playerId);
            if (!IsHost || !RadioLink.CanAdvance || State.transitioning || actor == null || !actor.dev ||
                State.phase != "Dungeon") return "Требуются права разработчика в активной локации.";
            action = (action ?? "").Trim().ToLowerInvariant();
            argument = (argument ?? "").Trim();
            int id = Array.IndexOf(relicNames, argument.ToLowerInvariant());
            switch (action)
            {
                case "clear":
                    foreach (var person in State.crew) person.held = 0;
                    foreach (var sample in State.items) { sample.active = sample.loose = false; sample.owner = ""; }
                    State.sockets = State.fusedParts = 0;
                    RitualRules.Reset(State);
                    State.exitOpen = false;
                    foreach (var person in State.crew) person.carryElapsed = 0;
                    break;
                case "spawn":
                    bool all = argument.Equals("all", StringComparison.OrdinalIgnoreCase);
                    if (!all && (id < 1 || id > 5)) return "Виды: all, hot, noisy, voice, heavy, flash.";
                    var facing = Quaternion.Euler(0, actor.yaw, 0);
                    foreach (var sample in State.items)
                    {
                        if (sample.id == 6 || (!all && sample.id != id) || !string.IsNullOrEmpty(sample.owner) ||
                            (State.fusedParts & (1 << (sample.id - 1))) != 0) continue;
                        float lateral = all ? (sample.id - 3) * .42f : 0;
                        Vector3 ahead = actor.position + facing * new Vector3(lateral, .7f, 1.2f);
                        sample.position = Physics.Raycast(ahead, Vector3.down, out var ground, 2,
                            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                            ? ground.point + Vector3.up * .18f : ahead;
                        sample.rotation = Quaternion.identity;
                        sample.velocity = sample.spin = Vector3.zero;
                        sample.loose = false;
                        sample.active = true;
                    }
                    break;
                case "drop":
                    if (actor.held == 0) return "В руках ничего нет.";
                    Drop(playerId);
                    break;
                case "take":
                case "fuse":
                case "exit":
                    var target = CrewMotion.Aim(actor);
                    if (!target) return "Наведите прицел на доступную цель.";
                    if (action == "take" && ((target.kind != StationKind.Part && target.kind != StationKind.Key) || target.index != id) ||
                        action == "fuse" && target.kind != StationKind.Socket || action == "exit" && target.kind != StationKind.HandIn)
                        return "Цель не подходит для действия.";
                    int before = actor.held;
                    Interact(playerId);
                    if (before == actor.held) return "Предмет, гнездо или узел недоступны.";
                    break;
                default: return "Неизвестная команда артефакта.";
            }
            BroadcastSoon();
            return "Готово.";
        }
    }
}
