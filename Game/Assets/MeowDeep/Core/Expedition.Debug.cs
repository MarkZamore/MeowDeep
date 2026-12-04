using System.Collections.Generic;
using UnityEngine;

namespace MeowDeep
{
    public sealed partial class Expedition
    {
        internal bool JumpToTestFloor(int floor, bool restart)
        {
            if (floor is < 1 or > 5 || !IsHost || !State.test || !RadioLink.CanAdvance || State.transitioning ||
                waitingForMap || State.Find(LocalId)?.dev != true || State.phase is not ("Lobby" or "Dungeon") ||
                BarracksFinale.Playing(State)) return false;
            if (restart && RestartFloor()) return true;

            var crew = new List<CrewMember>(State.crew);
            crew.AddRange(State.absent);
            var entry = RunCheckpoint.AtEntry(floor, State.difficulty, (1 << (floor - 1)) - 1, crew.ToArray());
            foreach (var member in entry.health)
                if (member.hp == 0) member.hp = CrewMember.MaxHealth;

            // A console jump starts an in-memory checkpoint. The old slot stays available in the lobby.
            prepared = default;
            entryOnDisk = null;
            runDisk = null;
            State.runPrepared = false;
            State.slot = 0;
            State.runId = entry.runId;
            RestoreFloorEntry(entry);
            return true;
        }

        internal void SetNoclip(CrewMember actor, bool enabled)
        {
            if (actor == null || actor.noclip == enabled) return;
            var view = ActorStage.Body(actor);
            if (!view && enabled) return;
            actor.noclip = enabled;
            actor.velocity = actor.knockback = Vector3.zero;
            actor.grounded = actor.sprinting = false;
            controls.Remove(actor.id);
            if (actor.id == LocalId) ClearLocalActions();
            if (view)
            {
                view.Controller.enabled = false;
                if (enabled) view.Arms?.Release(actor);
                else
                {
                    var map = WorldMap.Current;
                    if (!ActorRagdoll.HasStandingRoom(view.Controller, actor.position) ||
                        map && map.InPit(actor.position, true) ||
                        !Physics.Raycast(actor.position + Vector3.up * .1f, Vector3.down, 1f,
                            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                        actor.position = view.SafePoint(actor.position);
                    view.Place(actor.position);
                    view.Controller.enabled = actor.CanAct;
                }
            }
            BroadcastSoon();
        }

        static void FlyNoclip(CrewMember actor, PilotInput input, float dt)
        {
            actor.yaw = input.yaw;
            actor.pitch = input.pitch;
            var aim = CrewMotion.Look(actor);
            var wish = aim * new Vector3(input.move.x, 0f, input.move.y) + Vector3.up * input.flyVertical;
            actor.velocity = Vector3.ClampMagnitude(wish, 1f) * (input.sprint ? 12f : 5f);
            actor.position += actor.velocity * dt;
            ActorStage.Body(actor)?.Place(actor.position);
        }
    }
}
