using UnityEngine;

namespace MeowDeep
{
    // Runs after presentation interpolation, in metres in the rendered world's frame.
    internal sealed class CatGait
    {
        readonly Transform frame, pelvis;
        readonly Leg[] legs;
        // Metres travelled during the planted half of the original FBX cycles at CatScale.
        // Measured from the lead ankle at heel strike to the same ankle at toe-off.
        const float WalkStep = .18f, RunStep = .30f, CrouchStep = .105f;
        readonly int groundMask = Physics.DefaultRaycastLayers & ~LayerMask.GetMask("Crew");
        Vector3 previousPosition;
        Quaternion previousRotation;
        float progress, releasePhase, stillTime, settleTime;
        Vector3 swingDirection;
        int swing;
        bool initialized, stepping, settling, atRest, backward;
        Contact from, destination;

        internal float ClipPhase { get; private set; }
        internal bool Traveling { get; private set; }
        internal Transform SupportFoot => legs[1 - swing].bones.foot;

        struct Contact
        {
            public Vector3 point;
            public Quaternion rotation;
        }

        sealed class Leg
        {
            public readonly ActorRagdollRig.Limbs bones;
            public readonly Vector3 home, kneePole;
            public readonly float sole, upper, lower;
            public readonly Quaternion footRest;
            public Contact contact;

            public Leg(Transform root, ActorRagdollRig.Limbs limb)
            {
                bones = limb;
                Vector3 ankle = root.InverseTransformPoint(limb.foot.position);
                home = ActorTuning.Horizontal(ankle);
                sole = ankle.y;
                footRest = Quaternion.Inverse(root.rotation) * limb.foot.rotation;
                upper = Vector3.Distance(limb.thigh.position, limb.shin.position);
                lower = Vector3.Distance(limb.shin.position, limb.foot.position);
                var axis = limb.foot.position - limb.thigh.position;
                kneePole = root.InverseTransformDirection(Vector3.ProjectOnPlane(limb.shin.position - limb.thigh.position, axis).normalized);
            }

            public Vector3 Ankle => contact.point + contact.rotation * Vector3.up * sole;

            public void Solve(Transform root)
            {
                var thigh = bones.thigh;
                var shin = bones.shin;
                var ankle = bones.foot;
                Vector3 delta = Ankle - thigh.position;
                var axis = delta.normalized;
                float d = Mathf.Clamp(delta.magnitude, Mathf.Abs(upper - lower) + .0001f, upper + lower - .0001f);
                float along = (upper * upper - lower * lower + d * d) / (2 * d);
                float bend = Mathf.Sqrt(Mathf.Max(0, upper * upper - along * along));
                // Retain the bend plane of the evaluated clip. The reference pose is only a pole for a straight leg.
                var animatedAxis = ankle.position - thigh.position;
                var animatedPole = Vector3.ProjectOnPlane(shin.position - thigh.position, animatedAxis);
                var pole = Vector3.ProjectOnPlane(animatedPole.sqrMagnitude > .000001f ?
                    animatedPole.normalized : root.TransformDirection(kneePole), axis).normalized;
                var knee = thigh.position + along * axis + bend * pole;
                thigh.rotation = Quaternion.FromToRotation(shin.position - thigh.position, knee - thigh.position) * thigh.rotation;
                shin.rotation = Quaternion.FromToRotation(ankle.position - shin.position, Ankle - shin.position) * shin.rotation;
                ankle.rotation = contact.rotation * footRest;
            }
        }

        public CatGait(Transform frame, ActorRagdollRig rig)
        {
            this.frame = frame;
            pelvis = rig.hips;
            legs = new[] { new Leg(frame, rig.left), new Leg(frame, rig.right) };
        }

        public void Reset() => initialized = false;

        Contact Ground(Vector3 point, Quaternion heading)
        {
            Vector3 up = Vector3.up;
            if (Physics.Raycast(point + up * .34f, Vector3.down, out var hit, .85f, groundMask, QueryTriggerInteraction.Ignore)
                && hit.normal.y > .5f)
            {
                point = hit.point;
                up = hit.normal;
            }
            return new Contact { point = point, rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(heading * Vector3.forward, up), up) };
        }

