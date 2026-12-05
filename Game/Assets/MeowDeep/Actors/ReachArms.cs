using System.Collections.Generic;
using UnityEngine;

namespace MeowDeep
{
    // Two stretching paws in the spirit of Burglin' Gnomes. The left mouse button stretches the left paw,
    // the right button the right one. A paw grips the first solid thing it touches: it drags loose props,
    // anchors on walls and partners without lifting them, and lets go on release. A gripping paw tethers
    // the cat: it walks away only as far as the arm reaches and drags a load only if the paws can move it.
    // A paw on a door leaf steers it using the cat's desired movement and the mouse stroke (FloorDoor, DoorRules).
    // The host runs the grips and the pulling forces. Every machine draws the paws from the snapshot;
    // the local cat also predicts its own open paws so they follow the mouse without delay.
    // The prefab Resources/MeowDeep/ReachArms holds the settings and the look of both paws.
    public sealed class ReachArms : MonoBehaviour
    {
        [Header("Длина и скорость")]
        [Tooltip("Длина руки от плеча до полностью вытянутой лапы, м.")]
        [SerializeField, Min(.2f)] float armLength = 1.1f;
        [Tooltip("Время вытягивания на полную длину, с.")]
        [SerializeField, Min(.01f)] float extendTime = .16f;
        [Tooltip("Время возврата лапы, с.")]
        [SerializeField, Min(.01f)] float retractTime = .12f;
        [Tooltip("Радиус лапы, которая упирается в поверхности, м.")]
        [SerializeField, Min(.01f)] float handRadius = .07f;

        [Header("Сила")]
        [Tooltip("Сила одной лапы, Н. Предмет поднимается, когда суммарная сила держащих его лап больше его веса.")]
        [SerializeField, Min(1f)] float pullStrength = 180f;
        [Tooltip("Жёсткость пружины между точкой хвата и целью лапы, Н/м.")]
        [SerializeField, Min(1f)] float stiffness = 320f;
        [Tooltip("Доля критического демпфирования пружины.")]
        [SerializeField, Range(0f, 2f)] float damping = .8f;
        [Tooltip("Пока лапа держит, кот не отходит от точки хвата дальше длины руки. Короткий рывок переносимого груза за пределом armLength * stretchLimit не срывает хват.")]
        [SerializeField, Min(1f)] float stretchLimit = 1.4f;
        [Tooltip("Ближайшее расстояние от глаз, на котором держится предмет, м.")]
        [SerializeField, Min(.1f)] float minHoldDistance = .5f;

        [Header("Плечи")]
        [Tooltip("Правое плечо относительно глаз в системе поворота тела: x вправо, y вверх, z вперёд. Левое зеркально.")]
        [SerializeField] Vector3 shoulderOffset = new Vector3(.17f, -.3f, .05f);
        [Tooltip("Насколько каждая лапа целится в свою сторону от прицела, м. Не даёт лапам скрещиваться.")]
        [SerializeField, Min(0f)] float aimSpread = .14f;
        [Tooltip("Как быстро лапы возвращают удерживаемый предмет в позу хвата и гасят раскачивание, 1/с. 0 - предмет свободно качается.")]
        [SerializeField, Min(0f)] float swingDamping = 8f;

        [Header("Хитбоксы")]
        [Tooltip("Радиус капсулы руки от плеча почти до лапы, м. Капсула выталкивает предметы, чтобы рука не проходила сквозь них. 0 - без хитбоксов.")]
        [SerializeField, Min(0f)] float hitboxRadius = .05f;
        [Tooltip("Насколько капсула не доходит до точки хвата, м. Предмет в лапах этого кота руки не толкают.")]
        [SerializeField, Min(0f)] float hitboxGap = .05f;
        [SerializeField] ReachArmView left, right;

        sealed class Grip
        {
            public ArmGrip kind;
            public Transform frame;   // Collider frame for surfaces, partner body or prop root.
            public Vector3 local;     // Grip point in that frame without scale.
            public Rigidbody body;
            public Vector3 normal;    // Outward normal of the gripped face in that frame.
            public int target;
            public FloorDoor door;    // The door whose leaf this paw holds.
            public float overstretchTime;

            public void Clear()
            {
                kind = ArmGrip.None;
                frame = null;
                body = null;
                target = 0;
                door = null;
                overstretchTime = 0f;
            }
        }

