
using System;
using UnityEngine;
using UnityEngine.AI;

namespace MeowDeep
{
    internal static class BarracksFinale
    {
        internal const string RedDoor = "F05_door_0220", OuterDoor = "F05_door_0219";
        internal const string Clip = "MeowCinema/RatKing";
        internal const float Duration = 24f, OpeningTime = .6f, ViewYaw = 90f;
        internal static bool Armed(WorldState state) => state != null && state.barracksScene != BarracksScene.Locked;
        internal static bool Playing(WorldState state) => state?.barracksScene == BarracksScene.Playing;
        internal static bool BeginPickup(WorldState state, int itemId)
        {
            if (state.floor != 5 || itemId != 6 || Armed(state)) return false;
            state.barracksScene = BarracksScene.Ready;
            return true;
        }

        internal static Vector3 Approach(FloorDoor door) =>
            new Vector3(door.NavigationOpening.center.x - 1.1f, door.NavigationOpening.min.y, door.NavigationOpening.center.z);

        internal static bool Near(FloorDoor door, Vector3 feet)
        {
            var approach = Approach(door);
            var delta = feet - approach;
            return delta.x >= -.9f && delta.x <= 1.25f && Mathf.Abs(delta.z) <= .85f && Mathf.Abs(delta.y) < 1f;
        }

        internal static CrewMember Witness(WorldState state, FloorDoor door)
        {
            if (state.barracksScene != BarracksScene.Ready || !door || door.Angle < .999f) return null;
            CrewMember first = null;
            foreach (var cat in state.crew)
                if (cat.CanAct && cat.grounded && Near(door, cat.position) && (first == null || cat.index < first.index))
                    first = cat;
            return first;
        }

        internal static bool Start(WorldState state, string witness)
        {
            if (state.barracksScene != BarracksScene.Ready || string.IsNullOrEmpty(witness)) return false;
            state.barracksWitness = witness;
            state.barracksTime = Duration;
            state.barracksScene = BarracksScene.Playing;
            return true;
        }

        internal static bool Advance(WorldState state, float elapsed)
        {
            if (!Playing(state)) return false;
            state.barracksTime = Mathf.Max(0f, state.barracksTime - elapsed);
            if (state.barracksTime > .001f) return false;
            state.barracksTime = 0f;
            state.barracksScene = BarracksScene.Seen;
            return true;
        }

        internal static void Reset(WorldState state)
        {
            state.barracksScene = BarracksScene.Locked;
            state.barracksTime = 0f;
            state.barracksWitness = "";
        }

        internal static bool Valid(WorldState state)
        {
            if (!float.IsFinite(state.barracksTime) || state.barracksTime < 0f || state.barracksTime > Duration ||
                state.barracksWitness == null || state.barracksWitness.Length > 128) return false;
            return state.barracksScene switch
            {
                BarracksScene.Locked => state.barracksTime == 0f && state.barracksWitness.Length == 0,
                BarracksScene.Ready => state.floor == 5 && state.barracksTime == 0f && state.barracksWitness.Length == 0,
                BarracksScene.Playing => state.floor == 5 && state.barracksTime > 0f && state.barracksWitness.Length > 0,
                BarracksScene.Seen => state.floor == 5 && state.barracksTime == 0f && state.barracksWitness.Length > 0,
                _ => false
            };
        }

        internal static bool FindLanding(FloorDoor door, WorldMap map, out Vector3 feet)
        {
            Bounds opening = door.NavigationOpening;
            Vector3 center = new Vector3(opening.center.x, opening.min.y, opening.center.z);
            const float radius = ActorTuning.CapsuleRadius;
            for (int depth = 0; depth < 5; depth++)
            for (int side = 0; side < 5; side++)
            {
                float offset = ((side + 1) / 2) * (side % 2 == 0 ? -1f : 1f) * .58f;
                var marker = center + new Vector3(1.22f + depth * .48f, 0f, offset);
                if (!NavMesh.SamplePosition(marker, out var hit, .45f, NavMesh.AllAreas) ||
                    hit.position.x <= opening.max.x + radius || map.InPit(hit.position)) continue;
                Vector3 lower = hit.position + Vector3.up * (radius + .07f);
                Vector3 upper = hit.position + Vector3.up * (ActorTuning.StandingHeight - radius + .07f);
                if (Physics.CheckCapsule(lower, upper, radius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    continue;
                feet = hit.position;
                return true;
            }
            feet = default;
            return false;
        }
    }

    public enum BarracksScene { Locked, Ready, Playing, Seen }

    public sealed partial class Expedition
    {
        bool SimulateBarracksScreen(WorldMap map, float dt)
        {
            if (!BarracksFinale.Playing(State)) return false;
            if (!BarracksFinale.Advance(State, dt)) return true;
            var witness = State.Find(State.barracksWitness);
            var door = FloorDoor.BarracksDoor(map.gameObject.scene);
            if (door && witness?.CanAct == true && BarracksFinale.FindLanding(door, map, out var landing))
            {
                witness.position = landing;
                witness.velocity = Vector3.zero;
                witness.yaw = BarracksFinale.ViewYaw;
                witness.pitch = 0f;
                witness.grounded = true;
                if (ActorStage.Body(witness) is { } view) view.Presentation.Reset();
            }
            map.finalReceiver?.ResetPanel();
            Mechanism.Simulate(State, map.gameObject.scene, 0f);
            controls.Clear();
            ClearLocalActions();
            BroadcastSoon();
            return true;
        }

        bool TryStartBarracksScreen(WorldMap map)
        {
            if (State.barracksScene != BarracksScene.Ready) return false;
            var witness = BarracksFinale.Witness(State, FloorDoor.BarracksDoor(map.gameObject.scene));
            if (witness == null || !BarracksFinale.Start(State, witness.id)) return false;
            controls.Clear();
            ClearLocalActions();
            foreach (var cat in State.crew)
                ActorStage.Body(cat)?.PauseRagdoll(true);
            BroadcastSoon();
            return true;
        }
    }
}