        static Vector3 Home(Leg leg, Vector3 position, Quaternion rotation) => position + rotation * leg.home;

        public void Advance(float dt, float crouch, bool sprint)
        {
            var position = frame.position;
            var rotation = frame.rotation;
            if (!initialized || (position - previousPosition).sqrMagnitude > 1f)
            {
                foreach (var leg in legs) leg.contact = Ground(Home(leg, position, rotation), rotation);
                previousPosition = position;
                previousRotation = rotation;
                initialized = true;
                stepping = settling = false;
                atRest = true;
                backward = false;
                ClipPhase = .25f;
                Traveling = false;
                swing = 1;
                progress = stillTime = 0;
                return;
            }

            // A pivot travels around the actor axis even if the centre stands still.
            float distance = 0;
            foreach (var leg in legs)
                distance = Mathf.Max(distance, ActorTuning.Horizontal(Home(leg, position, rotation) -
                    Home(leg, previousPosition, previousRotation)).magnitude);

            Traveling = distance > .00001f;
            if (Traveling)
            {
                stillTime = 0;
                atRest = false;
                Walk(position, rotation, distance, Mathf.Lerp(sprint ? RunStep : WalkStep, CrouchStep, crouch));
            }
            else if (!atRest && (stillTime += dt) > .05f)
                Settle(dt);
            previousPosition = position;
            previousRotation = rotation;
        }

        void Walk(Vector3 position, Quaternion rotation, float distance, float step)
        {
            // A half-cycle is one stride from heel strike to the opposite heel strike.
            // Split at exact contacts even if a frame crosses one or more of them.
            Vector3 travelDirection = ActorTuning.Horizontal(position - previousPosition).normalized;
            float forward = Vector3.Dot(rotation * Vector3.forward, travelDirection);
            bool reverse = forward < -.35f || backward && forward < .35f;
            if (reverse != backward) stepping = false;
            backward = reverse;
            // Read the same keys in reverse on a backstep. Mirroring about midstance keeps the
            // current clip pose continuous when direction changes partway through the stride.
            float cycle = backward ? Mathf.Repeat(.5f - ClipPhase, 1f) : ClipPhase;
            int clipSwing = cycle < .5f ? 1 : 0;
            float phase = Mathf.Repeat(cycle * 2f, 1f);
            float used = 0;
            while (used < distance)
            {
                var leg = legs[clipSwing];
                bool beginning = !stepping || settling || swing != clipSwing;
                if (beginning)
                {
                    swing = clipSwing;
                    from = leg.contact;
                    releasePhase = phase;
                    stepping = true;
                    settling = false;
                }
                float moved = Mathf.Min(distance - used, (1f - phase) * step);
                used += moved;
                phase = Mathf.Min(1f, phase + moved / step);
                progress = Mathf.InverseLerp(releasePhase, 1f, phase);
                var at = Vector3.Lerp(previousPosition, position, used / distance);
                var heading = Quaternion.Slerp(previousRotation, rotation, used / distance);
                var travel = ActorTuning.Horizontal(Home(leg, position, rotation) - Home(leg, previousPosition, previousRotation));
                swingDirection = travel.normalized;
                var aim = Home(leg, at, heading) + travel / distance * ((1f - phase) * step + step * .5f);
                // A restart very near heel strike has only a fraction of the usual swing distance left.
                float remainingSpan = 3f * (1f - releasePhase) * step;
                var offset = Vector3.ClampMagnitude(ActorTuning.Horizontal(aim - from.point), remainingSpan);
                var next = Ground(new Vector3(from.point.x + offset.x, aim.y, from.point.z + offset.z), heading);
                if (beginning) destination = next;
                else
                {
                    destination.point = Vector3.MoveTowards(destination.point, next.point, moved * 3f);
                    destination.rotation = Quaternion.RotateTowards(destination.rotation, next.rotation, moved * 600f);
                }
                Swing(progress, 0);
                if (phase >= .999999f)
                {
                    Land();
                    clipSwing = swing;
                    phase = 0;
                }
            }
            cycle = (clipSwing == 0 ? .5f : 0f) + phase * .5f;
            ClipPhase = backward ? Mathf.Repeat(.5f - cycle, 1f) : cycle;
        }

