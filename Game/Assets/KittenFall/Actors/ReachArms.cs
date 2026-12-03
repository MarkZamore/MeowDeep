using System.Collections.Generic;
using UnityEngine;

namespace MeowDeep
{
    // Two stretching paws in the spirit of Burglin' Gnomes. The left mouse button stretches the left paw,
    // the right button the right one. A paw grips the first solid thing it touches: it drags loose props,
    // anchors on walls and partners without lifting them, and lets go on release. A gripping paw tethers
    // the cat: it walks away only as far as the arm reaches and drags a load only if the paws can move it.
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
        [Tooltip("Пока лапа держит, кот не отходит от точки хвата дальше длины руки. Хват срывается, только если сама точка уехала дальше armLength * stretchLimit от плеча.")]
        [SerializeField, Min(1f)] float stretchLimit = 1.4f;
        [Tooltip("Ближайшее расстояние от глаз, на котором держится предмет, м.")]
        [SerializeField, Min(.1f)] float minHoldDistance = .5f;

        [Header("Плечи")]
        [Tooltip("Правое плечо относительно глаз в системе поворота тела: x вправо, y вверх, z вперёд. Левое зеркально.")]
        [SerializeField] Vector3 shoulderOffset = new Vector3(.17f, -.3f, .05f);
        [Tooltip("Насколько каждая лапа целится в свою сторону от прицела, м. Не даёт лапам скрещиваться.")]
        [SerializeField, Min(0f)] float aimSpread = .14f;
        [SerializeField] ReachArmView left, right;

        sealed class Grip
        {
            public ArmGrip kind;
            public Transform frame;   // Collider frame for surfaces, partner body or prop root.
            public Vector3 local;     // Grip point in that frame without scale.
            public Rigidbody body;
            public Vector3 view;      // Where the load stays relative to the eyes, in view space.
            public int target;

            public void Clear()
            {
                kind = ArmGrip.None;
                frame = null;
                body = null;
                target = 0;
            }
        }

        static readonly List<ReachArms> all = new List<ReachArms>();
        static readonly RaycastHit[] ground = new RaycastHit[8];
        readonly Grip leftGrip = new Grip(), rightGrip = new Grip();
        readonly float[] predicted = new float[2];
        readonly Vector3[] shownHand = new Vector3[2];
        readonly float[] shownExtend = new float[2];
        readonly bool[] placed = new bool[2];

        public ArmSettings Settings => new ArmSettings
        {
            length = armLength, extendTime = extendTime, retractTime = retractTime, handRadius = handRadius,
            strength = pullStrength, stiffness = stiffness, damping = damping, stretchLimit = stretchLimit,
            minHold = minHoldDistance, shoulder = shoulderOffset, spread = aimSpread
        };

        public float ArmLength
        {
            get => armLength;
            set => armLength = Mathf.Max(.2f, value);
        }

        internal IEnumerable<Renderer> Surfaces()
        {
            foreach (var view in new[] { left, right })
                if (view) foreach (var surface in view.Surfaces) yield return surface;
        }

        internal static ReachArms Attach(Transform body)
        {
            var prefab = Resources.Load<ReachArms>("MeowDeep/ReachArms");
            var arms = prefab ? Instantiate(prefab, body, false) : Placeholder(body);
            arms.name = "Reach arms";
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
        }

        internal void Simulate(CrewMember actor, PilotInput input, float dt) => Simulate(actor, input, dt, actor.position);

        // Host: advance both paws for one physics step after the cat has moved from the feet position before.
        internal void Simulate(CrewMember actor, PilotInput input, float dt, Vector3 before)
        {
            bool free = actor.CanAct && actor.held == 0;
            var settings = Settings;
            Tether(actor, before, dt);
            var frame = ArmFrame.Of(actor);
            actor.leftArm = Step(actor, frame, true, free && input.reachLeft, actor.leftArm, leftGrip, settings, dt);
            actor.rightArm = Step(actor, frame, false, free && input.reachRight, actor.rightArm, rightGrip, settings, dt);
        }

        // Host: drop both grips at once, for example when the cat falls.
        internal void Release(CrewMember actor)
        {
            leftGrip.Clear();
            rightGrip.Clear();
            actor.leftArm = default;
            actor.rightArm = default;
        }