        // Where this cat holds a load: its centre in view space, so it follows the crosshair, and its turn in
        // the body's yaw frame, so looking up or down does not tip it towards the camera and onto the arms.
        // Both paws on one load pull their grip points towards this one pose, so their targets always agree.
        // A load on a joint, such as a lever handle, turns only as its joint allows, so the paws do not hold its turn.
        struct Hold
        {
            public Vector3 position;
            public Quaternion rotation;
            public Collider[] colliders;
            public bool jointed;
            public bool beam;         // PhysicsProp.Beam: both paws carry it by its centre of mass.
        }

        const float FaceSlope = .05f;
        const float PropGripGrace = .12f;
        const float PropGripExtraReach = .6f;

        static readonly List<ReachArms> all = new List<ReachArms>();
        readonly Dictionary<Rigidbody, Hold> holds = new Dictionary<Rigidbody, Hold>();
        readonly List<Rigidbody> released = new List<Rigidbody>();
        float lastYaw;
        bool looked;

        // A kinematic capsule along each stretched arm. Only the host moves it, so loose props are pushed
        // out of the arm instead of letting it pass through them. It ignores every cat's own capsule.
        sealed class Hitbox
        {
            public Rigidbody body;
            public CapsuleCollider shape;
        }

        readonly Hitbox[] hitboxes = new Hitbox[2];
        static readonly RaycastHit[] ground = new RaycastHit[8];
        readonly Grip leftGrip = new Grip(), rightGrip = new Grip();
        readonly float[] predicted = new float[2];
        readonly Vector3[] shownHand = new Vector3[2];
        readonly float[] shownExtend = new float[2];
        readonly bool[] placed = new bool[2];
        readonly bool[] touchingDoor = new bool[2];
        float lastDrag;
        bool dragged;

        // The fields describe a cat at its authored size; its sizes grow with ActorTuning.CatScale. The aim spread
        // does not: it must stay inside a partner's capsule, which keeps its size.
        public ArmSettings Settings => new ArmSettings
        {
            length = armLength * ActorTuning.CatScale, extendTime = extendTime, retractTime = retractTime,
            handRadius = handRadius * ActorTuning.CatScale, strength = pullStrength, stiffness = stiffness, damping = damping,
            stretchLimit = stretchLimit, minHold = minHoldDistance * ActorTuning.CatScale,
            shoulder = shoulderOffset * ActorTuning.CatScale, spread = aimSpread, steady = swingDamping
        };

        public float ArmLength
        {
            get => armLength;
            set => armLength = Mathf.Max(.2f, value);
        }

        internal bool Shown(bool leftPaw) => (leftPaw ? left : right) is { IsShown: true };

        internal IEnumerable<Renderer> Surfaces()
        {
            foreach (var view in new[] { left, right })
                if (view) foreach (var surface in view.Surfaces) yield return surface;
        }

        Transform leftShoulder, rightShoulder;

        internal static ReachArms Attach(Transform body, Transform leftShoulder = null, Transform rightShoulder = null)
        {
            var prefab = Resources.Load<ReachArms>("MeowDeep/ReachArms");
            var arms = prefab ? Instantiate(prefab, body, false) : Placeholder(body);
            arms.leftShoulder = leftShoulder;
            arms.rightShoulder = rightShoulder;
            arms.name = "Reach arms";
            arms.transform.localScale = Vector3.one * ActorTuning.CatScale;
            arms.Hide();
            return arms;
        }

        // A missing art asset keeps the mechanic playable with plain shapes.
        static ReachArms Placeholder(Transform body)
        {
            var root = new GameObject("Reach arms");
            root.transform.SetParent(body, false);
            var arms = root.AddComponent<ReachArms>();
            arms.left = PlaceholderArm(root.transform, "Left paw");
            arms.right = PlaceholderArm(root.transform, "Right paw");
            return arms;
        }

        static ReachArmView PlaceholderArm(Transform parent, string name)
        {
            var arm = new GameObject(name).AddComponent<ReachArmView>();
            arm.transform.SetParent(parent, false);
            var sleeve = new GameObject("Sleeve").transform;
            sleeve.SetParent(arm.transform, false);
            var tube = Primitive(PrimitiveType.Cylinder, sleeve, new Vector3(0, 0, .5f), new Vector3(.075f, .5f, .075f));
            tube.localRotation = Quaternion.Euler(90, 0, 0);
            var paw = Primitive(PrimitiveType.Sphere, arm.transform, Vector3.forward, new Vector3(.13f, .11f, .15f));
            arm.Bind(sleeve, paw);
            return arm;
        }

