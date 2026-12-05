using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace MeowDeep
{
    // Physics runs on flat, unit-scale bodies. The visual hierarchy is driven in bone order.
    internal sealed class ActorRagdoll
    {
        sealed class Part
        {
            public Transform bone;
            public Rigidbody body;
            public CapsuleCollider shape;
            public Quaternion basis;
            public Vector3 restPosition;
            public Quaternion restRotation;
            public RagdollJointPose blendFrom, animationTarget;
            public Vector3 pausedVelocity, pausedSpin;
            public CollisionDetectionMode pausedCollision;
            public bool heldByCut;
        }

        static readonly Vector2[] standOffsets =
        {
            Vector2.right, Vector2.left, Vector2.up, Vector2.down,
            new Vector2(.7071f, .7071f), new Vector2(-.7071f, .7071f),
            new Vector2(.7071f, -.7071f), new Vector2(-.7071f, -.7071f)
        };

        readonly List<Part> parts = new List<Part>();
        readonly Part hips, chest;
        readonly Vector3 chestForward, chestUp;
        readonly RaycastHit[] groundHits = new RaycastHit[24];
        readonly RagdollJointPose[] snapshot;
        readonly GameObject physics;
        bool receivedPose, tracked;
        RagdollJointPose[] lastPose;
        Vector3 lastHips, lastChest;
        float poseArrived;

        public bool Active { get; private set; }
        public Transform Head { get; }
        public Transform LeftArm { get; }
        public Transform RightArm { get; }
        public Vector3 FeetEstimate
        {
            get
            {
                var bounds = hips.shape.bounds;
                return new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            }
        }
        public Vector3 Center => Active ? chest.body.worldCenterOfMass : chest.bone.position;

        public ActorRagdoll(Transform frame, Transform visual, Animator animator)
        {
            var rig = visual.GetComponentInChildren<ActorRagdollRig>(true);
            var bones = visual.GetComponentsInChildren<Transform>(true);
            var pelvis = Bone(HumanBodyBones.Hips, rig ? rig.hips : null, "hips");
            var torso = Bone(HumanBodyBones.Chest, rig ? rig.chest : null, "chest");
            if (!torso) torso = Bone(HumanBodyBones.Spine, null, "spine");
            Head = Bone(HumanBodyBones.Head, rig ? rig.head : null, "head");
            LeftArm = Bone(HumanBodyBones.LeftUpperArm, rig ? rig.left.upperArm : null, "arm.L");
            RightArm = Bone(HumanBodyBones.RightUpperArm, rig ? rig.right.upperArm : null, "arm.R");

            physics = new GameObject("Ragdoll");
            physics.transform.SetParent(frame, false);
            physics.SetActive(false);
            if (!pelvis || !torso || torso == pelvis || !torso.IsChildOf(pelvis))
            {
                // A mesh-only prefab can still fall and recover as one body.
                hips = chest = Add(visual, null, frame.position + frame.up * .31f,
                    frame.position + frame.up * .92f, .26f, 10f, 0f);
                chestForward = Quaternion.Inverse(chest.body.rotation) * frame.forward;
                chestUp = Quaternion.Inverse(chest.body.rotation) * frame.up;
                snapshot = new RagdollJointPose[1];
                return;
            }

            Vector3 spine = torso.position - pelvis.position;
            float unit = Mathf.Clamp(Vector3.Distance(pelvis.position, Head ? Head.position : torso.position + spine), .15f, 1.5f);
            hips = Add(pelvis, null, pelvis.position - .15f * spine, pelvis.position + .50f * spine, unit * .33f, 5f, 0f);
            chest = Add(torso, hips, pelvis.position + .8f * spine,
                Head ? Vector3.Lerp(torso.position, Head.position, .72f) : torso.position + .75f * spine,
                unit * .35f, 5f, 25f);
            var forward = rig && rig.chestForward.sqrMagnitude > .01f
                ? torso.TransformDirection(rig.chestForward.normalized) : frame.forward;
            chestForward = Quaternion.Inverse(chest.body.rotation) * forward;
            chestUp = Quaternion.Inverse(chest.body.rotation) * frame.up;

            if (Head && Head != torso && Head.IsChildOf(torso))
                Add(Head, chest, Head.position + frame.up * (unit * .20f), Head.position + frame.up * (unit * .60f),
                    unit * .48f, 2.5f, 30f);
            AddLimbs(true, rig ? rig.left : default, LeftArm);
            AddLimbs(false, rig ? rig.right : default, RightArm);
            snapshot = new RagdollJointPose[parts.Count];

            Transform Bone(HumanBodyBones human, Transform assigned, string legacy)
            {
                if (assigned && assigned.IsChildOf(visual)) return assigned;
                if (animator && animator.avatar && animator.avatar.isValid && animator.isHuman)
                {
                    var mapped = animator.GetBoneTransform(human);
                    if (mapped) return mapped;
                }
                return System.Array.Find(bones, bone => string.Equals(bone.name, legacy, System.StringComparison.OrdinalIgnoreCase));
            }

            void AddLimbs(bool left, ActorRagdollRig.Limbs limb, Transform arm)
            {
                var suffix = left ? ".L" : ".R";
                var elbow = Bone(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm, limb.forearm, "forearm" + suffix);
                var hand = Bone(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand, limb.hand, "hand" + suffix);
                var thigh = Bone(left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg, limb.thigh, "leg" + suffix);
                var shin = Bone(left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg, limb.shin, "shin" + suffix);
                var foot = Bone(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot, limb.foot, "foot" + suffix);
                AddChain(chest, arm, elbow, hand, frame.up * (-unit * .57f), unit * .17f, 1f, 58f);
                AddChain(hips, thigh, shin, foot, frame.up * (-unit * .78f), unit * .19f, 2f, 44f);
            }
        }

        void AddChain(Part parent, Transform upper, Transform lower, Transform end, Vector3 fallback,
            float radius, float mass, float swing)
        {
            if (!upper || upper == parent.bone || !upper.IsChildOf(parent.bone)) return;
            bool segmented = lower && lower != upper && lower.IsChildOf(upper);
            Vector3 tip = segmented ? lower.position : upper.position + fallback;
            var first = Add(upper, parent, Vector3.Lerp(upper.position, tip, .12f),
                Vector3.Lerp(upper.position, tip, .88f), radius, mass, swing);
            if (!segmented) return;
            Vector3 distal = end && end != lower && end.IsChildOf(lower) ? end.position : lower.position + (tip - upper.position);
            Add(lower, first, Vector3.Lerp(lower.position, distal, .12f),
                Vector3.Lerp(lower.position, distal, .92f), radius * .8f, mass * .7f, 55f);
        }

        Part Add(Transform bone, Part parent, Vector3 start, Vector3 end, float radius, float mass, float swing)
        {
            var node = new GameObject(bone.name);
            node.layer = LayerMask.NameToLayer("Ignore Raycast");
            node.transform.SetParent(physics.transform, false);
            Vector3 axis = end - start;
            var rotation = axis.sqrMagnitude > .00001f ? Quaternion.FromToRotation(Vector3.up, axis.normalized) : Quaternion.identity;
            node.transform.SetPositionAndRotation(bone.position, rotation);
            var shape = node.AddComponent<CapsuleCollider>();
            shape.center = node.transform.InverseTransformPoint((start + end) * .5f);
            shape.radius = radius;
            shape.height = Mathf.Max(shape.radius * 2f, axis.magnitude + shape.radius);
            // Raycasts and living players can pass through bodies. Walls and floors support them.
            shape.excludeLayers = Physics.IgnoreRaycastLayer | LayerMask.GetMask("Crew");
            shape.layerOverridePriority = 1;

            var body = node.AddComponent<Rigidbody>();
            body.mass = mass;
            body.angularDamping = 1.6f;
            body.maxAngularVelocity = 9f;
            body.maxDepenetrationVelocity = 2f;
            body.solverIterations = 12;
            body.solverVelocityIterations = 4;
            body.isKinematic = true;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            if (parent != null)
            {
                var joint = node.AddComponent<CharacterJoint>();
                joint.connectedBody = parent.body;
                joint.autoConfigureConnectedAnchor = false;
                joint.connectedAnchor = parent.body.transform.InverseTransformPoint(bone.position);
                joint.axis = Vector3.up;
                joint.swingAxis = Vector3.right;
                joint.lowTwistLimit = new SoftJointLimit { limit = -swing * .6f };
                joint.highTwistLimit = new SoftJointLimit { limit = swing * .6f };
                joint.swing1Limit = new SoftJointLimit { limit = swing };
                joint.swing2Limit = new SoftJointLimit { limit = swing };
                joint.enableProjection = true;
                joint.projectionDistance = .045f;
                joint.projectionAngle = 18f;
                joint.enablePreprocessing = false;
            }
            var part = new Part { bone = bone, body = body, shape = shape,
                basis = Quaternion.Inverse(bone.rotation) * rotation,
                restPosition = bone.localPosition, restRotation = bone.localRotation };
            parts.Add(part);
            return part;
        }

        public void Begin(Vector3 velocity, Vector3 direction, float pitchSpeed, RagdollJointPose[] pose = null)
        {
            if (Active) return;
            Active = true;
            tracked = false;
            bool resume = pose != null && pose.Length == parts.Count;
            physics.SetActive(true);
            for (int i = 0; i < parts.Count; i++)
            {
                var part = parts[i];
                part.body.position = resume ? pose[i].position : part.bone.position;
                part.body.rotation = (resume ? pose[i].rotation : part.bone.rotation) * part.basis;
            }
            Physics.SyncTransforms();
            for (int i = 0; i < parts.Count; i++)
            {
                var part = parts[i];
                part.body.isKinematic = false;
                part.body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                part.body.linearVelocity = resume ? pose[i].linearVelocity : velocity;
                part.body.angularVelocity = resume ? pose[i].angularVelocity : Vector3.zero;
            }
            if (!resume) chest.body.angularVelocity = Spin(direction, pitchSpeed);
        }

        // A blow lands on the chest: the whole body takes the arc, the chest a little faster, and the
        // body tips over in the direction of travel so that the head leads and the paws trail behind.
        public void Launch(Vector3 velocity, float spin)
        {
            if (!Active) return;
            velocity = Vector3.ClampMagnitude(velocity, ActorTuning.MaxRagdollSpeed);
            foreach (var part in parts)
            {
                var speed = part == chest ? velocity * ActorTuning.LaunchChestBoost : part == hips ? velocity : velocity * .94f;
                part.body.linearVelocity = Vector3.ClampMagnitude(speed, ActorTuning.MaxRagdollSpeed);
            }
            chest.body.angularVelocity = Spin(velocity, spin);
            hips.body.angularVelocity = Spin(velocity, spin * .7f);
        }

        // Adds a velocity change to a body that is already limp, for example a second blow or a death.
        public void Kick(Vector3 change, float spin)
        {
            if (!Active) return;
            foreach (var part in parts)
            {
                var gain = part == chest ? change * ActorTuning.LaunchChestBoost : change;
                part.body.linearVelocity = Vector3.ClampMagnitude(part.body.linearVelocity + gain, ActorTuning.MaxRagdollSpeed);
            }
            if (spin > 0) chest.body.angularVelocity += Spin(change, spin);
        }

        static Vector3 Spin(Vector3 direction, float speed)
        {
            var horizontal = ActorTuning.Horizontal(direction);
            return horizontal.sqrMagnitude < .0001f ? Vector3.zero : Vector3.Cross(Vector3.up, horizontal.normalized) * speed;
        }

        public RagdollJointPose[] Capture()
        {
            for (int i = 0; i < parts.Count; i++)
            {
                snapshot[i].position = parts[i].body.position;
                snapshot[i].rotation = parts[i].body.rotation * Quaternion.Inverse(parts[i].basis);
                snapshot[i].linearVelocity = parts[i].body.linearVelocity;
                snapshot[i].angularVelocity = parts[i].body.angularVelocity;
            }
            return snapshot;
        }

        public void Present(RagdollJointPose[] pose, bool simulated)
        {
            if (simulated)
            {
                foreach (var part in parts)
                    part.bone.SetPositionAndRotation(part.body.transform.position,
                        part.body.transform.rotation * Quaternion.Inverse(part.basis));
                return;
            }
            if (pose == null || pose.Length != parts.Count) return;
            if (!ReferenceEquals(pose, lastPose))
            {
                lastPose = pose;
                poseArrived = Time.time;
            }
            // Snapshots arrive at 15 Hz. A thrown body moves several metres per second, so the guest
            // continues each joint along its last velocity until the next snapshot replaces it.
            float ahead = receivedPose ? Mathf.Min(Time.time - poseArrived, .1f) : 0f;
            float blend = receivedPose ? 1f - Mathf.Exp(-22f * Time.deltaTime) : 1f;
            // Read every previous world pose before writing an ancestor.
            foreach (var part in parts)
                part.blendFrom = new RagdollJointPose { position = part.bone.position, rotation = part.bone.rotation };
            for (int i = 0; i < parts.Count; i++)
            {
                var part = parts[i];
                var target = pose[i].position + pose[i].linearVelocity * ahead;
                part.bone.SetPositionAndRotation(Vector3.Lerp(part.blendFrom.position, target, blend),
                    Quaternion.Slerp(part.blendFrom.rotation, pose[i].rotation, blend));
            }
            receivedPose = true;
        }

        public void SetPaused(bool pause)
        {
            foreach (var part in parts)
            {
                var body = part.body;
                if (pause && Active && !body.isKinematic)
                {
                    part.pausedVelocity = body.linearVelocity;
                    part.pausedSpin = body.angularVelocity;
                    part.pausedCollision = body.collisionDetectionMode;
                    part.heldByCut = true;
                    body.collisionDetectionMode = CollisionDetectionMode.Discrete;
                    body.isKinematic = true;
                }
                else if (!pause && part.heldByCut)
                {
                    part.heldByCut = false;
                    body.isKinematic = false;
                    body.collisionDetectionMode = part.pausedCollision;
                    body.linearVelocity = part.pausedVelocity;
                    body.angularVelocity = part.pausedSpin;
                }
            }
        }

        public void End()
        {
            SetPaused(false);
            Active = false;
            receivedPose = false;
            tracked = false;
            lastPose = null;
            foreach (var part in parts)
            {
                if (part.body.isKinematic) continue;
                part.body.collisionDetectionMode = CollisionDetectionMode.Discrete;
                part.body.isKinematic = true;
            }
            physics.SetActive(false);
        }

        public void SaveBlendPose()
        {
            foreach (var part in parts)
                part.blendFrom = new RagdollJointPose { position = part.bone.position, rotation = part.bone.rotation };
            RestoreReferencePose();
        }

        public void RestoreReferencePose()
        {
            foreach (var part in parts)
                part.bone.SetLocalPositionAndRotation(part.restPosition, part.restRotation);
        }

        public void BlendToAnimation(float weight)
        {
            // Read the entire animation pose before overriding any parent transforms.
            foreach (var part in parts)
                part.animationTarget = new RagdollJointPose { position = part.bone.position, rotation = part.bone.rotation };
            foreach (var part in parts)
                part.bone.SetPositionAndRotation(Vector3.Lerp(part.blendFrom.position, part.animationTarget.position, weight),
                    Quaternion.Slerp(part.blendFrom.rotation, part.animationTarget.rotation, weight));
        }

        public bool TryStand(CharacterController controller, float yaw, float dt, ref float stillTime, out Vector3 feet, out float heading,
            out RagdollBodyPose pose)
        {
            feet = default;
            heading = yaw;
            pose = default;
            bool stable = IsStill(hips.body) && IsStill(chest.body);
            bool supported = GroundBelow(hips.shape, .13f, controller.slopeLimit, out _) ||
                GroundBelow(chest.shape, .13f, controller.slopeLimit, out _);
            stillTime = stable && supported ? stillTime + dt : 0;
            if (stillTime < ActorTuning.RagdollStabilityTime ||
                !GroundBelow(hips.shape, .40f, controller.slopeLimit, out var floor)) return false;

            // Under a table or wedged behind furniture the cat crawls out to the nearest free spot.
            if (!FindStandingRoom(controller, floor, out feet) && !FindRoom(controller, floor.point, out feet)) return false;
            Orient(yaw, floor.normal, out heading, out pose);
            return true;
        }

        // The last resort when the body never settles or finds no room by itself: it stands up anyway, in the
        // nearest free spot, at the last safe footing, or where it lies, and the controller pushes itself free.
        public void ForceStand(CharacterController controller, float yaw, Vector3? safe, out Vector3 feet, out float heading,
            out RagdollBodyPose pose)
        {
            bool grounded = GroundBelow(hips.shape, .6f, controller.slopeLimit, out var floor);
            var near = grounded ? floor.point : hips.body.position;
            if (!FindRoom(controller, near, out feet))
                feet = safe is { } footing && HasStandingRoom(controller, footing) ? footing
                    : grounded ? StandOn(controller, floor) : near;
            Orient(yaw, grounded ? floor.normal : Vector3.up, out heading, out pose);
        }

        void Orient(float yaw, Vector3 normal, out float heading, out RagdollBodyPose pose)
        {
            heading = yaw;
            float orientation = Vector3.Dot(chest.body.rotation * chestForward, normal);
            var forward = ActorTuning.Horizontal(chest.body.rotation * chestUp);
            bool side = Mathf.Abs(orientation) <= ActorTuning.RagdollOrientationThreshold;
            bool faceUp = side ? Vector3.Dot(forward, Quaternion.Euler(0, yaw, 0) * Vector3.forward) < 0 : orientation > 0;
            pose = side ? (faceUp ? RagdollBodyPose.SideUp : RagdollBodyPose.SideDown)
                : (faceUp ? RagdollBodyPose.FaceUp : RagdollBodyPose.FaceDown);
            if (faceUp) forward = -forward;
            if (forward.sqrMagnitude > .025f) heading = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
        }

        static int World => Physics.DefaultRaycastLayers & ~LayerMask.GetMask("Crew");

        // A spot where an upright cat fits: first on the same floor around the body, without passing through
        // walls, closely spaced near the body and wider apart beyond a large table; then along the navigation mesh.
        public static bool FindRoom(CharacterController controller, Vector3 near, out Vector3 feet)
        {
            int world = World;
            float minimumNormal = Mathf.Cos(controller.slopeLimit * Mathf.Deg2Rad);
            var reach = near + Vector3.up * .3f;
            int ring = 0;
            for (float distance = 0f; distance <= ActorTuning.StandSearchRadius; ring++,
                distance += distance < ActorTuning.StandSearchNear ? ActorTuning.StandSearchStep : ActorTuning.StandSearchFarStep)
            {
                int steps = ring == 0 ? 1 : 12;
                for (int i = 0; i < steps; i++)
                {
                    float angle = (i + ring * .5f) * Mathf.PI * 2f / steps;
                    var origin = reach + new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * distance;
                    if (ring > 0 && Physics.Linecast(reach, origin, world, QueryTriggerInteraction.Ignore)) continue;
                    if (!Physics.Raycast(origin, Vector3.down, out var floor, .9f, world, QueryTriggerInteraction.Ignore) ||
                        floor.normal.y < minimumNormal) continue;
                    var candidate = StandOn(controller, floor);
                    if (!HasStandingRoom(controller, candidate)) continue;
                    feet = candidate;
                    return true;
                }
            }
            if (NavMesh.SamplePosition(near, out var start, 2.5f, NavMesh.AllAreas))
            {
                var from = start.position;
                foreach (float distance in navRings)
                for (int i = 0; i < 12; i++)
                {
                    if (distance == 0f && i > 0) break;
                    float angle = (i + distance) * Mathf.PI * 2f / 12f;
                    var target = from + new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * distance;
                    // Stays on the connected mesh: a blocked ray ends at the edge it reached.
                    var spot = NavMesh.Raycast(from, target, out var edge, NavMesh.AllAreas) ? edge.position : target;
                    if (!NavMesh.SamplePosition(spot, out var nav, .5f, NavMesh.AllAreas)) continue;
                    var candidate = nav.position + Vector3.up * controller.skinWidth;
                    if (!HasStandingRoom(controller, candidate)) continue;
                    feet = candidate;
                    return true;
                }
            }
            feet = near;
            return false;
        }

        static readonly float[] navRings = { 0f, 1f, 2f, 3f, 4.5f, 6f, 8f };

        // Host, once per step: a body part that crossed a wall or floor since the last step goes back to the
        // near side and stops moving into it, so a hard throw never carries the cat through the level.
        public bool Contain()
        {
            if (!Active) return false;
            bool corrected = Sweep(hips, ref lastHips);
            corrected |= Sweep(chest, ref lastChest);
            tracked = true;
            return corrected;
        }

        bool Sweep(Part part, ref Vector3 last)
        {
            var now = part.body.position;
            // Loose props move on their own and the joints already push against them, so only fixed geometry counts.
            RaycastHit wall = default;
            bool crossed = tracked && Physics.Linecast(last, now, out wall, World, QueryTriggerInteraction.Ignore) &&
                (wall.rigidbody == null || wall.rigidbody.isKinematic);
            if (crossed)
            {
                // Shift also carries the other part's previous point, so its own sweep stays consistent.
                float radius = part.shape is CapsuleCollider capsule ? capsule.radius : .1f;
                Shift(wall.point + wall.normal * (radius + .03f) - now);
                foreach (var each in parts)
                {
                    float into = Vector3.Dot(each.body.linearVelocity, wall.normal);
                    if (into < 0f) each.body.linearVelocity -= wall.normal * (into * 1.2f);
                }
                now = part.body.position;
            }
            last = now;
            return crossed;
        }

        // Moves the whole body, for example back into the level.
        public void Shift(Vector3 offset)
        {
            foreach (var part in parts) part.body.position += offset;
            lastHips += offset;
            lastChest += offset;
        }

        public float Speed => hips.body.linearVelocity.magnitude;

        public void Stop()
        {
            foreach (var part in parts) part.body.linearVelocity = part.body.angularVelocity = Vector3.zero;
        }

        bool FindStandingRoom(CharacterController controller, RaycastHit support, out Vector3 feet)
        {
            feet = StandOn(controller, support);
            if (HasStandingRoom(controller, feet)) return true;

            // A body can settle closer to a wall than the upright capsule fits.
            const float searchLift = .26f;
            var origin = support.point + Vector3.up * searchLift;
            int world = Physics.DefaultRaycastLayers & ~LayerMask.GetMask("Crew");
            float minimumNormal = Mathf.Cos(controller.slopeLimit * Mathf.Deg2Rad);
            for (int ring = 1; ring <= 2; ring++)
            foreach (var direction in standOffsets)
            {
                var offset = new Vector3(direction.x, 0f, direction.y) * (.17f * ring);
                if (Physics.Linecast(origin, origin + offset, world, QueryTriggerInteraction.Ignore) ||
                    !Physics.Raycast(origin + offset, Vector3.down, out var nearby, searchLift + .20f,
                        world, QueryTriggerInteraction.Ignore) || nearby.normal.y < minimumNormal)
                    continue;
                var candidate = StandOn(controller, nearby);
                if (!HasStandingRoom(controller, candidate)) continue;
                feet = candidate;
                return true;
            }
            return false;
        }

        static Vector3 StandOn(CharacterController controller, RaycastHit floor)
        {
            float slopeClearance = controller.radius * (1f / floor.normal.y - 1f);
            return floor.point + Vector3.up * (controller.skinWidth + slopeClearance);
        }

        public static bool HasStandingRoom(CharacterController controller, Vector3 feet)
        {
            float radius = controller.radius - controller.skinWidth * .5f;
            return !Physics.CheckCapsule(feet + Vector3.up * radius,
                feet + Vector3.up * (ActorTuning.StandingHeight - radius), radius,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        }

        bool GroundBelow(Collider shape, float margin, float slope, out RaycastHit floor)
        {
            var bounds = shape.bounds;
            Vector3 origin = bounds.center + Vector3.up * .04f;
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, groundHits, bounds.extents.y + margin + .04f,
                Physics.DefaultRaycastLayers & ~LayerMask.GetMask("Crew"), QueryTriggerInteraction.Ignore);
            float minimumNormal = Mathf.Cos(slope * Mathf.Deg2Rad);
            floor = default;
            float distance = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
                if (groundHits[i].normal.y >= minimumNormal && groundHits[i].distance < distance)
                {
                    distance = groundHits[i].distance;
                    floor = groundHits[i];
                }
            return floor.collider;
        }

        static bool IsStill(Rigidbody body)
            => body.linearVelocity.sqrMagnitude < ActorTuning.RagdollLinearStability * ActorTuning.RagdollLinearStability &&
               body.angularVelocity.sqrMagnitude < ActorTuning.RagdollAngularStability * ActorTuning.RagdollAngularStability;
    }
}
