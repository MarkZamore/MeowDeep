using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace MeowDeep
{
    public sealed class EncounterDirector : MonoBehaviour
    {
        static EncounterDirector current;
        readonly List<WatcherBrain> brains = new List<WatcherBrain>(4);
        readonly System.Random random = new System.Random(Guid.NewGuid().GetHashCode());
        NavMeshPath path;
        WorldMap map;
        WorldState displayedSnapshot;
        int authorityEpoch, scenery;
        float retryAt;
        List<int> safeChests;
        float[] chestHeights;
        const float FloodedStartClearance = 12f;

        public static IReadOnlyList<WatcherBrain> Brains =>
            current ? (IReadOnlyList<WatcherBrain>)current.brains : Array.Empty<WatcherBrain>();

        internal static EncounterDirector For(WorldMap world)
        {
            if (!world || world.floor == 0) return null;
            if (current && current.map == world) return current;
            return world.TryGetComponent(out EncounterDirector director) ? director : world.gameObject.AddComponent<EncounterDirector>();
        }

        void Awake()
        {
            map = GetComponent<WorldMap>();
            scenery = Physics.DefaultRaycastLayers & ~LayerMask.GetMask("Crew");
            path = new NavMeshPath();
            current = this;
        }

        void OnDestroy()
        {
            if (current == this) current = null;
        }

        internal void FillRoster(WorldState world)
        {
            int count = Mathf.Min(map.chestSpots.Length, 32);
            if (map.floor == 4 && safeChests == null)
            {
                safeChests = new List<int>();
                for (int i = 0; i < count; i++)
                    if (AwayFromFloodedStart(map.chestSpots[i])) safeChests.Add(i);
            }
            EncounterRules.Fill(world, count, safeChests);
        }

        bool AwayFromFloodedStart(Vector3 point)
        {
            if (map.floor != 4) return true;
            if (map.spawns.Length == 0 || !NavMesh.SamplePosition(point, out var target, 1.2f, NavMesh.AllAreas)) return false;
            foreach (var spawn in map.spawns)
                if (ActorTuning.Horizontal(target.position - spawn).sqrMagnitude < FloodedStartClearance * FloodedStartClearance)
                    return false;
            return true;
        }

        float ChestHeight(int index)
        {
            if (chestHeights == null)
            {
                chestHeights = new float[map.chests.Length];
                for (int i = 0; i < map.chests.Length; i++)
                {
                    var chest = map.chests[i];
                    if (!chest) continue;
                    var bounds = new Bounds(chest.transform.position, Vector3.zero);
                    foreach (var renderer in chest.GetComponentsInChildren<Renderer>(true))
                        if (!chest.contents || !renderer.transform.IsChildOf(chest.contents))
                            bounds.Encapsulate(renderer.bounds);
                    chestHeights[i] = bounds.size.y;
                }
            }
            return index >= 0 && index < chestHeights.Length ? chestHeights[index] : 0f;
        }

        WatcherBrain Spawn(WorldState world, WatcherState state, Vector3 point)
        {
            var body = new GameObject(state.kind.ToString());
            body.transform.SetParent(map.transform, false);
            body.transform.position = point;
            var brain = body.AddComponent<WatcherBrain>();
            float height = state.kind == EnemyKind.Mimic ? ChestHeight(world.mimicChestIndex) : 0f;
            brain.Configure(state.id, state.kind, point, state.disguised, height);
            brains.Add(brain);
            return brain;
        }

        WatcherBrain Find(int id)
        {
            foreach (var brain in brains) if (brain.Id == id) return brain;
            return null;
        }

        // This also handles a successor whose scene finished loading after it became host.
        internal void RestoreHost(WorldState world)
        {
            authorityEpoch = world.hostEpoch;
            retryAt = 0;
            Sync(world, true);
        }

        void Sync(WorldState world, bool host)
        {
            // Translate the old single-enemy snapshot once, before a successor starts ticking.
            if ((world.watchers == null || world.watchers.Length == 0) && world.watcher != null && world.watcher.deployed)
            {
                var old = world.watcher;
                old.id = 1;
                old.kind = EncounterRules.KindOf(world.floor) ?? EnemyKind.Possessed;
                old.position = world.enemyPosition;
                old.yaw = world.enemyYaw;
                old.mode = world.enemyMode;
                world.watchers = new[] { old };
                world.mimicChestIndex = -1;
            }
            var slots = world.watchers ?? Array.Empty<WatcherState>();
            for (int i = brains.Count - 1; i >= 0; --i)
            {
                var brain = brains[i];
                int index = brain.Id - 1;
                if (index >= 0 && index < slots.Length && slots[index].deployed && slots[index].kind == brain.Kind) continue;
                brain.gameObject.SetActive(false);
                Destroy(brain.gameObject);
                brains.RemoveAt(i);
            }
            foreach (var slot in slots)
            {
                if (!slot.deployed) continue;
                var brain = Find(slot.id);
                if (!brain) brain = Spawn(world, slot, slot.position);
                if (host) brain.Restore(slot);
                else brain.RenderReplica(slot);
            }
        }

        void Update()
        {
            var session = Expedition.I;
            if (!session || session.IsHost || session.State.transitioning || session.State.scene != gameObject.scene.name ||
                FloorCutscene.Playing(session.State)) return;
            if (ReferenceEquals(displayedSnapshot, session.State)) return;
            displayedSnapshot = session.State;
            Sync(displayedSnapshot, false);
        }

        internal void RetireKing(WorldState world)
        {
            foreach (var slot in world.watchers)
            {
                if (slot.kind != EnemyKind.RatKing) continue;
                slot.deployed = false;
                slot.ratPositions = Array.Empty<Vector3>();
                slot.ratScouts = Array.Empty<RatScoutState>();
                slot.ratReportPending = false;
                slot.mode = slot.victim = slot.markedPlayer = "";
            }
            for (int i = brains.Count - 1; i >= 0; --i)
            {
                var brain = brains[i];
                if (brain.Kind != EnemyKind.RatKing) continue;
                brain.gameObject.SetActive(false);
                Destroy(brain.gameObject);
                brains.RemoveAt(i);
            }
            UpdatePrimary(world);
        }

        internal void Tick(Expedition session, float dt)
        {
            var world = session.State;
            if (authorityEpoch != world.hostEpoch) RestoreHost(world);
            FillRoster(world);
            if (Time.time >= retryAt)
            {
                retryAt = Time.time + .8f;
                foreach (var slot in world.watchers)
                {
                    if (slot.deployed || slot.kind == EnemyKind.RatKing && BarracksFinale.Armed(world) ||
                        !TrySpawnPoint(world, slot, out var point)) continue;
                    Spawn(world, slot, point).CopyPresentationTo(slot);
                }
            }
            foreach (var brain in brains)
            {
                brain.Tick(session, dt);
                if (world.transitioning) return;
                brain.CopyPresentationTo(world.watchers[brain.Id - 1]);
            }
            UpdatePrimary(world);
        }

        internal void Capture(WorldState world)
        {
            foreach (var brain in brains) world.watchers[brain.Id - 1] = brain.Capture();
            UpdatePrimary(world);
        }

        static void UpdatePrimary(WorldState world)
        {
            if (world.watchers == null || world.watchers.Length == 0) return;
            var first = world.watchers[0];
            world.watcher = first;
            world.enemyPosition = first.position;
            world.enemyYaw = first.yaw;
            world.enemyMode = first.deployed ? first.mode : "";
        }

        public static bool WakeMimic(string actorId)
        {
            var session = Expedition.I;
            if (!session || !session.IsHost || !RadioLink.CanAdvance || session.State.transitioning ||
                !current || session.State.scene != current.gameObject.scene.name) return false;
            foreach (var brain in current.brains)
            {
                if (brain.Kind != EnemyKind.Mimic || !brain.Disguised) continue;
                brain.WakeMimic(actorId);
                brain.CopyPresentationTo(session.State.watchers[brain.Id - 1]);
                return !brain.Disguised;
            }
            return false;
        }

        bool TrySpawnPoint(WorldState world, WatcherState slot, out Vector3 point)
        {
            point = default;
            if (slot.kind == EnemyKind.Mimic)
            {
                int index = world.mimicChestIndex;
                if (index < 0 || index >= map.chestSpots.Length) return false;
                point = map.chestSpots[index];
                return AwayFromFloodedStart(point);
            }
            // The enemy appears on its patrol, in the rooms the cats are heading for, out of their sight. While the
            // cats stand near every point of it, it waits for one to clear.
            var territory = EnemyTerritory.For(map);
            if (territory.Length > 0) return TryPoints(territory, world.crew, out point);
            if (TryPoints(map.enemySpawns, world.crew, out point)) return true;
            if (SafePoint(map.enemy, world.crew, out point)) return true;
            return TryPoints(map.patrol, world.crew, out point);
        }

        bool TryPoints(Vector3[] sites, CrewMember[] crew, out Vector3 point)
        {
            point = default;
            if (sites == null || sites.Length == 0) return false;
            int start = random.Next(sites.Length);
            for (int i = 0; i < sites.Length; ++i)
                if (SafePoint(sites[(start + i) % sites.Length], crew, out point)) return true;
            return false;
        }

        bool SafePoint(Vector3 site, CrewMember[] crew, out Vector3 point)
        {
            point = default;
            if (!NavMesh.SamplePosition(site, out var nav, 1f, NavMesh.AllAreas) || !AwayFromFloodedStart(nav.position)) return false;
            point = nav.position;
            foreach (var other in brains)
                if ((point - other.transform.position).sqrMagnitude < 9f) return false;
            foreach (var chest in map.chestSpots)
                if ((point - chest).sqrMagnitude < 2.25f) return false;
            bool reachable = false;
            foreach (var member in crew)
            {
                if (member.hp <= 0) continue;
                if ((point - member.position).sqrMagnitude < 16f) return false;
                var eyes = CrewMotion.Eyes(member);
                if (!Occluded(eyes, point + Vector3.up * .6f) || !Occluded(eyes, point + Vector3.up * 2.1f)) return false;
                if (!reachable && NavMesh.SamplePosition(member.position, out var from, 1.2f, NavMesh.AllAreas))
                    reachable = NavMesh.CalculatePath(from.position, point, NavMesh.AllAreas, path) &&
                        path.status == NavMeshPathStatus.PathComplete;
            }
            return reachable;
        }

        bool Occluded(Vector3 eyes, Vector3 target) =>
            Physics.Linecast(eyes, target, out var wall, scenery, QueryTriggerInteraction.Ignore) &&
            !wall.collider.GetComponentInParent<WatcherBrain>();
    }
}
