using System.Collections.Generic;
using UnityEngine;

namespace MeowDeep
{
    // Loose items on a floor. The host gives every dropped or thrown item a rigid body and writes its pose
    // back into the session state; guests display that pose, smoothed and carried along its velocity between
    // snapshots. Loot (souls and future items) also gets its visual and aim target here.
    [DefaultExecutionOrder(200)]
    public sealed class LooseItems : MonoBehaviour
    {
        public static LooseItems Current { get; private set; }
        const int LootKey = 1000;
        const float HeardSpeed = 1.6f;

        sealed class Body
        {
            public Rigidbody rigid;
            public PhysicalItem item;
            public int toss;
            public float mass, lastThud;
        }

        sealed class Smooth
        {
            public Vector3 position;
            public Quaternion rotation;
            public int toss, frame;
        }

        readonly Dictionary<int, Body> bodies = new Dictionary<int, Body>();
        readonly Dictionary<int, Smooth> smoothing = new Dictionary<int, Smooth>();
        readonly Dictionary<int, int> heard = new Dictionary<int, int>();
        readonly Dictionary<int, GameObject> lootViews = new Dictionary<int, GameObject>();
        readonly Dictionary<string, GameObject> pawViews = new Dictionary<string, GameObject>();
        readonly Dictionary<string, string> pawKinds = new Dictionary<string, string>();
        readonly Dictionary<string, Vector3> pawScales = new Dictionary<string, Vector3>();
        // When each cat's last club swing began on this screen, so snapshots do not make it stutter.
        readonly Dictionary<string, float> swingStarts = new Dictionary<string, float>();
        readonly Dictionary<string, float> clubRecoveries = new Dictionary<string, float>();
        readonly HashSet<int> seen = new HashSet<int>();
        readonly HashSet<string> seenPaws = new HashSet<string>();
        readonly List<int> stale = new List<int>();
        readonly List<string> staleNames = new List<string>();
        WorldState lastState;
        float stateArrived, killHeight = -60f;
        int bodyEpoch = -1, soundEpoch = -1;
        PhysicsMaterial surface;
        Bounds[] relicShapes;

        void OnEnable() => Current = this;
        void OnDisable() { if (Current == this) Current = null; }

        void Start()
        {
            surface = new PhysicsMaterial("Loose item")
            {
                bounciness = .18f, dynamicFriction = .8f, staticFriction = .9f,
                bounceCombine = PhysicsMaterialCombine.Average, frictionCombine = PhysicsMaterialCombine.Average
            };
            float lowest = float.PositiveInfinity;
            var map = GetComponentInParent<WorldMap>();
            if (map)
                foreach (var shape in map.GetComponentsInChildren<Collider>())
                    if (shape.enabled && !shape.isTrigger) lowest = Mathf.Min(lowest, shape.bounds.min.y);
            if (!float.IsInfinity(lowest)) killHeight = lowest - 12f;
            relicShapes = new Bounds[7];
            var display = map ? map.GetComponentInChildren<WorldDisplay>(true) : null;
            for (int id = 1; id <= 6; id++)
            {
                var view = display && display.items != null && id <= display.items.Length ? display.items[id - 1] : null;
                // Updated relic prefabs keep the original loose body dimensions in a disabled box.
                if (!view) relicShapes[id] = new Bounds(Vector3.zero, Vector3.one * .3f);
                else if (view.TryGetComponent<BoxCollider>(out var profile)) relicShapes[id] = new Bounds(profile.center, profile.size);
                else relicShapes[id] = WorldDisplay.MeshBounds(view.transform);
            }
        }

        void OnDestroy()
        {
            if (surface) Destroy(surface);
        }

        bool Hosting(out Expedition game)
        {
            game = Expedition.I;
            return game && game.IsHost && RadioLink.CanAdvance && WorldMap.Current &&
                game.State.scene == gameObject.scene.name && !game.State.transitioning;
        }

        void FixedUpdate()
        {
            if (FloorCutscene.Playing(Expedition.I?.State)) return;
            if (!Hosting(out var game))
            {
                ClearBodies();
                return;
            }
            var state = game.State;
            if (bodyEpoch != state.sceneEpoch)
            {
                ClearBodies();
                bodyEpoch = state.sceneEpoch;
            }
            seen.Clear();
            foreach (var relic in state.items)
                if (relic.active && relic.loose && string.IsNullOrEmpty(relic.owner)) Simulate(relic.id, relic, game);
            foreach (var loot in state.loot)
                if (loot.loose) Simulate(LootKey + loot.id, loot, game);
            stale.Clear();
            foreach (var pair in bodies)
                if (!seen.Contains(pair.Key)) stale.Add(pair.Key);
            foreach (int key in stale) Forget(key);
        }

