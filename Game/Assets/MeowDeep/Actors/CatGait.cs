using UnityEngine;

namespace MeowDeep
{
    // Runs after presentation interpolation, in metres in the rendered world's frame.
    internal sealed class CatGait
    {
        readonly Transform frame, pelvis, tail;
        readonly Leg[] legs;
        // Body travel per footfall. GaitPhase retimes the entire authored clip, including shoulders and tail.
        internal const float WalkStep = .60f, RunStep = .88f, CrouchStep = .40f;
        // Original forward travel of the ankle in each FBX half-cycle at CatScale.
        const float AuthoredWalkStep = .18f, AuthoredRunStep = .30f, AuthoredCrouchStep = .105f;
        const float RunSupport = .63f, LegExtension = .985f;
        float accent, hipHeight, recovery, stanceReach, posture, uprightWalk;
        Vector3 balanceOffset;
        float groundHeight;
        readonly int groundMask = Physics.DefaultRaycastLayers & ~LayerMask.GetMask("Crew");
        Vector3 previousPosition;
        Quaternion previousRotation;
        float stillTime, settleTime;
        bool initialized, settling, atRest, backward;

        internal float ClipPhase { get; private set; }
        internal bool Traveling { get; private set; }
        internal Transform SupportFoot => !legs[0].moving ? legs[0].bones.foot :
            !legs[1].moving ? legs[1].bones.foot : null;

        struct Contact
        {
            public Vector3 point;
            public Quaternion rotation;
        }

        sealed class Leg
        {
            public readonly ActorRagdollRig.Limbs bones;
            public readonly Vector3 home, kneePole;
            public readonly float sole, upper, lower, naturalReach;
            public float reach;
            public readonly Quaternion footRest;
            public Contact contact, from, destination;
            public Vector3 plannedAnchor;
            public float releaseAge, progress;
            public bool moving, landed;
            public Quaternion footRotation, settleRotation;
            Vector3 shinOffset, ankleOffset, extendedShin, extendedAnkle;
            bool extended;

            public Leg(Transform root, ActorRagdollRig.Limbs limb)
            {
                bones = limb;
                Vector3 ankle = root.InverseTransformPoint(limb.foot.position);
                home = ActorTuning.Horizontal(ankle);
                sole = ankle.y;
                footRest = Quaternion.Inverse(root.rotation) * limb.foot.rotation;
                upper = Vector3.Distance(limb.thigh.position, limb.shin.position);
                lower = Vector3.Distance(limb.shin.position, limb.foot.position);
                naturalReach = (upper + lower) * LegExtension;
                var axis = limb.foot.position - limb.thigh.position;
                kneePole = root.InverseTransformDirection(Vector3.ProjectOnPlane(limb.shin.position - limb.thigh.position, axis).normalized);
            }

            public Vector3 Ankle => contact.point + contact.rotation * Vector3.up * sole;

            public void RestoreLengths()
            {
                if (!extended) return;
                // The Animator may already have sampled a new translation on this bone.
                if (bones.shin.localPosition == extendedShin) bones.shin.localPosition = shinOffset;
                if (bones.foot.localPosition == extendedAnkle) bones.foot.localPosition = ankleOffset;
                extended = false;
            }

            public void Solve(Transform root)
            {
                var thigh = bones.thigh;
                var shin = bones.shin;
                var ankle = bones.foot;
                Vector3 delta = Ankle - thigh.position;
                var axis = delta.normalized;
                // Only a long, upright walking step needs extra reach at heel strike and toe-off.
                // Share it between the two segments, leaving the boot and the planted sole rigid.
                float stretch = Mathf.Clamp(delta.magnitude / naturalReach, 1f, reach / naturalReach);
                if (stretch > 1f)
                {
                    shinOffset = shin.localPosition;
                    ankleOffset = ankle.localPosition;
                    shin.localPosition = extendedShin = shinOffset * stretch;
                    ankle.localPosition = extendedAnkle = ankleOffset * stretch;
                    extended = true;
                }
                float thighLength = upper * stretch, shinLength = lower * stretch;
                float d = Mathf.Clamp(delta.magnitude, Mathf.Abs(thighLength - shinLength) + .0001f, thighLength + shinLength - .0001f);
                float along = (thighLength * thighLength - shinLength * shinLength + d * d) / (2 * d);
                float bend = Mathf.Sqrt(Mathf.Max(0, thighLength * thighLength - along * along));
                // Retain the bend plane of the evaluated clip. The reference pose is only a pole for a straight leg.
                var animatedAxis = ankle.position - thigh.position;
                var animatedPole = Vector3.ProjectOnPlane(shin.position - thigh.position, animatedAxis);
                var reference = root.TransformDirection(kneePole);
                // The sampled knee can be nearly straight. Keep its pole on the bind-pose side.
                var pole = Vector3.ProjectOnPlane(reference +
                    .5f * Vector3.ClampMagnitude(animatedPole / (.35f * upper), 1f), axis).normalized;
                var knee = thigh.position + along * axis + bend * pole;
                thigh.rotation = Quaternion.FromToRotation(shin.position - thigh.position, knee - thigh.position) * thigh.rotation;
                shin.rotation = Quaternion.FromToRotation(ankle.position - shin.position, Ankle - shin.position) * shin.rotation;
                ankle.rotation = footRotation;
            }
        }

