using System;
using UnityEngine;

namespace MeowDeep
{
    public enum FloorCutscenePhase { Locked, Ready, Playing, Seen }

    internal static class FloorCutscene
    {
        internal const float LiftDuration = 5f;
        internal static bool IsLift(int floor) => floor is 1 or 3;
        internal static bool Supports(int floor) => IsLift(floor) || floor == 5;
        internal static float Duration(int floor) => IsLift(floor) ? LiftDuration : BarracksFinale.Duration;
        internal static string Clip(int floor) => floor switch
        {
            1 => "MeowCinema/RatKingFloor1",
            3 => "MeowCinema/RatKingFloor3",
            _ => "MeowCinema/RatKing"
        };
        internal static string Thought(int floor) => floor switch
        {
            1 => "Куда он делся?",
            3 => "Может он спускается в подземелье вместе со мной?",
            _ => null
        };

        internal static bool Playing(WorldState state) => state?.cutscenePhase == FloorCutscenePhase.Playing;

        internal static void ArmLift(WorldState state, int artifact)
        {
            if (IsLift(state.floor) && artifact == state.floor && state.cutscenePhase == FloorCutscenePhase.Locked)
                state.cutscenePhase = FloorCutscenePhase.Ready;
        }

        internal static Vector3 Inward(Bounds opening, Vector3 inside)
        {
            Vector3 normal = opening.size.x < opening.size.z ? Vector3.right : Vector3.forward;
            return Vector3.Dot(inside - opening.center, normal) < 0f ? -normal : normal;
        }

        internal static bool Entered(Bounds opening, Vector3 inside, Vector3 previous, Vector3 current)
        {
            Vector3 normal = Inward(opening, inside);
            Vector3 tangent = Vector3.Cross(normal, Vector3.up);
            float before = Vector3.Dot(previous - opening.center, normal);
            float after = Vector3.Dot(current - opening.center, normal);
            if (before >= 0f || after < 0f) return false;
            Vector3 crossing = Vector3.Lerp(previous, current, -before / (after - before));
            return Mathf.Abs(Vector3.Dot(crossing - opening.center, tangent)) <=
                   (normal.x != 0f ? opening.extents.z : opening.extents.x) + .12f &&
                   crossing.y >= opening.min.y - .35f && crossing.y < opening.max.y - .3f;
        }

        internal static bool Start(WorldState state, string witness)
        {
            if (state.cutscenePhase != FloorCutscenePhase.Ready || string.IsNullOrEmpty(witness)) return false;
            state.cutsceneWitness = witness;
            state.cutsceneTime = Duration(state.floor);
            state.cutscenePhase = FloorCutscenePhase.Playing;
            return true;
        }

        internal static bool Advance(WorldState state, float elapsed)
        {
            if (!Playing(state)) return false;
            state.cutsceneTime = Mathf.Max(0f, state.cutsceneTime - elapsed);
            bool skipped = CanVote(state) && CountVotes(state) == state.crew.Length;
            if (!skipped && state.cutsceneTime > .001f) return false;
            state.cutsceneSkipped = skipped;
            state.cutsceneTime = 0f;
            state.cutscenePhase = FloorCutscenePhase.Seen;
            state.cutsceneReturning = state.cutsceneVotes = Array.Empty<string>();
            return true;
        }

        internal static bool KnowsViewer(WorldState state, string id) => Array.IndexOf(state.cutsceneReturning, id) >= 0;
        internal static bool HasVote(WorldState state, string id) => Array.IndexOf(state.cutsceneVotes, id) >= 0;

        internal static bool CanVote(WorldState state)
        {
            if (!Playing(state) || state.crew.Length == 0) return false;
            foreach (var viewer in state.crew)
                if (!KnowsViewer(state, viewer.id)) return false;
            return true;
        }

        internal static int CountVotes(WorldState state)
        {
            int count = 0;
            foreach (var viewer in state.crew)
                if (HasVote(state, viewer.id)) count++;
            return count;
        }

        internal static bool RegisterViewer(WorldState state, string id, bool vote)
        {
            if (!Playing(state) || state.Find(id) == null) return false;
            if (vote)
            {
                if (!CanVote(state) || HasVote(state, id)) return false;
                Append(ref state.cutsceneVotes, id);
            }
            else
            {
                if (KnowsViewer(state, id)) return false;
                Append(ref state.cutsceneReturning, id);
            }
            return true;
        }

        static void Append(ref string[] viewers, string id)
        {
            Array.Resize(ref viewers, viewers.Length + 1);
            viewers[viewers.Length - 1] = id;
        }

