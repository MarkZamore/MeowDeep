
using System;
using System.Collections.Generic;
using UnityEngine;

namespace MeowDeep
{
    internal enum TrailTarget { Chest, DroppedKey, Gate, Puzzle, Relic, Socket, HandIn, Exit, BridgeBank, Climb, Plank, Ritual, FinalLevers, BarracksDoor }

    internal readonly struct TrailGoal
    {
        internal readonly TrailTarget target;
        internal readonly int index, priority, thought;
        internal readonly Vector3 point;
        internal readonly Transform fixture;
        // Height of the point above the floor where the cat stands to reach it.
        internal readonly float lift;
        internal const float ItemLift = .25f;

        internal TrailGoal(TrailTarget target, int index, Vector3 point, int priority = 0, int thought = 0,
            Transform fixture = null, float lift = ItemLift)
        {
            this.target = target;
            this.index = index;
            this.point = point;
            this.priority = priority;
            this.thought = thought;
            this.fixture = fixture;
            this.lift = lift;
        }

        internal bool StillMatches(TrailGoal other) =>
            target == other.target && index == other.index && priority == other.priority && thought == other.thought &&
            (point - other.point).sqrMagnitude < 1.5f * 1.5f;
    }

    internal static class NavigationGoals
    {
        internal static void Collect(WorldMap map, WorldState state, CrewMember local, FloorDoor gate, List<TrailGoal> goals)
        {
            goals.Clear();
            if (state.exitOpen)
            {
                goals.Add(new TrailGoal(TrailTarget.Exit, state.floor, map.exit));
                return;
            }

            if (!KeyRules.Unlocked(state))
            {
                int carried = KeyRules.Carried(local);
                if (gate && carried + KeyRules.Count(state.gateKeys) >= KeyRules.Required(state))
                {
                    AddGate(gate, goals, 0);
                    return;
                }
                int outstanding = (KeyRules.Required(state) == 1 ? 1 : KeyRules.Both) & ~state.gateKeys;
                int missing = outstanding & ~state.keyChests;
                bool first = KeyRules.Required(state) == 1 || outstanding == KeyRules.Both && state.keyChests == 0;
                foreach (var loot in state.loot)
                    if (loot.kind == LootKinds.GateKey &&
                        KeyRules.IsKey(LootKinds.Slot(loot.kind, loot.tag), out int key) &&
                        (outstanding & (1 << key)) != 0)
                    {
                        var position = loot.loose && loot.hasSafeFloor && loot.velocity.sqrMagnitude > 2.25f
                            ? loot.safeFloor + Vector3.up * .2f : loot.position;
                        goals.Add(new TrailGoal(TrailTarget.DroppedKey, loot.id, position));
                    }
                for (int i = 0; i < map.chests.Length; ++i)
                {
                    int key = ChestRules.KeyAt(state, i);
                    if (key >= 0 && (missing & (1 << key)) != 0 && map.chests[i])
                    {
                        var chest = map.chests[i].transform;
                        goals.Add(new TrailGoal(TrailTarget.Chest, i, chest.position + Vector3.up * .48f,
                            thought: first ? 0 : 1, fixture: chest));
                    }
                }
                if (gate && carried > 0) AddGate(gate, goals, 1);
                return;
            }
            if (state.cutscenePhase == FloorCutscenePhase.Ready &&
                FloorDoor.BarracksDoor(map.gameObject.scene) is { } entrance)
            {
                goals.Add(new TrailGoal(TrailTarget.BarracksDoor, 0, BarracksFinale.Approach(entrance)));
                return;
            }
            int finalRelic = state.floor == 5 ? 6 : state.floor;
            if (state.floor == 5 && state.sockets != 31)
            {
                if (local.held is >= 1 and <= 5)
                {
                    AddSockets(map, state, goals);
                    return;
                }
                foreach (var relic in state.items)
                    if (relic.id is >= 1 and <= 5 && relic.active && string.IsNullOrEmpty(relic.owner))
                        AddPickup(map, relic, goals);
                if (goals.Count == 0) AddSockets(map, state, goals);
                return;
            }

            var item = Array.Find(state.items, relic => relic.id == finalRelic && relic.active);
            if (item == null)
            {
                // The five artifacts are in the altar: the ritual over the central pedestal gives the last one.
                if (state.floor == 5 && state.ritual != RitualRules.Done)
                    goals.Add(new TrailGoal(TrailTarget.Ritual, 6, map.key,
                        thought: state.ritual == RitualRules.Chanting ? 1 : 0, lift: AltarRitual.Lift(map.key)));
                return;
            }
            if (string.IsNullOrEmpty(item.owner)) AddPickup(map, item, goals);
            else if (state.floor == 5 && map.finalReceiver && !map.finalReceiver.Active)
                goals.Add(new TrailGoal(TrailTarget.FinalLevers, 0, map.finalReceiver.LeverPanel));
            else
            {
                var receiver = Array.Find(map.GetComponentsInChildren<Station>(), station => station.kind == StationKind.HandIn);
                goals.Add(new TrailGoal(TrailTarget.HandIn, finalRelic, map.handIn, fixture: receiver ? receiver.transform : null,
                    lift: receiver ? map.handIn.y - receiver.transform.position.y : TrailGoal.ItemLift));
            }
        }

        static void AddGate(FloorDoor gate, List<TrailGoal> goals, int priority) =>
            goals.Add(new TrailGoal(TrailTarget.Gate, 0, gate.NavigationOpening.center, priority, fixture: gate.transform));

        static void AddSockets(WorldMap map, WorldState state, List<TrailGoal> goals)
        {
            for (int i = 0; i < map.sockets.Length; ++i)
                if ((state.sockets & (1 << i)) == 0)
                    goals.Add(new TrailGoal(TrailTarget.Socket, i, map.sockets[i]));
        }

        static void AddPickup(WorldMap map, Relic relic, List<TrailGoal> goals)
        {
            var pedestal = PuzzlePedestal.Holding(relic.id, map.gameObject.scene);
            if (pedestal && PuzzlePedestal.Locks(relic))
                goals.Add(new TrailGoal(TrailTarget.Puzzle, map.floor, pedestal.Spot, fixture: pedestal.transform));
            else
            {
                var point = relic.loose && relic.hasSafeFloor && relic.velocity.sqrMagnitude > 2.25f
                    ? relic.safeFloor + Vector3.up * .35f : relic.position;
                goals.Add(new TrailGoal(TrailTarget.Relic, relic.id, point, lift: AltarRitual.Lift(point)));
            }
        }
    }
}