        public CatGait(Transform frame, ActorRagdollRig rig)
        {
            this.frame = frame;
            pelvis = rig.hips;
            tail = System.Array.Find(pelvis.GetComponentsInChildren<Transform>(), bone => bone.name == "Tail.01");
            legs = new[] { new Leg(frame, rig.left), new Leg(frame, rig.right) };
        }

        public void Reset()
        {
            foreach (var leg in legs) leg.RestoreLengths();
            initialized = false;
        }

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
            foreach (var leg in legs)
            {
                leg.RestoreLengths();
                leg.landed = false;
            }
            var position = frame.position;
            var rotation = frame.rotation;
            if (!initialized || (position - previousPosition).sqrMagnitude > 1f)
            {
                foreach (var leg in legs)
                {
                    leg.contact = Ground(Home(leg, position, rotation), rotation);
                    leg.plannedAnchor = leg.contact.point;
                    leg.footRotation = leg.contact.rotation * leg.footRest;
                    leg.moving = false;
                }
                groundHeight = (legs[0].contact.point.y + legs[1].contact.point.y) * .5f;
                previousPosition = position;
                previousRotation = rotation;
                initialized = true;
                settling = false;
                atRest = true;
                backward = false;
                ClipPhase = .25f;
                Traveling = false;
                accent = stanceReach = posture = uprightWalk = 0f;
                hipHeight = pelvis.position.y - frame.position.y;
                balanceOffset = Vector3.zero;
                recovery = 0;
                stillTime = 0;
                return;
            }

            // A pivot travels around the actor axis even if the centre stands still.
            float distance = 0;
            foreach (var leg in legs)
                distance = Mathf.Max(distance, ActorTuning.Horizontal(Home(leg, position, rotation) -
                    Home(leg, previousPosition, previousRotation)).magnitude);

            Traveling = distance > .00001f;
            recovery = Mathf.Exp(-14f * dt);
            float stretch = 0f, reach = 0f;
            if (Traveling)
            {
                stillTime = 0;
                atRest = false;
                float step = Mathf.Lerp(sprint ? RunStep : WalkStep, CrouchStep, crouch);
                float authoredStep = Mathf.Lerp(sprint ? AuthoredRunStep : AuthoredWalkStep, AuthoredCrouchStep, crouch);
                // A paw turning around the hip travels farther than the body. Keep room for the
                // supporting knee on a pivot or a sideways shuffle; use the long step along the body.
                float alongBody = Mathf.Abs(Vector3.Dot(position - previousPosition, rotation * Vector3.forward));
                step = Mathf.Lerp(authoredStep, step, alongBody / distance);
                // Running has a flight interval. The longer stride comes from distance
                // covered in flight, without forcing a planted leg beyond its reach.
                float duty = sprint ? Mathf.Lerp(RunSupport, 1f, crouch) : 1f;
                stretch = step / authoredStep - 1f;
                reach = .5f * step * duty;
                Walk(position, rotation, distance, step, duty);
            }
            else if (!atRest && (stillTime += dt) > .05f)
                Settle(dt);
            accent = Mathf.Lerp(accent, stretch, 1f - recovery);
            stanceReach = Mathf.Lerp(stanceReach, reach, 1f - (reach > stanceReach ? recovery * recovery : recovery));
            posture = Mathf.Lerp(posture, Traveling ? 1f : 0f, 1f - recovery);
            uprightWalk = Mathf.Lerp(uprightWalk, sprint ? 0f : 1f - crouch, 1f - recovery);
            previousPosition = position;
            previousRotation = rotation;
        }

