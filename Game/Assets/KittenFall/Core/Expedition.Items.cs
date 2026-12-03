using System;
using UnityEngine;

namespace MeowDeep
{
    public static class RelicRules
    {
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
            if ((world.floor != 5 && world.floor != 6) || socket < 0 || socket >= 5 ||
                !Held(actor, item) || item.id < 1 || item.id > 5) return false;
            int place = 1 << socket;
            int part = 1 << (item.id - 1);
            if ((world.sockets & place) != 0 || (fusedParts & part) != 0) return false;
            world.sockets |= place;
            fusedParts |= part;
            Consume(actor, item);
            if (fusedParts == 31) Array.Find(world.items, entry => entry.id == 6).active = true;
            return true;
        }

        public static bool Offer(WorldState world, CrewMember actor, Relic item)
        {
            if (world.exitOpen || !Held(actor, item)) return false;
            bool assembling = world.floor == 5 || world.floor == 6;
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
                    position = id == 6 ? map.key : i < map.parts.Length ? map.parts[i] : map.handIn
                };
            }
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
            if (!RelicRules.Take(actor, item)) return;
            if (State.floor == 5 && id == 5) State.finalArtifactTaken = true;
            actor.carryElapsed = 0;
            Soundscape.Pickup(item.position);
            if (id == 2) Ring(item, actor);
            item.position = InHands(actor);
            BroadcastSoon();
        }

        static Vector3 InHands(CrewMember actor)
        {
            return CrewMotion.Eyes(actor) + CrewMotion.Look(actor) * new Vector3(.21f, -.24f, .52f);
        }

        public void Drop(string id)
        {
            if (!IsHost || !RadioLink.CanAdvance) return;
            var actor = State.Find(id);
            if (actor != null) DropHeldItem(actor);
        }

        void DropHeldItem(CrewMember actor)
        {
            if (actor.held == 0) return;
            var item = Item(actor.held);
            if (item == null || item.owner != actor.id) return;
            bool inScene = !waitingForMap && WorldMap.Current && WorldMap.Current.floor == State.floor;
            Vector3 dir = Quaternion.Euler(0, actor.yaw, 0) * Vector3.forward;
            Vector3 start = actor.position + Vector3.up * .4f;
            float clearance = .6f;
            if (inScene && Physics.SphereCast(start, .12f, dir, out var wall, clearance, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore)) clearance = Mathf.Max(0, wall.distance - .03f);
            Vector3 spot = start + dir * clearance;
            Vector3 ground = actor.position;
            if (inScene && Physics.Raycast(spot, Vector3.down, out var floor, 3, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore) && floor.normal.y > .5f)
                ground = floor.point;
            item.position = ground + Vector3.up * .16f;
            item.owner = "";
            actor.held = 0;
            actor.carryElapsed = 0;
            if (inScene) CrewMotion.Noise(ground, 9);
            BroadcastSoon();
        }

        bool Pass(CrewMember from, CrewMember to)
        {
            if (State.phase != "Lab" || to == null || !from.CanAct || !to.CanAct ||
                to.held != 0 || from.held == 0 || CrewMotion.AimedPartner(from) != to) return false;
            var item = Item(from.held);
            if (item == null || !item.active || item.owner != from.id) return false;
            from.held = 0;
            to.held = item.id;
            to.selectedSlot = Hotbar.Hands;
            item.owner = to.id;
            item.position = InHands(to);
            from.carryElapsed = 0;
            to.carryElapsed = 0;
            if (item.id == 2) Ring(item, to);
            BroadcastSoon();
            return true;
        }

        public void Interact(string id)
        {
            if (!IsHost || !RadioLink.CanAdvance || State.transitioning) return;
            var actor = State.Find(id);
            if (actor == null || !actor.CanAct) return;
            var target = CrewMotion.Aim(actor);
            if (!target)
            {
                if (actor.held != 0 && State.phase == "Lab") Pass(actor, CrewMotion.AimedPartner(actor));
                return;
            }
            if (State.phase == "Lobby")
            {
                if (id == LocalId && target.kind == StationKind.Slots)
                {
                    shown.Clear();
                    PanelRequested?.Invoke("Slots");
                }
                else if (id == LocalId && target.kind == StationKind.Color) PanelRequested?.Invoke("Colors");
                return;
            }
            if (State.phase != "Dungeon" && State.phase != "Lab") return;
            switch (target.kind)
            {
                case StationKind.Chest:
                    if (ExpeditionChest.Open(State, actor, target.index, WorldMap.Current.chestSpots.Length,
                        EncounterDirector.WakeMimic)) BroadcastSoon();
                    break;
                case StationKind.Key:
                case StationKind.Part:
                    Pick(actor, target.index);
                    break;
                case StationKind.Socket:
                    if (RelicRules.Fuse(State, actor, Item(actor.held), target.index, ref State.fusedParts))
                    { actor.carryElapsed = 0; BroadcastSoon(); }
                    break;
                case StationKind.HandIn:
                    if (RelicRules.Offer(State, actor, Item(actor.held)))
                    { actor.carryElapsed = 0; BroadcastSoon(); }
                    break;
            }
        }

        void ApplyRelicEffect(CrewMember actor, float dt)
        {
            var item = Item(actor.held);
            if (item == null || item.owner != actor.id) return;
            item.position = InHands(actor);
            float interval;
            switch (item.id)
            {
                case 1: interval = 6; break;
                case 2: interval = 1.1f; break;
                case 5: interval = 4; break;
                default: return;
            }
            float elapsed = actor.carryElapsed + dt;
            if (elapsed + .00005f < interval) { actor.carryElapsed = elapsed; return; }
            actor.carryElapsed = Mathf.Max(0, elapsed - interval);
            if (item.id == 1) Damage(actor.id, 10);
            else if (item.id == 2) Ring(item, actor);
            else actor.flash = 3;
        }

        public string CheatArtifact(string playerId, string action, string argument)
        {
            var actor = State.Find(playerId);
            if (!IsHost || !RadioLink.CanAdvance || State.transitioning || actor == null || !actor.dev ||
                (State.phase != "Lab" && State.phase != "Dungeon")) return "Требуются права разработчика в активной локации.";
            action = (action ?? "").Trim().ToLowerInvariant();
            argument = (argument ?? "").Trim();
            int id = Array.IndexOf(relicNames, argument.ToLowerInvariant());
            switch (action)
            {
                case "clear":
                    foreach (var person in State.crew) person.held = 0;
                    foreach (var sample in State.items) { sample.active = false; sample.owner = ""; }
                    State.sockets = State.fusedParts = 0;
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
                        sample.active = true;
                    }
                    break;
                case "pass":
                    if (!Pass(actor, State.Find(argument))) return "Напарник должен быть в прицеле со свободными руками.";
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