        static Transform Primitive(PrimitiveType type, Transform parent, Vector3 position, Vector3 scale)
        {
            var shape = GameObject.CreatePrimitive(type);
            // Remove the collider now: a deferred destroy would let this frame's paw casts hit it.
            DestroyImmediate(shape.GetComponent<Collider>());
            shape.transform.SetParent(parent, false);
            shape.transform.localPosition = position;
            shape.transform.localScale = scale;
            return shape.transform;
        }

        void OnEnable() => all.Add(this);

        void OnDisable()
        {
            all.Remove(this);
            leftGrip.Clear();
            rightGrip.Clear();
            ForgetHolds();
            DisableHitboxes();
        }

        void OnDestroy()
        {
            foreach (var box in hitboxes)
                if (box != null && box.body) Destroy(box.body.gameObject);
        }

        internal void Simulate(CrewMember actor, PilotInput input, float dt) => Simulate(actor, input, dt, actor.position);

        // Host: advance both paws for one physics step after the cat has moved from the feet position before.
        internal void Simulate(CrewMember actor, PilotInput input, float dt, Vector3 before)
        {
            // An item in the paws, an artifact or the selected quick slot, keeps both stretching paws folded.
            bool free = actor.CanAct && LootKinds.PawsEmpty(actor);
            var settings = Settings;
            Tether(actor, before, dt);
            var frame = ArmFrame.Of(actor);
            // The mouse stroke since the previous input turns a held door leaf.
            float stroke = dragged ? DoorRules.DragDelta(input.doorDrag, lastDrag) : 0f;
            lastDrag = input.doorDrag;
            dragged = true;
            var doorWalk = ActorTuning.Wish(input.move, frame.yaw) *
                (actor.crouched ? ActorTuning.WalkSpeed * ActorTuning.CrouchMultiplier : ActorTuning.WalkSpeed);
            actor.leftArm = Step(actor, frame, true, free && input.reachLeft, actor.leftArm, leftGrip, settings, stroke, dt, doorWalk);
            actor.rightArm = Step(actor, frame, false, free && input.reachRight, actor.rightArm, rightGrip, settings, stroke, dt, doorWalk);
            ForgetReleasedHolds();
            // Resolve both paws first so neither pulls using last step's grip or weight share.
            Haul(actor, frame, leftGrip, settings);
            Haul(actor, frame, rightGrip, settings);
            Steady(frame, settings, dt);
            PlaceHitboxes(actor, frame, settings);
        }

        // Brake the spin of every held load once per step, whether one paw holds it or both.
        void Steady(in ArmFrame frame, in ArmSettings s, float dt)
        {
            // A held load turns with the body, not with the pitch of the view.
            var viewSpin = looked && dt > 0f
                ? Vector3.up * (Mathf.DeltaAngle(lastYaw, frame.yaw) * Mathf.Deg2Rad / dt) : Vector3.zero;
            lastYaw = frame.yaw;
            looked = true;
            Brake(leftGrip.body, frame, viewSpin, s);
            if (rightGrip.body != leftGrip.body) Brake(rightGrip.body, frame, viewSpin, s);
        }

        void PlaceHitboxes(CrewMember actor, in ArmFrame frame, in ArmSettings s)
        {
            for (int side = 0; side < 2; side++)
            {
                var state = side == 0 ? actor.leftArm : actor.rightArm;
                var grip = side == 0 ? leftGrip : rightGrip;
                var shoulder = ArmRules.Shoulder(frame, side == 0, s);
                var hand = grip.kind == ArmGrip.None || !grip.frame ? state.hand
                    : grip.body ? grip.body.position + grip.body.rotation * grip.local : ArmRules.FromFrame(grip.frame, grip.local);
                var path = hand - shoulder;
                float radius = hitboxRadius * ActorTuning.CatScale;
                float span = path.magnitude - radius - hitboxGap * ActorTuning.CatScale;
                var box = hitboxes[side];
                if (hitboxRadius <= 0f || !actor.CanAct || state.extend < .05f || span < .1f)
                {
                    if (box != null && box.shape) box.shape.enabled = false;
                    continue;
                }
                box = HitboxFor(side);
                var direction = path / path.magnitude;
                var centre = shoulder + direction * (span * .5f);
                var turn = Quaternion.LookRotation(direction, Mathf.Abs(direction.y) > .99f ? Vector3.forward : Vector3.up);
                box.shape.radius = radius;
                box.shape.height = span + 2f * radius;
                if (!box.shape.enabled)
                {
                    box.body.position = centre;
                    box.body.rotation = turn;
                    box.shape.enabled = true;
                }
                else
                {
                    box.body.MovePosition(centre);
                    box.body.MoveRotation(turn);
                }
                // Cat capsules are re-enabled when a cat is placed, which forgets an ignored pair, so renew them.
                foreach (var other in all)
                    if (other.Controller) Physics.IgnoreCollision(box.shape, other.Controller);
                foreach (var hold in holds.Values) ArmsTouch(hold, false);
            }
        }

