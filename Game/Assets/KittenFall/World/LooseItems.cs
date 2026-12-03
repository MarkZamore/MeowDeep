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
                relicShapes[id] = display && display.items != null && id <= display.items.Length && display.items[id - 1]
                    ? LocalBounds(display.items[id - 1].transform) : new Bounds(Vector3.zero, Vector3.one * .3f);
        }

        void OnDestroy()
        {
            if (surface) Destroy(surface);
        }

        // Bounds of the meshes below `root` in its own space; works on inactive objects.
        static Bounds LocalBounds(Transform root)
        {
            bool any = false;
            var result = new Bounds(Vector3.zero, Vector3.zero);
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!filter.sharedMesh) continue;
                var mesh = filter.sharedMesh.bounds;
                var toRoot = root.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                for (int corner = 0; corner < 8; corner++)
                {
                    var point = mesh.center + Vector3.Scale(mesh.extents,
                        new Vector3((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1));
                    point = toRoot.MultiplyPoint3x4(point);
                    if (!any) { result = new Bounds(point, Vector3.zero); any = true; }
                    else result.Encapsulate(point);
                }
            }
            return any ? result : new Bounds(Vector3.zero, Vector3.one * .3f);
        }

        bool Hosting(out Expedition game)
        {
            game = Expedition.I;
            return game && game.IsHost && RadioLink.CanAdvance && WorldMap.Current &&
                game.State.scene == gameObject.scene.name && !game.State.transitioning;
        }

        void FixedUpdate()
        {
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
                var home = item is Relic relic ? (relic.id == 6 ? map.key : map.parts[relic.id - 1]) : map.spawns[0];
                game.ReturnFromPit(item, item.hasSafeFloor ? item.safeFloor : home);
            }
            else if (map && map.pits.Length > 0 && UnityEngine.AI.NavMesh.SamplePosition(item.position,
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
                    cube.size = kind.size;
                    shape = cube;
                }
                else
                {
                    var sphere = node.AddComponent<SphereCollider>();
                    sphere.radius = kind.radius;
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
                if (lootViews[key]) Destroy(lootViews[key]);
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
                    if (view) { view.SetActive(false); Destroy(view); }
                    pawViews[actor.id] = view = Visual(kind, false);
                    pawKinds[actor.id] = kind;
                    if (kind == LootKinds.Lantern)
                        Instantiate(Resources.Load<GameObject>("MeowDeep/ShopItems/LanternLight"), view.transform, false);
                }
                bool firstPerson = actor.id == game.LocalId && camera && !ActorStage.DirectorActive;
                var position = firstPerson ? camera.transform.TransformPoint(.2f, -.21f, .52f) :
                    CrewMotion.Face(actor) + CrewMotion.Look(actor) * new Vector3(.21f, -.24f, .52f);
                var rotation = (firstPerson ? camera.transform.rotation : Quaternion.Euler(0, actor.yaw, 0)) *
                    Quaternion.Euler(LootKinds.Find(kind).heldPitch, 0, 0);
                if (kind == LootKinds.Lantern)
                {
                    var eyes = firstPerson ? camera.transform.position : CrewMotion.Eyes(actor);
                    var reach = position - eyes;
                    if (Physics.Raycast(eyes, reach.normalized, out var wall, reach.magnitude,
                        Physics.DefaultRaycastLayers & ~LayerMask.GetMask("Crew"), QueryTriggerInteraction.Ignore))
                        position = eyes + reach.normalized * Mathf.Max(0, wall.distance - .08f);
                }
                if (kind == LootKinds.Club && actor.clubRecovery > ActorTuning.ClubRecovery - ActorTuning.ClubSwing)
                {
                    float progress = (ActorTuning.ClubRecovery - actor.clubRecovery) / ActorTuning.ClubSwing;
                    float swing = Mathf.Sin(Mathf.PI * progress);
                    rotation *= Quaternion.Euler(82f * swing, 0f, -35f * swing);
                }
                view.transform.SetPositionAndRotation(position, rotation);
            }
            staleNames.Clear();
            foreach (var pair in pawViews)
                if (!seenPaws.Contains(pair.Key)) staleNames.Add(pair.Key);
            foreach (var id in staleNames)
            {
                if (pawViews[id]) Destroy(pawViews[id]);
                pawViews.Remove(id);
                pawKinds.Remove(id);
            }
        }

        void HideAll()
        {
            foreach (var view in lootViews.Values) if (view) Destroy(view);
            foreach (var view in pawViews.Values) if (view) Destroy(view);
            lootViews.Clear();
            pawViews.Clear();
            pawKinds.Clear();
        }

        GameObject LootView(Loot loot)
        {
            var view = Visual(loot.kind, true);
            view.name = LootKinds.Find(loot.kind).caption + " " + loot.id;
            var hit = view.AddComponent<SphereCollider>();
            hit.isTrigger = true;
            hit.radius = Mathf.Max(.2f, LootKinds.Find(loot.kind).radius * 1.6f) / Mathf.Max(.01f, view.transform.lossyScale.x);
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
                Destroy(view.GetComponent<Collider>());
                view.transform.SetParent(transform, false);
                view.transform.localScale = Vector3.one * entry.radius * 2f;
            }
            foreach (var shape in view.GetComponentsInChildren<Collider>()) Destroy(shape);
            view.layer = 0;
            if (!world)
            {
                // Held close to the camera, the item would fill the view at its world size.
                view.transform.localScale *= .5f;
                foreach (var surface in view.GetComponentsInChildren<Renderer>())
                    surface.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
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