        void Walk(Vector3 position, Quaternion rotation, float distance, float step, float duty)
        {
            var delta = ActorTuning.Horizontal(position - previousPosition);
            float forward = Vector3.Dot(rotation * Vector3.forward, delta.normalized);
            bool reverse = forward < -.35f || backward && forward < .35f;
            float cycle = reverse ? Mathf.Repeat(.5f - ClipPhase, 1f) : ClipPhase;
            // After a pivot or a late restart the supporting paw may already be
            // behind the hip. Use the available ground distance for this half-step.
            int supporting = cycle < .5f ? 0 : 1;
            var anchor = legs[supporting];
            if (!anchor.moving && reverse == backward && delta.sqrMagnitude > 0f)
            {
                float age = Mathf.Repeat(cycle * 2f, 1f);
                var home = Home(anchor, previousPosition, previousRotation);
                float behind = Vector3.Dot(home - anchor.plannedAnchor, delta.normalized);
                float expected = (age - duty * .5f) * step;
                float excess = Mathf.Max(0f, (behind - expected) / step - .08f);
                step /= 1f + Mathf.Min(1.5f, excess * 4f);
            }
            for (int i = 0; i < legs.Length; i++)
            {
                var leg = legs[i];
                float age = Mathf.Repeat(cycle * 2f + i, 2f);
                // Replan from the actual paw position when resuming or reversing in midair.
                bool replan = leg.moving && (reverse != backward || settling);
                var travel = ActorTuning.Horizontal(Home(leg, position, rotation) -
                    Home(leg, previousPosition, previousRotation)) / distance;
                AdvanceLeg(leg, age, duty, step, distance, travel, position, rotation, replan);
            }
            settling = false;
            backward = reverse;
            cycle += .5f * distance / step;
            ClipPhase = Mathf.Repeat(reverse ? .5f - cycle : cycle, 1f);
        }

        void AdvanceLeg(Leg leg, float age, float duty, float step, float distance,
            Vector3 travel, Vector3 position, Quaternion rotation, bool replan)
        {
            float used = 0f;
            while (used < distance)
            {
                bool flying = leg.moving || age >= duty;
                float end = flying ? 2f : duty;
                float moved = Mathf.Min(distance - used, (end - age) * step);
                used += moved;
                if (flying)
                {
                    bool release = !leg.moving || replan;
                    replan = false;
                    if (release)
                    {
                        leg.from = leg.contact;
                        leg.releaseAge = age;
                        leg.moving = true;
                    }
                    age += moved / step;
                    float fraction = used / distance;
                    var at = Vector3.Lerp(previousPosition, position, fraction);
                    var heading = Quaternion.Slerp(previousRotation, rotation, fraction);
                    var aim = Home(leg, at, heading) + travel * ((2f - age + duty * .5f) * step);
                    // A paw released late on a restart must not jump to a distant landing.
                    var span = Vector3.ClampMagnitude(ActorTuning.Horizontal(aim - leg.from.point),
                        2.5f * (2f - leg.releaseAge) * step);
                    var next = Ground(new Vector3(leg.from.point.x + span.x, aim.y, leg.from.point.z + span.z), heading);
                    if (release) leg.destination = next;
                    else
                    {
                        leg.destination.point = Vector3.MoveTowards(leg.destination.point, next.point, moved * 3f);
                        leg.destination.rotation = Quaternion.RotateTowards(leg.destination.rotation, next.rotation, moved * 600f);
                    }
                    leg.progress = Mathf.InverseLerp(leg.releaseAge, 2f, age);
                    Swing(leg, leg.progress);
                    if (age >= 1.999999f)
                    {
                        leg.moving = false;
                        leg.landed = true;
                        leg.plannedAnchor = leg.contact.point;
                        age = 0f;
                    }
                }
                else
                {
                    age += moved / step;
                    if (age >= duty - .000001f) age = duty;
                }
            }
        }