        void Simulate(int key, PhysicalItem item, Expedition game)
        {
            seen.Add(key);
            if (!bodies.TryGetValue(key, out var body) || !body.rigid)
            {
                if (body != null) bodies.Remove(key);
                body = new Body { toss = item.toss - 1 };
                body.rigid = CreateBody(key, item, out body.mass);
                bodies[key] = body;
            }
            body.item = item;
            var rigid = body.rigid;
            if (body.toss != item.toss)
            {
                body.toss = item.toss;
                rigid.transform.SetPositionAndRotation(item.position, item.rotation);
                rigid.position = item.position;
                rigid.rotation = item.rotation;
                rigid.linearVelocity = item.velocity;
                rigid.angularVelocity = item.spin;
                rigid.WakeUp();
                return;
            }
            item.position = rigid.position;
            item.rotation = rigid.rotation;
            item.velocity = rigid.linearVelocity;
            item.spin = rigid.angularVelocity;
            var map = WorldMap.Current;
            if (map && map.InPit(item.position))
            {
                var home = item is Relic relic ? Expedition.Home(map, relic.id) : map.spawns[0];
                game.ReturnFromPit(item, item.hasSafeFloor ? item.safeFloor : home);
            }
            else if (map && map.HasPits && UnityEngine.AI.NavMesh.SamplePosition(item.position,
                out var ground, .9f, UnityEngine.AI.NavMesh.AllAreas) && !map.InPit(ground.position))
            {
                item.hasSafeFloor = true;
                item.safeFloor = ground.position;
            }
            else if (item.position.y < killHeight) game.Recover(item);
        }

        Rigidbody CreateBody(int key, PhysicalItem item, out float mass)
        {
            var node = new GameObject(key >= LootKey ? "Loose loot " + (key - LootKey) : "Loose relic " + key)
            {
                layer = LayerMask.NameToLayer("Ignore Raycast")
            };
            node.transform.SetParent(transform, false);
            node.transform.SetPositionAndRotation(item.position, item.rotation);
            Collider shape;
            if (item is Loot loot)
            {
                var kind = LootKinds.Find(loot.kind);
                if (kind.box)
                {
                    var cube = node.AddComponent<BoxCollider>();
                    cube.size = kind.size * LootKinds.ItemScale;
                    shape = cube;
                }
                else
                {
                    var sphere = node.AddComponent<SphereCollider>();
                    sphere.radius = kind.radius * LootKinds.ItemScale;
                    shape = sphere;
                }
                mass = kind.mass;
            }
            else
            {
                var bounds = relicShapes != null && key is >= 1 and <= 6 ? relicShapes[key] : new Bounds(Vector3.zero, Vector3.one * .3f);
                var box = node.AddComponent<BoxCollider>();
                box.center = bounds.center;
                box.size = Vector3.Max(bounds.size * .92f, Vector3.one * .1f);
                shape = box;
                mass = key == 4 ? 4f : 1f;
            }
            shape.sharedMaterial = surface;
            // Cats walk through loose items and limp bodies ignore them; walls, floors and other items stop them.
            shape.excludeLayers = LayerMask.GetMask("Crew");
            shape.layerOverridePriority = 1;
            var rigid = node.AddComponent<Rigidbody>();
            rigid.mass = mass;
            rigid.linearDamping = .12f;
            rigid.angularDamping = item is Loot ? 1.5f : .45f;
            rigid.maxAngularVelocity = 25f;
            rigid.maxDepenetrationVelocity = 3f;
            rigid.interpolation = RigidbodyInterpolation.Interpolate;
            rigid.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            node.AddComponent<ItemContact>().Bind(this, key);
            return rigid;
        }

        internal void Contact(int key, Collision collision)
        {
            if (!bodies.TryGetValue(key, out var body) || body.item == null || !Hosting(out var game)) return;
            float speed = collision.relativeVelocity.magnitude;
            if (speed < HeardSpeed || Time.time - body.lastThud < .15f) return;
            body.lastThud = Time.time;
            var point = collision.contactCount > 0 ? collision.GetContact(0).point : body.rigid.position;
            game.Thud(body.item, point, speed * Mathf.Sqrt(Mathf.Clamp(body.mass, .1f, 4f)));
        }

        void Forget(int key)
        {
            if (bodies.TryGetValue(key, out var body) && body.rigid) Destroy(body.rigid.gameObject);
            bodies.Remove(key);
        }

        void ClearBodies()
        {
            if (bodies.Count == 0) return;
            stale.Clear();
            stale.AddRange(bodies.Keys);
            foreach (int key in stale) Forget(key);
        }

        public bool Pose(Relic relic, out Vector3 position, out Quaternion rotation) => Pose(relic.id, relic, out position, out rotation);

