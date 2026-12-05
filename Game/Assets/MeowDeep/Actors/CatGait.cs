using UnityEngine;

namespace MeowDeep
{
    // Runs after presentation interpolation, in metres in the rendered world's frame.
    internal sealed class CatGait
    {
        readonly Transform frame, pelvis;
        readonly Leg[] legs;
        readonly float reach, standingHeight;
        readonly int groundMask = Physics.DefaultRaycastLayers & ~LayerMask.GetMask("Crew");
        Vector3 previousPosition;
        Quaternion previousRotation;
        float progress, span, stillTime, settleTime, runBlend, hipHeight, smoothing;
        int swing;
        bool initialized, stepping, settling, atRest;
        Contact from, destination;

        internal float ClipPhase => Mathf.Repeat((swing == 0 ? .5f : 0f) + progress * .5f, 1f);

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
            public readonly Quaternion footRest, armRest;
            public Contact contact;

            public Leg(Transform root, ActorRagdollRig.Limbs limb)
            {
                bones = limb;
                Vector3 ankle = root.InverseTransformPoint(limb.foot.position);
                home = ActorTuning.Horizontal(ankle);
                sole = ankle.y;
                footRest = Quaternion.Inverse(root.rotation) * limb.foot.rotation;
                armRest = limb.upperArm.localRotation;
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
                var pole = Vector3.ProjectOnPlane(root.TransformDirection(kneePole), axis).normalized;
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
            reach = legs[0].upper + legs[0].lower;
            standingHeight = pelvis.position.y - frame.position.y;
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
                runBlend = 0;
                hipHeight = position.y + standingHeight;
                smoothing = 1;
                swing = 0;
                progress = stillTime = 0;
                return;
            }

            // A pivot travels around the actor axis even if the centre stands still.
            float distance = 0;
            foreach (var leg in legs)
                distance = Mathf.Max(distance, ActorTuning.Horizontal(Home(leg, position, rotation) -
                    Home(leg, previousPosition, previousRotation)).magnitude);

            smoothing = 1f - Mathf.Exp(-14f * dt);
            runBlend = Mathf.Lerp(runBlend, sprint ? 1f : 0f, smoothing);
            if (distance > .00001f)
            {
                stillTime = 0;
                atRest = false;
                Walk(position, rotation, distance, crouch);
            }
            else if (!atRest && (stillTime += dt) > .05f)
                Settle(dt);
            previousPosition = position;
            previousRotation = rotation;
        }

        void Walk(Vector3 position, Quaternion rotation, float distance, float crouch)
        {
            float step = reach * Mathf.Lerp(1.04f + .24f * runBlend, .75f, crouch);
            float used = 0;
            while (used < distance)
            {
                var start = Vector3.Lerp(previousPosition, position, used / distance);
                var heading = Quaternion.Slerp(previousRotation, rotation, used / distance);
                var support = legs[1 - swing];
                Vector3 supportTravel = Home(support, position, rotation) - Home(support, previousPosition, previousRotation);
                float lead = Vector3.Dot(support.contact.point - Home(support, start, heading),
                    ActorTuning.Horizontal(supportTravel).normalized);
                float available = Mathf.Max(step * .15f, step * .5f + lead);
                bool beginning = !stepping || settling;
                if (beginning)
                {
                    span = Mathf.Min(step, available);
                    from = legs[swing].contact;
                    progress = 0;
                    stepping = true;
                    settling = false;
                }
                // A reversal can put the supporting foot behind the hip much earlier than first predicted.
                span = Mathf.Min(span, available / (1f - progress));
                float moved = Mathf.Min(distance - used, (1f - progress) * span);
                used += moved;
                progress = Mathf.Min(1f, progress + moved / span);
                var at = Vector3.Lerp(previousPosition, position, used / distance);
                heading = Quaternion.Slerp(previousRotation, rotation, used / distance);
                var leg = legs[swing];
                var travel = ActorTuning.Horizontal(Home(leg, position, rotation) - Home(leg, previousPosition, previousRotation));
                var aim = Home(leg, at, heading) + travel / distance * ((1f - progress) * span + step * .5f);
                var next = Ground(aim, heading);
                if (beginning) destination = next;
                else
                {
                    destination.point = Vector3.MoveTowards(destination.point, next.point, moved * 3f);
                    destination.rotation = Quaternion.RotateTowards(destination.rotation, next.rotation, moved * 600f);
                }
                Swing(progress, reach * Mathf.Lerp(.23f + .12f * runBlend, .14f, crouch));
                if (progress >= .99999f) Land();
            }
        }

        void Land()
        {
            swing = 1 - swing;
            progress = 0;
            settling = stepping = false;
        }

        void Settle(float dt)
        {
            // Finish an interrupted transfer, then gather the trailing paw. Walking phase never free-runs at rest.
            if (!settling)
            {
                if (!stepping && AtHome(legs[swing]))
                {
                    if (AtHome(legs[1 - swing])) { atRest = true; return; }
                    swing = 1 - swing;
                }
                from = legs[swing].contact;
                destination = Ground(frame.TransformPoint(legs[swing].home), frame.rotation);
                settleTime = 0;
                settling = true;
            }
            settleTime = Mathf.Min(1, settleTime + dt / .16f);
            Swing(settleTime, Mathf.Min(.055f, Vector3.Distance(from.point, destination.point) * .28f));
            if (settleTime >= 1) Land();
        }

        bool AtHome(Leg leg) => ActorTuning.Horizontal(leg.contact.point - frame.TransformPoint(leg.home)).sqrMagnitude < .000016f
            && Quaternion.Angle(leg.contact.rotation, Ground(frame.TransformPoint(leg.home), frame.rotation).rotation) < 1f;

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

        public void Pose(float crouch, bool swingArms)
        {
            var support = legs[1 - swing];
            // Keep the standing silhouette at midstance and lower the hips as the support leg extends sideways.
            float extension = ActorTuning.Horizontal(support.Ankle - support.bones.thigh.position).magnitude;
            float compression = atRest ? 0f : reach * (.13f + .15f * runBlend) + .065f * extension;
            float height = support.contact.point.y + standingHeight - Mathf.Lerp(compression, .20f, crouch);
            // Anticipate extension at speed and filter the rise after toe-off. Both legs still impose a hard reach limit.
            height = Mathf.Lerp(hipHeight, height, smoothing);
            foreach (var leg in legs)
            {
                Vector3 hip = leg.bones.thigh.position;
                Vector3 ankle = leg.Ankle;
                float length = (leg.upper + leg.lower) * .99f;
                float vertical = Mathf.Sqrt(Mathf.Max(.001f, length * length - ActorTuning.Horizontal(hip - ankle).sqrMagnitude));
                height = Mathf.Min(height, ankle.y + vertical - (hip.y - pelvis.position.y));
            }
            hipHeight = height;
            pelvis.position += Vector3.up * (height - pelvis.position.y);
            foreach (var leg in legs) leg.Solve(frame);
            if (swingArms && !atRest)
            {
                var spread = ActorTuning.Horizontal(legs[0].contact.point - legs[1].contact.point -
                    frame.TransformVector(legs[0].home - legs[1].home));
                var axis = Vector3.Cross(Vector3.up, spread);
                float angle = Mathf.Min(38f, spread.magnitude / reach * 34f);
                for (int i = 0; i < legs.Length; i++)
                {
                    var arm = legs[i].bones.upperArm;
                    arm.localRotation = legs[i].armRest;
                    arm.rotation = Quaternion.AngleAxis(i == 0 ? angle : -angle, axis) * arm.rotation;
                }
            }
        }
    }
}