        void Settle(float dt)
        {
            if (!settling)
            {
                foreach (var leg in legs)
                {
                    if (!leg.moving) continue;
                    leg.from = leg.contact;
                    leg.settleRotation = leg.footRotation;
                    // Lower the airborne foot where it stopped, inside the standing leg's reach.
                    var home = frame.TransformPoint(leg.home);
                    var span = Vector3.ClampMagnitude(ActorTuning.Horizontal(leg.contact.point - home), .18f);
                    leg.destination = Ground(home + span, frame.rotation);
                }
                settleTime = 0f;
                settling = true;
            }
            settleTime = Mathf.Min(1f, settleTime + dt / .18f);
            foreach (var leg in legs)
            {
                if (!leg.moving) continue;
                Swing(leg, settleTime);
                leg.footRotation = Quaternion.Slerp(leg.settleRotation, leg.destination.rotation * leg.footRest,
                    Mathf.SmoothStep(0f, 1f, settleTime));
                if (settleTime >= 1f)
                {
                    leg.moving = false;
                    leg.landed = true;
                    leg.plannedAnchor = leg.contact.point;
                }
            }
            atRest = settleTime >= 1f;
        }

        void Swing(Leg leg, float t)
        {
            // A single world-space path has zero horizontal velocity at both contacts.
            float blend = Mathf.SmoothStep(0f, 1f, t);
            var p = Vector3.Lerp(leg.from.point, leg.destination.point, blend);
            var floor = Ground(new Vector3(p.x, frame.position.y, p.z), frame.rotation);
            p.y = Mathf.Max(p.y, floor.point.y);
            leg.contact = new Contact { point = p, rotation = Quaternion.Slerp(leg.from.rotation, leg.destination.rotation, blend) };
        }

        // Start with the shoulder swing sampled from the FBX. Its signed reach also gives the
        // tail a small counterbalance, with the same timing on a forward or backward step.
        public void WidenSwing(bool freeArms)
        {
            var left = legs[0].bones;
            var right = legs[1].bones;
            if (accent < .001f || !left.upperArm || !left.hand || !right.upperArm || !right.hand) return;
            var reach = (left.hand.position - left.upperArm.position) - (right.hand.position - right.upperArm.position);
            float sweep = 13f * (float)System.Math.Tanh(Vector3.Dot(reach, frame.forward) * accent * 1.65f);
            if (freeArms)
            {
                left.upperArm.rotation = Quaternion.AngleAxis(-sweep, frame.right) * left.upperArm.rotation;
                right.upperArm.rotation = Quaternion.AngleAxis(sweep, frame.right) * right.upperArm.rotation;
            }
            if (tail) tail.rotation = Quaternion.AngleAxis(sweep * .55f, frame.up) * tail.rotation;
        }

        static Vector3 Balance(Vector3 left, Vector3 right, float radius)
        {
            Vector3 far = left.sqrMagnitude > right.sqrMagnitude ? left : right;
            if (far.sqrMagnitude <= radius * radius) return Vector3.zero;
            var closest = far - far.normalized * radius;
            var other = left + right - far;
            if ((closest - other).sqrMagnitude <= radius * radius) return closest;

            // Both reach disks constrain the hip. Use their nearest intersection,
            // or their midpoint when the stance requires a lower pelvis.
            var centre = (left + right) * .5f;
            var half = (left - right) * .5f;
            float side = Mathf.Sqrt(Mathf.Max(0f, radius * radius - half.sqrMagnitude));
            return centre - Vector3.ClampMagnitude(Vector3.ProjectOnPlane(centre, half), side);
        }

        // Called after Animator has evaluated Walk, Run or CrouchWalk at ClipPhase.
        public void ApplyContacts()
        {
            float groundSum = 0f;
            int contacts = 0;
            foreach (var leg in legs)
            {
                if (!leg.moving)
                {
                    groundSum += leg.contact.point.y;
                    leg.footRotation = leg.contact.rotation * leg.footRest;
                    contacts++;
                }
                else if (Traveling && !settling)
                {
                    float sample = frame.InverseTransformPoint(leg.bones.foot.position).y - leg.sole;
                    float arc = Mathf.Sin(Mathf.PI * leg.progress);
                    float weight = Mathf.SmoothStep(0f, 1f, arc * 2f);
                    // Retain the authored mid-swing clearance. The arc also lifts the
                    // trailing paw during the running clip's short flight interval.
                    float flightLift = .025f * Mathf.Clamp01((1f - leg.releaseAge) / (1f - RunSupport));
                    float lift = Mathf.Max(0f, Mathf.Max(sample * weight, flightLift * arc * arc));
                    float clearance = lift * Mathf.SmoothStep(0f, 1f, 2f * (2f - leg.releaseAge));
                    leg.contact.point.y += clearance;
                    float tilt = arc * arc * Mathf.SmoothStep(0f, 1f, clearance / .06f);
                    leg.footRotation = Quaternion.Slerp(leg.contact.rotation * leg.footRest, leg.bones.foot.rotation, tilt);
                }
            }
            if (contacts > 0) groundHeight = groundSum / contacts;

            float span = Mathf.Min(legs[0].naturalReach * .94f, stanceReach + .035f * posture);
            float walkSpan = span * uprightWalk;
            foreach (var leg in legs)
                leg.reach = Mathf.Sqrt(leg.naturalReach * leg.naturalReach + walkSpan * walkSpan);
            BalancePelvis(span);
            foreach (var leg in legs)
            {
                if (leg.moving || leg.landed) LimitSwingReach(leg);
                leg.Solve(frame);
            }
        }

