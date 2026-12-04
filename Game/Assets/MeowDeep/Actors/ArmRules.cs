using System;
using UnityEngine;

namespace MeowDeep
{
    // The tunable numbers of the stretching paws. ReachArms fills them from its serialized fields.
    [Serializable]
    public struct ArmSettings
    {
        public float length;        // Metres from the shoulder to a fully stretched paw.
        public float extendTime;    // Seconds to stretch to full length.
        public float retractTime;   // Seconds to fold back.
        public float handRadius;    // Radius of the paw that stops on surfaces.
        public float strength;      // Newtons one paw can pull with. Two paws on one load add up.
        public float stiffness;     // Newtons per metre between the gripped point and the paw target.
        public float damping;       // Fraction of critical damping of that spring.
        public float stretchLimit;  // The grip breaks if the gripped point itself moves past length * stretchLimit.
        public float spread;        // Each paw aims this far to its side of the crosshair, so the paws never cross.
        public float steady;        // Per second: how fast held paws turn a load back to its hold pose and stop its spin.
        public float minHold;       // Nearest distance from the eyes at which a pulled load is held.
        public Vector3 shoulder;    // Right shoulder in the body's yaw frame relative to the eyes. The left one is mirrored.

        public static ArmSettings Default => new ArmSettings
        {
            length = 1.1f, extendTime = .16f, retractTime = .12f, handRadius = .07f,
            strength = 180f, stiffness = 320f, damping = .8f, stretchLimit = 1.4f, spread = .14f, steady = 8f, minHold = .5f,
            shoulder = new Vector3(.17f, -.3f, .05f)
        };
    }

    // Where a cat looks from. The local view uses the current mouse angles; the host uses the last input.
    public readonly struct ArmFrame
    {
        public readonly Vector3 eye;
        public readonly float yaw;
        public readonly Quaternion look;
        public readonly string self;

        public ArmFrame(Vector3 eye, float yaw, float pitch, string self)
        {
            this.eye = eye;
            this.yaw = yaw;
            look = Quaternion.Euler(pitch, yaw, 0);
            this.self = self;
        }

        public Vector3 Forward => look * Vector3.forward;
        public static ArmFrame Of(CrewMember actor) => new ArmFrame(CrewMotion.Eyes(actor), actor.yaw, actor.pitch, actor.id);
        public static ArmFrame Of(CrewMember actor, float yaw, float pitch) => new ArmFrame(CrewMotion.Eyes(actor), yaw, pitch, actor.id);
    }

    public static class ArmRules
    {
        static readonly RaycastHit[] hits = new RaycastHit[32];

        public static float Extend(float current, bool reaching, in ArmSettings s, float dt) => reaching
            ? Mathf.MoveTowards(current, 1f, dt / Mathf.Max(.01f, s.extendTime))
            : Mathf.MoveTowards(current, 0f, dt / Mathf.Max(.01f, s.retractTime));

        public static Vector3 Shoulder(in ArmFrame frame, bool left, in ArmSettings s) =>
            frame.eye + Quaternion.Euler(0, frame.yaw, 0) * new Vector3(left ? -s.shoulder.x : s.shoulder.x, s.shoulder.y, s.shoulder.z);

        // An open paw travels from the shoulder to its side of the point under the crosshair, at most one
        // arm length from the eyes, and stops on the first solid surface. Contact is reported once the paw
        // reaches it. The hand is the centre of the paw, so a resting paw stays outside the surface.
        public static bool Probe(in ArmFrame frame, bool left, in ArmSettings s, float extend,
            out Vector3 hand, out RaycastHit contact)
        {
            var shoulder = Shoulder(frame, left, s);
            var aim = frame.eye + frame.Forward * s.length;
            if (Cast(frame.eye, frame.Forward, 0f, s.length, frame.self, out var sight)) aim = sight.point;
            aim += Quaternion.Euler(0, frame.yaw, 0) * Vector3.right * (left ? -s.spread : s.spread);
            var path = aim - shoulder;
            float full = path.magnitude;
            var direction = full > .0001f ? path / full : frame.Forward;
            float reach = Mathf.Min(full, s.length) * Mathf.Clamp01(extend);
            hand = shoulder + direction * reach;
            if (!Cast(shoulder, direction, s.handRadius, reach, frame.self, out contact)) return false;
            hand = shoulder + direction * contact.distance;
            return true;
        }

        // Nearest solid hit, ignoring the cat itself and anything the cast starts inside.
        public static bool Cast(Vector3 from, Vector3 direction, float radius, float distance, string self, out RaycastHit nearest)
        {
            nearest = default;
            if (distance <= 0f) return false;
            int count = radius > 0f
                ? Physics.SphereCastNonAlloc(from, radius, direction, hits, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                : Physics.RaycastNonAlloc(from, direction, hits, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float best = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit.distance <= 0f || hit.distance >= best || CrewMotion.IsActor(hit.collider, self)) continue;
                best = hit.distance;
                nearest = hit;
            }
            return best < float.PositiveInfinity;
        }