        // The pose to draw this frame: the interpolated body on the host, a smoothed estimate on a guest.
        bool Pose(int key, PhysicalItem item, out Vector3 position, out Quaternion rotation)
        {
            if (bodies.TryGetValue(key, out var body) && body.rigid && body.toss == item.toss)
            {
                position = body.rigid.transform.position;
                rotation = body.rigid.transform.rotation;
                return true;
            }
            var state = Expedition.I ? Expedition.I.State : null;
            if (!ReferenceEquals(state, lastState))
            {
                lastState = state;
                stateArrived = Time.time;
            }
            float ahead = Mathf.Min(Time.time - stateArrived, .1f);
            var target = item.position + item.velocity * ahead;
            if (!smoothing.TryGetValue(key, out var shown) || shown.toss != item.toss ||
                (shown.position - target).sqrMagnitude > 2.25f)
            {
                shown = shown ?? new Smooth();
                shown.position = target;
                shown.rotation = item.rotation;
                shown.toss = item.toss;
                smoothing[key] = shown;
            }
            else
            {
                shown.position = Vector3.Lerp(shown.position, target, 1f - Mathf.Exp(-20f * Time.deltaTime));
                shown.rotation = Quaternion.Slerp(shown.rotation, item.rotation, 1f - Mathf.Exp(-14f * Time.deltaTime));
            }
            shown.frame = Time.frameCount;
            position = shown.position;
            rotation = shown.rotation;
            return true;
        }

        void LateUpdate()
        {
            var game = Expedition.I;
            if (!game || game.State.scene != gameObject.scene.name || game.State.transitioning)
            {
                HideAll();
                return;
            }
            var state = game.State;
            if (FloorCutscene.Playing(state)) return;
            if (soundEpoch != state.sceneEpoch)
            {
                heard.Clear();
                soundEpoch = state.sceneEpoch;
            }
            foreach (var relic in state.items)
                if (relic.active) Listen(relic.id, relic, relic.id == 4 ? 1f : .7f);
            seen.Clear();
            foreach (var loot in state.loot)
            {
                int key = LootKey + loot.id;
                seen.Add(key);
                Listen(key, loot, .35f);
                if (!lootViews.TryGetValue(key, out var view) || !view)
                    lootViews[key] = view = LootView(loot);
                if (!view.activeSelf) view.SetActive(true);
                Pose(key, loot, out var position, out var rotation);
                view.transform.SetPositionAndRotation(position, rotation);
            }
            stale.Clear();
            foreach (var pair in lootViews)
                if (!seen.Contains(pair.Key)) stale.Add(pair.Key);
            foreach (int key in stale)
            {
                RemoveView(lootViews[key]);
                lootViews.Remove(key);
            }
            Paws(game);
            stale.Clear();
            foreach (var pair in smoothing)
                if (pair.Value.frame < Time.frameCount - 1) stale.Add(pair.Key);
            foreach (int key in stale) smoothing.Remove(key);
        }

        // Plays an impact sound on every screen when the host reports a new hit for this item.
        void Listen(int key, PhysicalItem item, float gain)
        {
            if (heard.TryGetValue(key, out int last) && item.thud > last) Soundscape.Thud(item.position, gain);
            heard[key] = item.thud;
        }

