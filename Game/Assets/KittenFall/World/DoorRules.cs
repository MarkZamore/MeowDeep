using UnityEngine;

namespace MeowDeep
{
    // Pure rules of a swinging floor door. An angle is a fraction of the authored open turn: 0 shut, 1 open to the
    // leaf's forward side, -1 open to the other side. A spin is a fraction of that turn per second.
    public static class DoorRules
    {
        // The mouse stroke on a door travels as a running total that wraps at this value, so a lost or repeated
        // input never turns the leaf twice.
        public const float DragWrap = 3600f;

        public static float AddDrag(float total, float stroke) => Mathf.Repeat(total + stroke, DragWrap);

        // The stroke since the last total, in degrees of mouse movement. Two inputs never lie half a wrap apart.
        public static float DragDelta(float current, float last) =>
            Mathf.Repeat(current - last + DragWrap * .5f, DragWrap) - DragWrap * .5f;

        // The spin a paw asks for. A mouse stroke forward moves the gripped point away from the cat, a stroke back
        // towards it, and a faster stroke moves it faster. Only the part of that motion along the way the point can
        // turn moves the leaf, so a leaf seen edge-on barely gives. `toGrip` runs from the cat to the gripped point,
        // `turn` is how far that point moves per unit of angle.
        public static float PawSpin(Vector3 toGrip, Vector3 turn, float stroke, float dt, float openAngle)
        {
            toGrip.y = 0f;
            turn.y = 0f;
            float lever = turn.magnitude;
            if (dt <= 0f || lever < 1e-4f || toGrip.sqrMagnitude < 1e-6f) return 0f;
            float speed = stroke * ActorTuning.DoorMouseReach / dt * Vector3.Dot(toGrip.normalized, turn / lever);
            float limit = ActorTuning.DoorPawSpeed / Mathf.Max(1f, openAngle);
            return Mathf.Clamp(speed / lever, -limit, limit);
        }

        // A paw speeds the leaf up or brakes it towards the spin it asks for, as fast as its strength allows.
        public static float Steer(float spin, float goal, int paws, float dt, float openAngle) =>
            Mathf.MoveTowards(spin, goal, ActorTuning.DoorPawAcceleration / Mathf.Max(1f, openAngle) * Mathf.Max(1, paws) * dt);

        // A deliberate walk into the face of the leaf pushes it. Grazing the edge or treading lightly does not.
        internal static float BodyPushSpeed(Vector3 intendedVelocity, Vector3 contactNormal)
        {
            float approach = -Vector3.Dot(intendedVelocity, ActorTuning.Horizontal(contactNormal));
            return approach < ActorTuning.DoorBodyMinSpeed ? 0f :
                ActorTuning.DoorBodySpeed * Mathf.Clamp01(approach / ActorTuning.WalkSpeed);
        }

        // A free leaf slows down: in proportion to its speed, and by the steady drag of the hinge.
        public static float Coast(float spin, float dt, float openAngle)
        {
            spin *= Mathf.Exp(-ActorTuning.DoorFriction * dt);
            return Mathf.MoveTowards(spin, 0f, ActorTuning.DoorHingeDrag / Mathf.Max(1f, openAngle) * dt);
        }

        // One step of the leaf. It stops at both open sides and bounces back off them.
        public static float Advance(float angle, ref float spin, float dt)
        {
            float next = angle + spin * dt;
            if (next > 1f)
            {
                next = 1f;
                if (spin > 0f) spin *= -ActorTuning.DoorBounce;
            }
            else if (next < -1f)
            {
                next = -1f;
                if (spin < 0f) spin *= -ActorTuning.DoorBounce;
            }
            return next;
        }

        // A slow leaf close to the frame latches shut.
        public static bool Latches(float angle, float spin, float openAngle) =>
            Mathf.Abs(angle) * openAngle < ActorTuning.DoorLatchAngle && Mathf.Abs(spin) * openAngle < ActorTuning.DoorLatchSpeed;

        // Which way a shove at the end of `arm` (from the hinge) along `direction` turns the leaf: +1 towards its
        // forward side, -1 the other way, 0 when it shoves along the leaf or at the hinge.
        public static int ShoveSide(Vector3 arm, Vector3 direction, Vector3 axis)
        {
            arm = Vector3.ProjectOnPlane(arm, axis);
            direction = Vector3.ProjectOnPlane(direction, axis);
            if (arm.sqrMagnitude < 1e-4f || direction.sqrMagnitude < 1e-4f) return 0;
            float torque = Vector3.Dot(Vector3.Cross(arm.normalized, direction.normalized), axis);
            return torque > .1f ? 1 : torque < -.1f ? -1 : 0;
        }