        void Land()
        {
            swing = 1 - swing;
            progress = 0;
            settling = stepping = false;
        }

        void Settle(float dt)
        {
            // Lower the moving paw while the other keeps its exact contact and the clip holds its phase.
            if (!settling)
            {
                from = legs[swing].contact;
                destination = Ground(frame.TransformPoint(legs[swing].home), frame.rotation);
                settleTime = 0;
                settling = true;
            }
            settleTime = Mathf.Min(1, settleTime + dt / .16f);
            Swing(settleTime, Mathf.Min(.055f, Vector3.Distance(from.point, destination.point) * .28f));
            if (settleTime >= 1)
            {
                atRest = true;
                settling = stepping = false;
            }
        }

        void Swing(float t, float lift)
        {
            float blend = Mathf.SmoothStep(0f, 1f, t);
            var p = Vector3.Lerp(from.point, destination.point, blend);
            float arch = 4f * t * (1f - t);
            p.y += lift * arch * arch;
            // Clear the surface below the swing too, e.g. when the toe crosses a step edge.
            var surface = Ground(new Vector3(p.x, frame.position.y, p.z), frame.rotation);
            p.y = Mathf.Max(p.y, surface.point.y);
            legs[swing].contact = new Contact { point = p, rotation = Quaternion.Slerp(from.rotation, destination.rotation, blend) };
        }

        // Called after Animator has evaluated Walk, Run or CrouchWalk at ClipPhase.
        public void ApplyContacts()
        {
            var leg = legs[swing];
            Quaternion animatedFoot = leg.bones.foot.rotation;
            float swingWeight = 0f;
            if (Traveling && stepping && !settling)
            {
                Vector3 sample = frame.InverseTransformPoint(leg.bones.foot.position);
                var relative = ActorTuning.Horizontal(sample) - leg.home;
                Quaternion heading = swingDirection.sqrMagnitude > .001f ?
                    Quaternion.LookRotation(backward ? -swingDirection : swingDirection) : frame.rotation;
                var authored = frame.TransformPoint(leg.home) + heading * relative;
                // Release the previous contact smoothly at toe-off and meet the new one at heel strike.
                float free = 4f * progress * (1f - progress);
                // The idle paw can start from home near the end of the clip. Fade in only the
                // portion of the authored swing that can still fit before the next contact.
                swingWeight = free * free * Mathf.SmoothStep(0f, 1f, 2f * (1f - releasePhase));
                var point = Vector3.Lerp(leg.contact.point, authored, swingWeight);
                var surface = Ground(new Vector3(point.x, frame.position.y, point.z), frame.rotation);
                point.y = Mathf.Max(surface.point.y, leg.contact.point.y) +
                    Mathf.Max(0f, sample.y - leg.sole) * Mathf.SmoothStep(0, 1, Mathf.Min(free * 3f, 1f));
                leg.contact.point = point;
            }

            // Translate the animated pelvis onto the support surface, lowering it only if the leg cannot reach.
            var support = legs[1 - swing];
            float height = pelvis.position.y + support.contact.point.y - frame.position.y;
            foreach (var limb in legs)
            {
                var hip = limb.bones.thigh.position;
                var ankle = limb.Ankle;
                float length = (limb.upper + limb.lower) * .999f;
                float vertical = Mathf.Sqrt(Mathf.Max(.0001f, length * length - ActorTuning.Horizontal(hip - ankle).sqrMagnitude));
                height = Mathf.Min(height, ankle.y + vertical - (hip.y - pelvis.position.y));
            }
            pelvis.position += Vector3.up * (height - pelvis.position.y);
            foreach (var limb in legs) limb.Solve(frame);
            if (swingWeight > 0)
                leg.bones.foot.rotation = Quaternion.Slerp(leg.bones.foot.rotation, animatedFoot, swingWeight);
        }
    }
}