        // Loot held in the paws: the selected quick slot of a living cat with no artifact.
        void Paws(Expedition game)
        {
            seenPaws.Clear();
            var camera = ActorStage.PlayerCamera;
            foreach (var actor in game.State.crew)
            {
                string slot = actor.hp > 0 && actor.reaction == CrewReaction.Normal ? LootKinds.InPaws(actor) : null;
                if (slot == null || !LootKinds.Parse(slot, out var kind, out _)) continue;
                seenPaws.Add(actor.id);
                if (!pawViews.TryGetValue(actor.id, out var view) || !view || pawKinds[actor.id] != kind)
                {
                    RemoveView(view);
                    pawViews[actor.id] = view = Visual(kind, false);
                    pawKinds[actor.id] = kind;
                    pawScales[actor.id] = view.transform.localScale;
                }
                var held = LootKinds.Find(kind);
                var tilt = Quaternion.Euler(held.heldPitch, 0, 0) * Quaternion.Euler(0, held.heldYaw, 0);
                bool club = kind == LootKinds.Club;
                float swingTime = club ? SwingTime(actor) : -1f;
                bool firstPerson = actor.id == game.LocalId && camera && !ActorStage.DirectorActive;
                // The club in the own paws is drawn larger than the other items, which stay small near the eyes.
                var scale = pawScales[actor.id] * (club && firstPerson ? ClubView.Scale : 1f);
                if (view.transform.localScale != scale) view.transform.localScale = scale;
                Vector3 eyes;
                if (firstPerson)
                {
                    eyes = camera.transform.position;
                    // The item bobs with the steps and trails the turning view a little.
                    if (club)
                    {
                        ClubView.Pose(swingTime, view.transform.lossyScale, out var local, out var pose);
                        ActorStage.HoldInView(view.transform, local, pose);
                    }
                    else ActorStage.HoldInView(view.transform, new Vector3(.2f, -.21f, .52f), tilt);
                }
                else
                {
                    if (club)
                    {
                        ClubView.Swing(swingTime, out _, out var turn);
                        tilt *= turn;
                    }
                    eyes = ActorStage.DrawCarried(view.transform, actor, tilt);
                }
                if (kind == LootKinds.Lantern)
                {
                    var reach = view.transform.position - eyes;
                    if (Physics.Raycast(eyes, reach.normalized, out var wall, reach.magnitude,
                        Physics.DefaultRaycastLayers & ~LayerMask.GetMask("Crew"), QueryTriggerInteraction.Ignore))
                        view.transform.position = eyes + reach.normalized * Mathf.Max(0, wall.distance - .08f);
                }
            }
            staleNames.Clear();
            foreach (var pair in pawViews)
                if (!seenPaws.Contains(pair.Key)) staleNames.Add(pair.Key);
            foreach (var id in staleNames)
            {
                RemoveView(pawViews[id]);
                pawViews.Remove(id);
                pawKinds.Remove(id);
                pawScales.Remove(id);
            }
        }

        // Seconds since the cat's current club swing began, or -1. The host restarts the recovery with each swing;
        // the start is kept on this screen so the swing plays smoothly between snapshots.
        float SwingTime(CrewMember actor)
        {
            float recovery = actor.clubRecovery;
            clubRecoveries.TryGetValue(actor.id, out float last);
            clubRecoveries[actor.id] = recovery;
            float since = ActorTuning.ClubRecovery - recovery;
            if (recovery > last + .25f && since < ClubView.Length) swingStarts[actor.id] = Time.time - since;
            if (!swingStarts.TryGetValue(actor.id, out float start)) return -1f;
            float elapsed = Time.time - start;
            if (elapsed < ClubView.Length) return elapsed;
            swingStarts.Remove(actor.id);
            return -1f;
        }

        void HideAll()
        {
            foreach (var view in lootViews.Values) RemoveView(view);
            foreach (var view in pawViews.Values) RemoveView(view);
            lootViews.Clear();
            pawViews.Clear();
            pawKinds.Clear();
            pawScales.Clear();
        }

        void RemoveView(GameObject view)
        {
            if (!view) return;
            view.SetActive(false);
            Destroy(view);
        }

        GameObject LootView(Loot loot)
        {
            var view = Visual(loot.kind, true);
            view.name = LootKinds.Find(loot.kind).caption + " " + loot.id;
            WorldDisplay.AddPickupBox(view);
            var station = view.AddComponent<Station>();
            station.kind = StationKind.Loot;
            station.index = loot.id;
            return view;
        }

        // The kind's visual prefab from Resources/MeowDeep, or a plain ball or cube while it has none.
        GameObject Visual(string kind, bool world)
        {
            var entry = LootKinds.Find(kind);
            var prefab = Resources.Load<GameObject>("MeowDeep/" + entry.visual);
            GameObject view;
            if (prefab) view = Instantiate(prefab, transform, false);
            else
            {
                view = GameObject.CreatePrimitive(entry.box ? PrimitiveType.Cube : PrimitiveType.Sphere);
                view.transform.SetParent(transform, false);
                view.transform.localScale = Vector3.one * entry.radius * 2f;
            }
            view.transform.localScale *= LootKinds.ItemScale;
            foreach (var shape in view.GetComponentsInChildren<Collider>(true))
            {
                shape.enabled = false;
                Destroy(shape);
            }
            view.layer = 0;
            if (!world)
            {
                // Held close to the camera, the item would fill the view at its world size.
                view.transform.localScale *= .5f;
                foreach (var surface in view.GetComponentsInChildren<Renderer>())
                    surface.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            if (kind == LootKinds.Lantern)
                Instantiate(Resources.Load<GameObject>("MeowDeep/ShopItems/LanternLight"), view.transform, false);
            Soundscape.AdoptWorldSources(view);
            return view;
        }
    }

    // Forwards collisions of a loose item's body to the item physics.
    internal sealed class ItemContact : MonoBehaviour
    {
        LooseItems owner;
        int key;

        internal void Bind(LooseItems items, int id)
        {
            owner = items;
            key = id;
        }

        void OnCollisionEnter(Collision collision)
        {
            if (owner) owner.Contact(key, collision);
        }
    }
}