        ArmState Step(CrewMember actor, in ArmFrame frame, bool leftPaw, bool reaching, ArmState state, Grip grip,
            in ArmSettings s, float dt)
        {
            if (!reaching) grip.Clear();
            var shoulder = ArmRules.Shoulder(frame, leftPaw, s);
            if (grip.kind != ArmGrip.None)
            {
                var anchor = grip.body ? grip.body.position + grip.body.rotation * grip.local :
                    grip.frame ? ArmRules.FromFrame(grip.frame, grip.local) : shoulder;
                if (!grip.frame || !grip.frame.gameObject.activeInHierarchy || ArmRules.Overstretched(shoulder, anchor, s))
                    grip.Clear();
                else
                {
                    if (grip.kind == ArmGrip.Prop) Haul(actor, frame, grip, anchor, s);
                    state.extend = 1f;
                    state.grip = grip.kind;
                    state.target = grip.target;
                    state.hand = grip.target != 0 ? grip.local : anchor;
                    return state;
                }
            }

            state.extend = ArmRules.Extend(state.extend, reaching, s, dt);
            state.grip = ArmGrip.None;
            state.target = 0;
            bool touched = ArmRules.Probe(frame, leftPaw, s, state.extend, out state.hand, out var contact);
            if (reaching && touched && Take(frame, contact, state.hand, grip, s))
                return Step(actor, frame, leftPaw, true, state, grip, s, 0f);
            return state;
        }

        // The grip point is the centre of the paw resting on the surface, so the paw is drawn outside it.
        bool Take(in ArmFrame frame, RaycastHit contact, Vector3 hand, Grip grip, in ArmSettings s)
        {
            var kind = ArmRules.Classify(contact.collider, frame.self);
            if (kind == ArmGrip.None) return false;
            grip.kind = kind;
            grip.body = null;
            grip.target = 0;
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
                    grip.local = Quaternion.Inverse(grip.body.rotation) * (hand - grip.body.position);
                    // Both paws keep their own place in view, so two paws on one crate do not fight.
                    var offset = Quaternion.Inverse(frame.look) * (hand - frame.eye);
                    float distance = offset.magnitude;
                    grip.view = distance > .0001f ? offset * (ArmRules.Hold(distance, s) / distance) : Vector3.forward * s.minHold;
                    return true;
            }
            grip.local = ArmRules.ToFrame(grip.frame, hand);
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
                if (state.grip == ArmGrip.None || !Resolve(state, out var anchor)) continue;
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

        // The pull acts at the gripped point, so a crate swings under the paw.
        void Haul(CrewMember actor, in ArmFrame frame, Grip grip, Vector3 anchor, in ArmSettings s)
        {
            var body = grip.body;
            if (body.isKinematic) return;
            var target = frame.eye + frame.look * grip.view;
            // Damp the motion relative to the walking cat, so a carried crate does not trail behind.
            var velocity = body.GetPointVelocity(anchor) - ActorTuning.Horizontal(actor.velocity);
            var force = ArmRules.Pull(anchor, target, velocity, body.mass, Holders(body), -Physics.gravity.y, s);
            // A cat cannot lift the crate it stands on and ride it upwards.
            if (StandsOn(actor, body)) force.y = Mathf.Min(force.y, 0f);
            body.AddForceAtPosition(force, anchor, ForceMode.Force);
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
        }

        // Every machine: draw both paws. The local cat predicts its open paws from its own buttons and view.
        internal void Present(CrewMember actor, bool local, float yaw, float pitch, float dt)
        {
            if (!actor.CanAct || actor.held != 0)
            {
                Hide();
                return;
            }
            var settings = Settings;
            var frame = local ? ArmFrame.Of(actor, yaw, pitch) : ArmFrame.Of(actor);
            Draw(left, 0, actor.leftArm, local, ActorStage.Reaching(true), frame, settings, dt);
            Draw(right, 1, actor.rightArm, local, ActorStage.Reaching(false), frame, settings, dt);
        }

        void Draw(ReachArmView view, int side, ArmState state, bool local, bool pressed, in ArmFrame frame,
            in ArmSettings s, float dt)
        {
            bool leftPaw = side == 0;
            float extend;
            Vector3 hand;
            if (state.grip != ArmGrip.None && Resolve(state, out var anchor))
            {
                extend = 1f;
                hand = anchor;
                predicted[side] = 1f;
            }
            else if (local)
            {
                // Open paws follow the local buttons and mouse at once; the host confirms grips.
                predicted[side] = ArmRules.Extend(predicted[side], pressed, s, dt);
                extend = predicted[side];
                ArmRules.Probe(frame, leftPaw, s, extend, out hand, out _);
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
            if (visible) view.Pose(ArmRules.Shoulder(frame, leftPaw, s), hand, state.grip);
        }

        static bool Resolve(ArmState state, out Vector3 hand)
        {
            hand = state.hand;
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
                        if (body) frame = body.transform;
                        break;
                    }
            }
            if (!frame) return false;
            hand = ArmRules.FromFrame(frame, state.hand);
            return true;
        }

        internal ArmGrip Holding(bool leftPaw) => (leftPaw ? leftGrip : rightGrip).kind;
        internal bool Visible(bool leftPaw) => (leftPaw ? left : right) && (leftPaw ? left : right).IsShown;
    }
}