        CharacterController controller;
        CharacterController Controller => controller ? controller : controller = GetComponentInParent<CharacterController>();

        Hitbox HitboxFor(int side)
        {
            var box = hitboxes[side];
            if (box != null && box.body) return box;
            var holder = new GameObject(side == 0 ? "Left arm hitbox" : "Right arm hitbox")
            {
                layer = LayerMask.NameToLayer("Ignore Raycast")
            };
            // Beside the cat rather than under it, so the moving cat does not drag the kinematic body.
            holder.transform.SetParent(transform.parent ? transform.parent.parent : null, false);
            var body = holder.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            var shape = holder.AddComponent<CapsuleCollider>();
            shape.direction = 2;
            shape.enabled = false;
            return hitboxes[side] = new Hitbox { body = body, shape = shape };
        }

        void DisableHitboxes()
        {
            foreach (var box in hitboxes)
                if (box != null && box.shape) box.shape.enabled = false;
        }

        internal Collider ArmHitbox(bool leftPaw) => hitboxes[leftPaw ? 0 : 1]?.shape;

        // The capsule of some cat's stretched arm.
        internal static bool IsArm(Collider shape)
        {
            if (!shape) return false;
            foreach (var arms in all)
                foreach (var box in arms.hitboxes)
                    if (box != null && box.shape == shape) return true;
            return false;
        }

        void Brake(Rigidbody body, in ArmFrame frame, Vector3 viewSpin, in ArmSettings s)
        {
            if (!body || body.isKinematic || s.steady <= 0f || !holds.TryGetValue(body, out var hold) || hold.jointed) return;
            var goal = Quaternion.Euler(0, frame.yaw, 0) * hold.rotation;
            body.AddTorque(ArmRules.Steady(body.rotation, goal, body.angularVelocity, viewSpin,
                body.rotation * body.inertiaTensorRotation, body.inertiaTensor, Paws(body), s, hold.beam));
        }

        int Paws(Rigidbody body) => (leftGrip.body == body ? 1 : 0) + (rightGrip.body == body ? 1 : 0);

        void ForgetReleasedHolds()
        {
            if (holds.Count == 0) return;
            released.Clear();
            foreach (var body in holds.Keys)
                if (!body || (leftGrip.body != body && rightGrip.body != body)) released.Add(body);
            foreach (var body in released)
            {
                ArmsTouch(holds[body], true);
                holds.Remove(body);
            }
        }

        void ForgetHolds()
        {
            foreach (var hold in holds.Values) ArmsTouch(hold, true);
            holds.Clear();
        }

        // The arms of this cat pass around a load it holds: the face rule keeps it off them, and a physical push
        // would only fight the paws. Other props still bump into the arms.
        void ArmsTouch(Hold hold, bool touch)
        {
            if (hold.colliders == null) return;
            foreach (var box in hitboxes)
                if (box != null && box.shape)
                    foreach (var shape in hold.colliders)
                        if (shape) Physics.IgnoreCollision(box.shape, shape, !touch);
        }

        // Host: drop both grips at once, for example when the cat falls.
        internal void Release(CrewMember actor)
        {
            leftGrip.Clear();
            rightGrip.Clear();
            ForgetHolds();
            DisableHitboxes();
            dragged = false;
            actor.leftArm = default;
            actor.rightArm = default;
        }