        void BalancePelvis(float span)
        {
            // Centre the hips over the ankle track. Anticipate the full stance span so
            // a nearly straight knee does not pull the entire body down at each touchdown.
            var offset = Vector3.zero;
            foreach (var limb in legs)
                offset += ActorTuning.Horizontal(frame.TransformPoint(limb.home) - limb.bones.thigh.position);
            pelvis.position += offset * (.5f * posture);
            // Follow the support plane with a little knee flexion in reserve at full stride.
            // Filtering the height relative to that plane also softens entering/leaving crouch.
            var lead = legs[0];
            float length = lead.reach;
            float target = Mathf.Min(pelvis.position.y - frame.position.y,
                lead.sole + Mathf.Sqrt(length * length - span * span) - (lead.bones.thigh.position.y - pelvis.position.y));
            hipHeight = Mathf.Lerp(hipHeight, target, 1f - (target > hipHeight ? Mathf.Sqrt(recovery) : recovery));
            pelvis.position += Vector3.up * (hipHeight + groundHeight - pelvis.position.y);

            // An established support is fixed. Project the hips into its reach; while
            // both paws are airborne the torso follows through on the same trajectory.
            // A reaching swing paw must never pull the whole torso toward its target.
            balanceOffset *= Mathf.Sqrt(recovery);
            pelvis.position += balanceOffset;
            var left = legs[0];
            var right = legs[1];
            bool fixedLeft = !left.moving && !left.landed, fixedRight = !right.moving && !right.landed;
            Vector3 shift = Vector3.zero;
            if (fixedLeft && fixedRight)
            {
                var l = ActorTuning.Horizontal(left.Ankle - left.bones.thigh.position);
                var r = ActorTuning.Horizontal(right.Ankle - right.bones.thigh.position);
                float halfSpan = (l - r).magnitude * .5f;
                float ceiling = Mathf.Sqrt(Mathf.Max(.0001f, length * length - halfSpan * halfSpan));
                float drop = Mathf.Max(0f, left.bones.thigh.position.y - left.Ankle.y - ceiling,
                    right.bones.thigh.position.y - right.Ankle.y - ceiling);
                pelvis.position -= Vector3.up * drop;
                shift = Balance(l, r, Mathf.Min(ReachRadius(left), ReachRadius(right)));
            }
            else if (fixedLeft || fixedRight)
            {
                var support = fixedLeft ? left : right;
                var delta = ActorTuning.Horizontal(support.Ankle - support.bones.thigh.position);
                shift = delta - Vector3.ClampMagnitude(delta, ReachRadius(support));
            }
            balanceOffset += shift;
            pelvis.position += shift;
        }

        void LimitSwingReach(Leg leg)
        {
            var reach = ActorTuning.Horizontal(leg.Ankle - leg.bones.thigh.position);
            var correction = Vector3.ClampMagnitude(reach, ReachRadius(leg)) - reach;
            if (correction.sqrMagnitude <= .00000001f) return;
            leg.contact.point += correction;
            var probe = new Vector3(leg.contact.point.x, frame.position.y, leg.contact.point.z);
            var surface = Ground(probe, leg.contact.rotation);
            if (leg.landed && !leg.moving)
            {
                leg.contact = surface;
                leg.footRotation = surface.rotation * leg.footRest;
            }
            else leg.contact.point.y = Mathf.Max(leg.contact.point.y, surface.point.y);
        }

        static float ReachRadius(Leg leg)
        {
            float length = leg.reach;
            float height = leg.bones.thigh.position.y - leg.Ankle.y;
            return Mathf.Sqrt(Mathf.Max(.0001f, length * length - height * height));
        }
    }
}