        // Partners and walls take no force: a paw only anchors on them. Loose rigid bodies can be pulled.
        public static ArmGrip Classify(Collider collider, string self)
        {
            if (!collider || collider.isTrigger) return ArmGrip.None;
            var view = collider.GetComponentInParent<ActorView>();
            if (view) return view.Id == self ? ArmGrip.None : ArmGrip.Crew;
            var body = collider.attachedRigidbody;
            return body && !body.isKinematic ? ArmGrip.Prop : ArmGrip.Surface;
        }

        // A load is held at the distance at which it was grabbed, inside the reach of the arm.
        public static float Hold(float grabbedAt, in ArmSettings s) => Mathf.Clamp(grabbedAt, s.minHold, s.length);

        // A gripped paw is a rope of one arm length. The cat may walk while the shoulder stays within it,
        // or closer than it already was. Otherwise the step is cut short along its horizontal path, so a load
        // the paws cannot drag holds the cat in place. Positions on that path were already swept by the move.
        public static Vector3 Tether(Vector3 before, Vector3 after, Vector3 shoulderOffset, Vector3 anchor, float limit)
        {
            float Reach(Vector3 feet) => (anchor - feet - shoulderOffset).magnitude;
            float allowed = Mathf.Max(limit, Reach(before));
            if (Reach(after) <= allowed) return after;
            Vector3 At(float t) => new Vector3(Mathf.Lerp(before.x, after.x, t), after.y, Mathf.Lerp(before.z, after.z, t));
            float low = 0f, high = 1f;
            for (int i = 0; i < 12; i++)
            {
                float middle = (low + high) * .5f;
                if (Reach(At(middle)) <= allowed) low = middle;
                else high = middle;
            }
            return At(low);
        }

        public static bool Overstretched(Vector3 shoulder, Vector3 anchor, in ArmSettings s)
        {
            float limit = s.length * s.stretchLimit;
            return (anchor - shoulder).sqrMagnitude > limit * limit;
        }

        // A damped spring pulls the gripped point to the paw target. The spring takes the strength first,
        // so a heavy load can still be dragged; what remains holds the paw's share of the weight.
        // A load is lifted only when the paws holding it together are stronger than its weight.
        public static Vector3 Pull(Vector3 anchor, Vector3 target, Vector3 pointVelocity, float mass, int holders,
            float gravity, in ArmSettings s)
        {
            mass = Mathf.Max(.01f, mass);
            float damping = 2f * Mathf.Sqrt(s.stiffness * mass) * s.damping;
            var spring = Vector3.ClampMagnitude((target - anchor) * s.stiffness - pointVelocity * damping, s.strength);
            float lift = Mathf.Min(gravity * mass / Mathf.Max(1, holders), s.strength - spring.magnitude);
            return spring + Vector3.up * Mathf.Max(0f, lift);
        }

        // Paws hold a load firmly: a critically damped turn brings it back to its hold pose and brakes its spin
        // relative to the turning body, instead of letting it swing round the line through the grips.
        // The torque is limited by the strength of the holding paws, so a heavy load still sags. Both paws on a beam
        // carry it by its centre of mass instead (ReachArms.Haul), so its weight tips it no more and the limit
        // follows its inertia: a long plank turns as briskly as a short one, at BeamTurn at most.
        public static Vector3 Steady(Quaternion rotation, Quaternion goal, Vector3 spin, Vector3 viewSpin,
            Quaternion inertiaFrame, Vector3 inertia, int paws, in ArmSettings s, bool beam = false)
        {
            (goal * Quaternion.Inverse(rotation)).ToAngleAxis(out float angle, out var axis);
            if (angle > 180f) angle -= 360f;
            var error = Mathf.Abs(angle) > .01f && float.IsFinite(axis.x) ? axis * (angle * Mathf.Deg2Rad) : Vector3.zero;
            var acceleration = error * (s.steady * s.steady * .25f) + (viewSpin - spin) * s.steady;
            var local = Quaternion.Inverse(inertiaFrame) * acceleration;
            var torque = inertiaFrame * Vector3.Scale(inertia, local);
            float limit = Carries(beam, paws) ? BeamTurn * Mathf.Max(inertia.x, Mathf.Max(inertia.y, inertia.z))
                : s.strength * .15f * Mathf.Max(1, paws);
            return Vector3.ClampMagnitude(torque, limit);
        }

        // Angular acceleration in rad/s² with which two paws turn a beam towards its hold pose.
        public const float BeamTurn = 9f;

        // A beam needs both paws of one cat: a single paw only drags it by its end.
        public static bool Carries(bool beam, int paws) => beam && paws >= 2;

        // A paw holds a face from the side its shoulder is on. If a held target would put the shoulder behind the
        // gripped face, the arm would reach through the load, so the target moves back along the face normal
        // until the arm meets the face at least at the given slope (rise per metre of arm).
        public static Vector3 FaceTowards(Vector3 target, Vector3 normal, Vector3 shoulder, float slope)
        {
            var arm = shoulder - target;
            float rise = Vector3.Dot(arm, normal);
            float need = arm.magnitude * slope;
            return rise >= need ? target : target - normal * (need - rise);
        }

        // Rigid frames without scale, so a scaled crate keeps grip points on its surface.
        public static Vector3 ToFrame(Transform frame, Vector3 world) => Quaternion.Inverse(frame.rotation) * (world - frame.position);
        public static Vector3 FromFrame(Transform frame, Vector3 local) => frame.position + frame.rotation * local;
    }
}