        ArmState Step(CrewMember actor, in ArmFrame frame, bool leftPaw, bool reaching, ArmState state, Grip grip,
            in ArmSettings s, float stroke, float dt, Vector3 doorWalk)
        {
            if (!reaching) grip.Clear();
            var shoulder = ArmRules.Shoulder(frame, leftPaw, s);
            if (grip.kind != ArmGrip.None)
            {
                var anchor = grip.body ? grip.body.position + grip.body.rotation * grip.local :
                    grip.frame ? ArmRules.FromFrame(grip.frame, grip.local) : shoulder;
                // Out of stamina, the paws let their loads go.
                if (!grip.frame || !grip.frame.gameObject.activeInHierarchy || GripSlipped(grip, shoulder, anchor, s, dt) ||
                    grip.kind == ArmGrip.Prop && actor.stamina <= 0f)
                    grip.Clear();
                else
                {
                    if (grip.door && dt > 0f) grip.door.Drive(anchor, frame.eye, stroke, dt, doorWalk);
                    state.extend = 1f;
                    state.grip = grip.kind;
                    state.target = grip.target;
                    state.hand = grip.target != 0 ? grip.local : anchor;
                    state.normal = grip.target != 0 || !grip.frame ? grip.normal : grip.frame.rotation * grip.normal;
                    return state;
                }
            }

            state.extend = ArmRules.Extend(state.extend, reaching, s, dt);
            state.grip = ArmGrip.None;
            state.target = 0;
            state.normal = Vector3.zero;
            bool touched = ArmRules.Probe(frame, leftPaw, s, state.extend, out state.hand, out var contact);
            if (reaching && touched && Take(frame, contact, grip, s, actor.stamina >= ActorTuning.CarryMinStamina))
                return Step(actor, frame, leftPaw, true, state, grip, s, stroke, 0f, doorWalk);
            return state;
        }

        bool GripSlipped(Grip grip, Vector3 shoulder, Vector3 anchor, in ArmSettings s, float dt)
        {
            if (!ArmRules.Overstretched(shoulder, anchor, s))
            {
                grip.overstretchTime = 0f;
                return false;
            }
            if (!grip.body || !holds.TryGetValue(grip.body, out var hold) || hold.jointed) return true;
            // Let the spring catch a brief kick from the solver, while still releasing a load that moves away.
            float maximum = s.length * (s.stretchLimit + PropGripExtraReach);
            grip.overstretchTime += dt;
            return grip.overstretchTime >= PropGripGrace || (anchor - shoulder).sqrMagnitude > maximum * maximum;
        }

        internal static FloorDoor DoorLeaf(Collider shape)
        {
            var door = shape.GetComponentInParent<FloorDoor>();
            return door && door.Grabbable(shape) ? door : null;
        }

        // The grip point is where the paw touches the surface. Draw pulls the drawn paw back out of it.
        // A tired cat's paw only rests on a loose prop until some stamina has returned.
        bool Take(in ArmFrame frame, RaycastHit contact, Grip grip, in ArmSettings s, bool canCarry)
        {
            var kind = ArmRules.Classify(contact.collider, frame.self);
            if (kind == ArmGrip.None || kind == ArmGrip.Prop && !canCarry) return false;
            grip.kind = kind;
            grip.body = null;
            grip.target = 0;
            grip.door = null;
            grip.frame = contact.collider.transform;
            switch (kind)
            {
                case ArmGrip.Crew:
                    var mate = contact.collider.GetComponentInParent<ActorView>();
                    var member = Expedition.I ? Expedition.I.State.Find(mate.Id) : null;
                    grip.frame = mate.transform;
                    if (member != null) grip.target = member.index + 1;
                    break;
                case ArmGrip.Prop:
                    grip.body = contact.collider.attachedRigidbody;
                    grip.frame = grip.body.transform;
                    var prop = grip.body.GetComponent<PhysicsProp>();
                    if (prop) grip.target = prop.Id;
                    grip.local = Quaternion.Inverse(grip.body.rotation) * (contact.point - grip.body.position);
                    grip.normal = Quaternion.Inverse(grip.body.rotation) * contact.normal;
                    // The first paw on a load fixes where it is held; a second paw joins that same pose.
                    if (!holds.ContainsKey(grip.body))
                    {
                        var inverse = Quaternion.Inverse(frame.look);
                        var offset = inverse * (contact.point - frame.eye);
                        float distance = offset.magnitude;
                        var shift = distance > .0001f ? offset * (ArmRules.Hold(distance, s) / distance - 1f) : Vector3.forward * s.minHold;
                        holds[grip.body] = new Hold
                        {
                            position = inverse * (grip.body.position - frame.eye) + shift,
                            rotation = Quaternion.Inverse(Quaternion.Euler(0, frame.yaw, 0)) * grip.body.rotation,
                            colliders = grip.body.GetComponentsInChildren<Collider>(),
                            jointed = grip.body.GetComponent<Joint>(),
                            beam = prop && prop.Beam
                        };
                    }
                    return true;
            }
            grip.local = ArmRules.ToFrame(grip.frame, contact.point);
            grip.normal = Quaternion.Inverse(grip.frame.rotation) * contact.normal;
            // A door leaf turns with the leaf, so the paw stays on it while it swings.
            if (kind == ArmGrip.Surface) grip.door = DoorLeaf(contact.collider);
            return true;
        }