        internal static void RemoveViewer(WorldState state, string id)
        {
            if (KnowsViewer(state, id)) state.cutsceneReturning = Array.FindAll(state.cutsceneReturning, item => item != id);
            if (HasVote(state, id)) state.cutsceneVotes = Array.FindAll(state.cutsceneVotes, item => item != id);
        }

        static bool ValidViewers(string[] viewers)
        {
            if (viewers == null || viewers.Length > 6) return false;
            for (int i = 0; i < viewers.Length; i++)
                if (string.IsNullOrEmpty(viewers[i]) || viewers[i].Length > 128 ||
                    Array.IndexOf(viewers, viewers[i]) != i) return false;
            return true;
        }

        internal static void Reset(WorldState state)
        {
            state.cutscenePhase = FloorCutscenePhase.Locked;
            state.cutsceneTime = 0f;
            state.cutsceneWitness = "";
            state.cutsceneReturning = state.cutsceneVotes = Array.Empty<string>();
            state.cutsceneSkipped = false;
        }

        internal static bool Valid(WorldState state)
        {
            if (!float.IsFinite(state.cutsceneTime) || state.cutsceneTime < 0f || state.cutsceneTime > Duration(state.floor) ||
                state.cutsceneWitness == null || state.cutsceneWitness.Length > 128 ||
                !ValidViewers(state.cutsceneReturning) || !ValidViewers(state.cutsceneVotes)) return false;
            if (!Playing(state) && (state.cutsceneReturning.Length > 0 || state.cutsceneVotes.Length > 0) ||
                state.cutsceneSkipped && state.cutscenePhase != FloorCutscenePhase.Seen) return false;
            foreach (var voter in state.cutsceneVotes)
                if (!KnowsViewer(state, voter)) return false;
            return state.cutscenePhase switch
            {
                FloorCutscenePhase.Locked => state.cutsceneTime == 0f && state.cutsceneWitness.Length == 0,
                FloorCutscenePhase.Ready => Supports(state.floor) && state.cutsceneTime == 0f && state.cutsceneWitness.Length == 0,
                FloorCutscenePhase.Playing => Supports(state.floor) && state.cutsceneTime > 0f && state.cutsceneWitness.Length > 0,
                FloorCutscenePhase.Seen => Supports(state.floor) && state.cutsceneTime == 0f && state.cutsceneWitness.Length > 0,
                _ => false
            };
        }
    }

    public sealed partial class Expedition
    {
        internal void CutsceneViewer(string id, bool vote)
        {
            if (IsHost && RadioLink.CanAdvance && FloorCutscene.RegisterViewer(State, id, vote))
                BroadcastSoon();
        }

        bool SimulateCutscene(WorldMap map, float dt)
        {
            if (!FloorCutscene.Playing(State)) return false;
            if (!FloorCutscene.Advance(State, dt)) return true;
            FloorCutscenePause.Sync(null, map.gameObject.scene);
            if (map.floor == 5) BarracksFinale.Finish(State, map);
            controls.Clear();
            ClearLocalActions();
            BroadcastSoon();
            return true;
        }

        bool TryStartBarracksScreen(WorldMap map)
        {
            if (map.floor != 5 || State.cutscenePhase != FloorCutscenePhase.Ready) return false;
            var witness = BarracksFinale.Witness(State, FloorDoor.BarracksDoor(map.gameObject.scene));
            return witness != null && StartFloorCutscene(map, witness);
        }

        bool TryStartLiftCutscene(WorldMap map, CrewMember carrier, Vector3 previous)
        {
            if (!FloorCutscene.IsLift(map.floor) || State.cutscenePhase == FloorCutscenePhase.Seen ||
                State.exitOpen || carrier.held != map.floor || Item(carrier.held)?.owner != carrier.id) return false;
            foreach (var doorway in map.LiftReturnDoors)
            {
                if (!doorway || !FloorCutscene.Entered(doorway.NavigationOpening, map.handIn, previous, carrier.position))
                    continue;
                FloorCutscene.ArmLift(State, carrier.held);
                return StartFloorCutscene(map, carrier);
            }
            return false;
        }

        bool StartFloorCutscene(WorldMap map, CrewMember witness)
        {
            if (!FloorCutscene.Start(State, witness.id)) return false;
            if (FloorCutscene.IsLift(map.floor))
                witness.velocity = Vector3.up * witness.velocity.y;
            controls.Clear();
            ClearLocalActions();
            foreach (var cat in State.crew)
                ActorStage.Body(cat)?.PauseRagdoll(true);
            FloorCutscenePause.Sync(State, map.gameObject.scene);
            BroadcastSoon();
            return true;
        }
    }
}
