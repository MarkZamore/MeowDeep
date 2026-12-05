using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MeowDeep
{
    // A loose object that the paws can drag: a crate, a plank to lay over a pit, later other props.
    // The host simulates the rigid body. Guests receive its pose in snapshots and follow it kinematically.
    // Put the component on the rigid body root. The art can replace the child meshes and colliders.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    public sealed class PhysicsProp : MonoBehaviour
    {
        [Tooltip("Масса предмета в килограммах. Одна лапа поднимает до 18 кг, две - до 36 кг. Более тяжёлый предмет можно только тащить по полу.")]
        [SerializeField, Min(.1f)] float weight = 6f;
        [Tooltip("Длинная доска или балка. Обе лапы одного кота несут её за центр масс и держат ровно, за какой край ни взяться. Одна лапа тянет её за точку хвата.")]
        [SerializeField] bool beam;

        static readonly List<PhysicsProp> live = new List<PhysicsProp>();
        static readonly List<PhysicsProp> indexed = new List<PhysicsProp>();
        static Scene indexedScene;

        Rigidbody body;
        Vector3 spawnPosition;
        Quaternion spawnRotation;
        Collider[] shapes;
        float restBottom;
        bool authoredKinematic, jointed, followed;
        int warps, shownWarp;
        SpeedLoop scrape;
        Vector3 lastDrawn;
        float fallSpeed;
        bool drawnPrimed;
        static readonly HashSet<int> gripped = new HashSet<int>();
        static int grippedFrame = -1;
        static readonly RaycastHit[] floorHits = new RaycastHit[4];

        public int Id { get; private set; }
        public Rigidbody Body => body ? body : body = GetComponent<Rigidbody>();
        public float Weight
        {
            get => weight;
            set { weight = Mathf.Max(.1f, value); Body.mass = weight; }
        }

        public bool Beam
        {
            get => beam;
            set => beam = value;
        }

        static bool Simulated => !Expedition.I || Expedition.I.IsHost;

        // Every prop that is enabled now, in every loaded scene.
        internal static IReadOnlyList<PhysicsProp> Live => live;

        // A free load that a cat can carry, not a lever handle or another part held by a joint.
        internal bool Loose => !authoredKinematic && !jointed;

        void Awake()
        {
            spawnPosition = transform.position;
            spawnRotation = transform.rotation;
            authoredKinematic = Body.isKinematic;
            jointed = GetComponent<Joint>();
            Body.mass = weight;
            shapes = System.Array.FindAll(GetComponentsInChildren<Collider>(true), shape => !shape.isTrigger);
            restBottom = Lowest().y;
        }

        void OnEnable() => live.Add(this);
        void OnDisable() => live.Remove(this);

        void OnDestroy()
        {
            if (indexed.Contains(this)) indexed.Clear();
        }

        void OnValidate()
        {
            var rigid = GetComponent<Rigidbody>();
            if (rigid) rigid.mass = Mathf.Max(.1f, weight);
        }

        void FixedUpdate()
        {
            if (FloorCutscene.Playing(Expedition.I?.State)) return;
            bool host = Simulated;
            bool kinematic = !host || authoredKinematic;
            if (Body.isKinematic != kinematic)
            {
                Body.isKinematic = kinematic;
                Body.interpolation = host ? RigidbodyInterpolation.Interpolate : RigidbodyInterpolation.None;
            }
            if (host && (Body.position.y < spawnPosition.y - 60f || Swallowed)) ReturnToStart();
        }

        // The prop has fallen into a pit of the current map and goes back to its start.
        internal bool Swallowed => WorldMap.Current && WorldMap.Current.Swallows(Lowest(), restBottom);

        // The lowest point of the prop's solid shapes: a corner of a box, the bottom of other shapes.
        Vector3 Lowest()
        {
            var lowest = Body.position;
            float best = float.PositiveInfinity;
            foreach (var shape in shapes)
            {
                if (!shape || !shape.enabled) continue;
                if (shape is BoxCollider box)
                {
                    var half = box.size * .5f;
                    for (int i = 0; i < 8; i++)
                    {
                        var corner = box.transform.TransformPoint(box.center + new Vector3(
                            (i & 1) == 0 ? -half.x : half.x, (i & 2) == 0 ? -half.y : half.y, (i & 4) == 0 ? -half.z : half.z));
                        if (corner.y < best) { best = corner.y; lowest = corner; }
                    }
                }
                else
                {
                    var bounds = shape.bounds;
                    if (bounds.min.y < best) { best = bounds.min.y; lowest = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z); }
                }
            }
            return lowest;
        }

        void LateUpdate()
        {
            if (Simulated) return;
            var state = Expedition.I.State;
            if (state.scene != gameObject.scene.name || FloorCutscene.Playing(state)) return;
            Ensure(gameObject.scene);
            PropState pose = null;
            foreach (var entry in state.props)
                if (entry.id == Id) { pose = entry; break; }
            if (pose == null) return;
            float blend = followed && pose.warp == shownWarp ? 1f - Mathf.Exp(-18f * Time.deltaTime) : 1f;
            shownWarp = pose.warp;
            transform.SetPositionAndRotation(Vector3.Lerp(transform.position, pose.position, blend),
                Quaternion.Slerp(transform.rotation, pose.rotation, blend));
            followed = true;
        }

        // Every machine: a loose prop that a paw drags along the floor scrapes, louder the faster it slides.
        // A prop lifted clear of the floor is silent. A loose prop that falls and stops lands with a knock.
        void Update()
        {
            var state = Expedition.I ? Expedition.I.State : null;
            float dt = Time.deltaTime;
            var now = transform.position;
            bool held = Loose && state != null && Id != 0 && Gripped(state).Contains(Id);
            float rate = held && drawnPrimed && dt > 0f && OnFloor()
                ? new Vector2(now.x - lastDrawn.x, now.z - lastDrawn.z).magnitude / dt : 0f;
            HearLanding(held || !drawnPrimed || dt <= 0f ? 0f : (now.y - lastDrawn.y) / dt, held);
            lastDrawn = now;
            drawnPrimed = true;
            if (rate <= 0f && scrape == null) return;
            scrape ??= new SpeedLoop("prop-drag", ActorTuning.DragScrapeQuiet, ActorTuning.DragScrapeLoud,
                ActorTuning.DragScrapeGain, .85f, 1.1f);
            scrape.Drive(rate, transform, Lowest(), dt);
        }

        // The fastest fall since the prop last rested; when it stops falling, the landing sounds by that speed.
        void HearLanding(float rise, bool held)
        {
            if (held || !Loose) { fallSpeed = 0f; return; }
            if (rise < -.3f) { fallSpeed = Mathf.Max(fallSpeed, -rise); return; }
            if (fallSpeed >= ActorTuning.PropFallSpeed)
                Soundscape.PropFall(Lowest(), Mathf.Lerp(.25f, .6f, Mathf.InverseLerp(ActorTuning.PropFallSpeed, 5f, fallSpeed)));
            fallSpeed = 0f;
        }

        // The ids of the props that some paw holds this frame.
        static HashSet<int> Gripped(WorldState state)
        {
            if (grippedFrame == Time.frameCount) return gripped;
            grippedFrame = Time.frameCount;
            gripped.Clear();
            foreach (var member in state.crew)
            {
                if (member.leftArm.grip == ArmGrip.Prop) gripped.Add(member.leftArm.target);
                if (member.rightArm.grip == ArmGrip.Prop) gripped.Add(member.rightArm.target);
            }
            return gripped;
        }

        bool OnFloor()
        {
            var bottom = Lowest() + Vector3.up * .05f;
            int count = Physics.RaycastNonAlloc(bottom, Vector3.down, floorHits, .14f, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (!floorHits[i].collider.transform.IsChildOf(transform)) return true;
            return false;
        }

        // Host: the prop jumps back to where the scene placed it, for example out of a pit or off a puzzle route.
        // Guests snap to it instead of sliding across the room.
        internal void ReturnToStart()
        {
            warps++;
            Body.linearVelocity = Body.angularVelocity = Vector3.zero;
            Body.position = spawnPosition;
            Body.rotation = spawnRotation;
            transform.SetPositionAndRotation(spawnPosition, spawnRotation);
        }

        // Host and guests load the same scene, so the authored poses number the props identically.
        static void Ensure(Scene scene)
        {
            if (indexedScene == scene && indexed.Count > 0 && indexed[0]) return;
            indexed.Clear();
            foreach (var prop in live)
                if (prop.gameObject.scene == scene) indexed.Add(prop);
            indexed.Sort((a, b) =>
            {
                int order = a.spawnPosition.x.CompareTo(b.spawnPosition.x);
                if (order == 0) order = a.spawnPosition.z.CompareTo(b.spawnPosition.z);
                if (order == 0) order = a.spawnPosition.y.CompareTo(b.spawnPosition.y);
                return order != 0 ? order : string.CompareOrdinal(a.name, b.name);
            });
            for (int i = 0; i < indexed.Count; i++) indexed[i].Id = i + 1;
            indexedScene = scene;
        }

        public static PhysicsProp Find(int id)
        {
            if (id <= 0) return null;
            Ensure(SceneManager.GetActiveScene());
            foreach (var prop in indexed)
                if (prop && prop.Id == id) return prop;
            return null;
        }

        // Host: the props of a freshly loaded map.
        public static PropState[] Collect(Scene scene)
        {
            indexed.Clear();
            Ensure(scene);
            var states = new PropState[indexed.Count];
            for (int i = 0; i < states.Length; i++)
                states[i] = new PropState { id = indexed[i].Id, position = indexed[i].spawnPosition, rotation = indexed[i].spawnRotation };
            return states;
        }

        // Host: copy the simulated poses into the snapshot.
        public static void Capture(WorldState state)
        {
            foreach (var entry in state.props)
            {
                var prop = Find(entry.id);
                if (!prop) continue;
                entry.position = prop.Body.position;
                entry.rotation = prop.Body.rotation;
                entry.warp = prop.warps;
            }
        }
    }
}