        // Every gripping paw holds the cat within one arm length of its grip. The host applies it after the
        // motion step; the local client applies the same rule to its prediction, so walking into the limit
        // does not snap back.
        internal void Tether(CrewMember actor, Vector3 before, float dt)
        {
            if (actor.leftArm.grip == ArmGrip.None && actor.rightArm.grip == ArmGrip.None) return;
            var s = Settings;
            var frame = ArmFrame.Of(actor);
            var after = actor.position;
            var feet = after;
            for (int side = 0; side < 2; side++)
            {
                var state = side == 0 ? actor.leftArm : actor.rightArm;
                if (state.grip == ArmGrip.None || !Resolve(state, out var anchor, out _)) continue;
                var offset = ArmRules.Shoulder(frame, side == 0, s) - after;
                feet = ArmRules.Tether(before, feet, offset, anchor, s.length);
            }
            if (feet == after) return;
            actor.position = feet;
            float vertical = actor.velocity.y;
            actor.velocity = dt > 0f ? ActorTuning.Horizontal(feet - before) / dt : Vector3.zero;
            actor.velocity.y = vertical;
            var body = ActorStage.Body(actor);
            if (body) body.Place(feet);
        }

        // The pull acts at the gripped point, so a crate swings under the paw. Both paws of one cat on a beam pull
        // its centre of mass to where the hold pose puts it instead: the plank rides level in front of the cat,
        // even when it was taken by one end, and Brake turns it with the view.
        void Haul(CrewMember actor, in ArmFrame frame, Grip grip, in ArmSettings s)
        {
            var body = grip.body;
            if (!body || body.isKinematic || !holds.TryGetValue(body, out var hold)) return;
            var anchor = body.position + body.rotation * grip.local;
            var turn = Quaternion.Euler(0, frame.yaw, 0) * hold.rotation;
            var target = HoldCentre(body, hold, frame, s) + turn * grip.local;
            if (ArmRules.Carries(hold.beam, Paws(body)))
            {
                target += turn * (body.centerOfMass - grip.local);
                anchor = body.worldCenterOfMass;
            }
            // Damp the motion relative to the walking cat, so a carried crate does not trail behind.
            var velocity = body.GetPointVelocity(anchor) - ActorTuning.Horizontal(actor.velocity);
            var force = ArmRules.Pull(anchor, target, velocity, body.mass, Holders(body), -Physics.gravity.y, s);
            // A cat cannot lift the crate it stands on and ride it upwards.
            if (StandsOn(actor, body)) force.y = Mathf.Min(force.y, 0f);
            body.AddForceAtPosition(force, anchor, ForceMode.Force);
        }

        // Where the held load's centre should be: in front of the crosshair, moved back as far as needed so that
        // every paw of this cat on it still reaches its face from the outside.
        Vector3 HoldCentre(Rigidbody body, Hold hold, in ArmFrame frame, in ArmSettings s)
        {
            var turn = Quaternion.Euler(0, frame.yaw, 0) * hold.rotation;
            var centre = frame.eye + frame.look * hold.position;
            for (int pass = 0; pass < 2; pass++)
                for (int side = 0; side < 2; side++)
                {
                    var grip = side == 0 ? leftGrip : rightGrip;
                    if (grip.body != body) continue;
                    var target = centre + turn * grip.local;
                    var shoulder = ArmRules.Shoulder(frame, side == 0, s);
                    centre += ArmRules.FaceTowards(target, turn * grip.normal, shoulder, FaceSlope) - target;
                }
            return centre;
        }

        static int Holders(Rigidbody body)
        {
            int count = 0;
            foreach (var arms in all)
            {
                if (arms.leftGrip.body == body) count++;
                if (arms.rightGrip.body == body) count++;
            }
            return Mathf.Max(1, count);
        }