        // The way the leaf turned to `angle` swings away from a body at `point`: -1 when the body stands on the side
        // a positive turn moves the leaf to, +1 otherwise. A shove at the hinge or along the leaf uses it.
        public static int AwaySide(in Leaf leaf, Vector3 hinge, Vector3 point, float angle)
        {
            var turn = Quaternion.AngleAxis(angle * leaf.openAngle, leaf.axis);
            float side = Vector3.Dot(Vector3.ProjectOnPlane(point - hinge, leaf.axis), turn * leaf.across) - leaf.middle;
            return side > 0f ? -1 : 1;
        }

        // A leaf seen from above: a thick strip that turns round the hinge axis. `along` points from the hinge to the
        // free edge in the shut pose, `across` to the forward side; the strip covers `near`..`far` along it and
        // `middle` ± `half` across it.
        public struct Leaf
        {
            public Vector3 axis, along, across;
            public float near, far, middle, half, openAngle;
        }

        public static Leaf Measure(Vector3[] corners, Vector3 hinge, Vector3 axis, float openAngle)
        {
            var leaf = new Leaf { axis = axis.normalized, openAngle = openAngle };
            float reach = 0f;
            foreach (var corner in corners) reach = Mathf.Max(reach, Vector3.ProjectOnPlane(corner - hinge, leaf.axis).magnitude);
            // The free edge: the corners far from the hinge. Their middle gives the direction of the leaf.
            var edge = Vector3.zero;
            foreach (var corner in corners)
            {
                var flat = Vector3.ProjectOnPlane(corner - hinge, leaf.axis);
                if (flat.magnitude >= reach * .75f) edge += flat;
            }
            leaf.along = edge.sqrMagnitude > 1e-6f ? edge.normalized : Vector3.ProjectOnPlane(Vector3.forward, leaf.axis).normalized;
            leaf.across = Vector3.Cross(leaf.axis, leaf.along).normalized;
            float low = float.PositiveInfinity, high = float.NegativeInfinity, left = float.PositiveInfinity, right = float.NegativeInfinity;
            foreach (var corner in corners)
            {
                var flat = Vector3.ProjectOnPlane(corner - hinge, leaf.axis);
                float s = Vector3.Dot(flat, leaf.along), w = Vector3.Dot(flat, leaf.across);
                low = Mathf.Min(low, s);
                high = Mathf.Max(high, s);
                left = Mathf.Min(left, w);
                right = Mathf.Max(right, w);
            }
            leaf.near = low;
            leaf.far = high;
            leaf.middle = (left + right) * .5f;
            leaf.half = (right - left) * .5f;
            return leaf;
        }

        // How deep a round body of the given radius standing at `point` sits in the leaf turned to `angle`.
        // Negative when they are apart.
        public static float Depth(in Leaf leaf, Vector3 hinge, Vector3 point, float radius, float angle)
        {
            var flat = Vector3.ProjectOnPlane(point - hinge, leaf.axis);
            var turn = Quaternion.AngleAxis(angle * leaf.openAngle, leaf.axis);
            float s = Vector3.Dot(flat, turn * leaf.along);
            float w = Mathf.Abs(Vector3.Dot(flat, turn * leaf.across) - leaf.middle);
            float outside = Mathf.Max(leaf.near - s, s - leaf.far), apart = w - leaf.half;
            float distance = outside > 0f || apart > 0f
                ? new Vector2(Mathf.Max(0f, outside), Mathf.Max(0f, apart)).magnitude
                : Mathf.Max(outside, apart);
            return radius - distance;
        }

        // A leaf may not turn deeper into a cat or an enemy; it may only leave one it already touches.
        // The middle of the step is checked too, so a fast leaf does not pass through a thin body.
        public static bool Strikes(in Leaf leaf, Vector3 hinge, Vector3 point, float radius, float from, float to)
        {
            float before = Depth(leaf, hinge, point, radius, from) + 5e-4f;
            float middle = Depth(leaf, hinge, point, radius, (from + to) * .5f);
            float after = Depth(leaf, hinge, point, radius, to);
            return after > 0f && after > before || middle > 0f && middle > before;
        }

        // How far the point at `arm` from the hinge moves per unit of angle.
        public static Vector3 Turn(in Leaf leaf, Vector3 arm) =>
            Vector3.Cross(leaf.axis, Vector3.ProjectOnPlane(arm, leaf.axis)) * (leaf.openAngle * Mathf.Deg2Rad);
    }
}