        static bool StandsOn(CrewMember actor, Rigidbody body)
        {
            const float radius = .2f;
            int count = Physics.SphereCastNonAlloc(actor.position + Vector3.up * (radius + .1f), radius, Vector3.down, ground,
                .25f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (ground[i].rigidbody == body) return true;
            return false;
        }

        void Hide()
        {
            if (left) left.Show(false);
            if (right) right.Show(false);
            predicted[0] = predicted[1] = 0;
            placed[0] = placed[1] = false;
            touchingDoor[0] = touchingDoor[1] = false;
        }

        // Every machine: draw both paws. The local cat predicts its open paws from its own buttons and view.
        internal void Present(CrewMember actor, bool local, in ArmFrame frame, float dt)
        {
            if (!actor.CanAct || !LootKinds.PawsEmpty(actor))
            {
                Hide();
                return;
            }
            var settings = Settings;
            Draw(left, 0, actor.leftArm, local, ActorStage.Reaching(true), frame, settings, dt);
            Draw(right, 1, actor.rightArm, local, ActorStage.Reaching(false), frame, settings, dt);
        }

        void Draw(ReachArmView view, int side, ArmState state, bool local, bool pressed, in ArmFrame frame,
            in ArmSettings s, float dt)
        {
            bool leftPaw = side == 0;
            float extend;
            Vector3 hand;
            touchingDoor[side] = false;
            if (state.grip != ArmGrip.None && Resolve(state, out var anchor, out var normal, true))
            {
                extend = 1f;
                // The grip lies on the surface; the drawn paw rests on it from the outside.
                hand = normal.sqrMagnitude > .25f ? anchor + normal.normalized * s.handRadius
                    : Vector3.MoveTowards(anchor, ArmRules.Shoulder(frame, leftPaw, s), s.handRadius);
                predicted[side] = 1f;
            }
            else if (local)
            {
                // Open paws follow the local buttons and mouse at once; the host confirms grips.
                predicted[side] = ArmRules.Extend(predicted[side], pressed, s, dt);
                extend = predicted[side];
                bool touched = ArmRules.Probe(frame, leftPaw, s, extend, out hand, out var contact);
                touchingDoor[side] = pressed && touched && DoorLeaf(contact.collider);
            }
            else
            {
                float blend = placed[side] ? 1f - Mathf.Exp(-20f * dt) : 1f;
                extend = Mathf.Lerp(shownExtend[side], state.extend, blend);
                hand = Vector3.Lerp(shownHand[side], state.hand, blend);
            }
            shownExtend[side] = extend;
            shownHand[side] = hand;
            placed[side] = true;
            if (!view) return;
            bool visible = extend > .02f;
            view.Show(visible);
            if (visible)
            {
                var joint = leftPaw ? leftShoulder : rightShoulder;
                view.Pose(joint ? joint.position : ArmRules.Shoulder(frame, leftPaw, s), hand, state.grip);
            }
        }

        static bool Resolve(ArmState state, out Vector3 hand, out Vector3 normal, bool drawn = false)
        {
            hand = state.hand;
            normal = state.normal;
            if (state.target == 0) return true;
            Transform frame = null;
            if (state.grip == ArmGrip.Prop)
            {
                var prop = PhysicsProp.Find(state.target);
                if (prop) frame = prop.transform;
            }
            else if (state.grip == ArmGrip.Crew && Expedition.I)
            {
                foreach (var member in Expedition.I.State.crew)
                    if (member.index == state.target - 1)
                    {
                        var body = ActorStage.Body(member);
                        if (body) frame = drawn ? body.DrawRoot : body.transform;
                        break;
                    }
            }
            if (!frame) return false;
            hand = ArmRules.FromFrame(frame, state.hand);
            normal = frame.rotation * state.normal;
            return true;
        }

        internal ArmGrip Holding(bool leftPaw) => (leftPaw ? leftGrip : rightGrip).kind;
        // The local cat's own open paw has just reached a door leaf, before the host confirms the grip.
        internal bool TouchesDoor(bool leftPaw) => touchingDoor[leftPaw ? 0 : 1];
        internal Vector3 DrawnHand(bool leftPaw) => shownHand[leftPaw ? 0 : 1];
        internal bool Visible(bool leftPaw) => (leftPaw ? left : right) && (leftPaw ? left : right).IsShown;
    }
}
