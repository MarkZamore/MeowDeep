using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

namespace MeowDeep
{
    [RequireComponent(typeof(CharacterController))]
    public sealed class ActorView : MonoBehaviour
    {
        public string Id { get; private set; }
        public CharacterController Controller { get; private set; }
        internal ReachArms Arms { get; private set; }

        static readonly int JumpState = Animator.StringToHash("Jump");
        Transform visual;
        internal Transform DrawRoot { get; private set; }
        internal ActorPose DrawnPose { get; private set; }
        internal readonly ActorPresentation Presentation = new ActorPresentation();
        Animator animator;
        CatGait gait;
        static readonly int GaitPhase = Animator.StringToHash("GaitPhase");
        ActorRagdoll ragdoll;
        internal void PauseRagdoll(bool paused) => ragdoll?.SetPaused(paused);
        CrewReaction displayedReaction;
        Transform head, leftArm, rightArm, eyeAnchor;
        Vector3 eyeOffset;
        Vector3 restPosition;
        Quaternion restRotation, headRest, leftRest, rightRest;
        Renderer[] surfaces;
        CatAppearance appearance;
        float stepTravel;
        int foot, lastColor = -1, lastAnimation, heardHp = -1;
        int shownSlot = -1;
        bool wasGrounded = true, leftOut, rightOut;
        Vector3 previousVisual;
        bool initialized, wasHidden;
        Vector3 safeFeet;
        Vector3 doorPushVelocity;
        bool hasSafe;
        float voidTime;

        internal void Bind(CrewMember member)
        {
            Id = member.id;
            Controller = GetComponent<CharacterController>();
            Controller.radius = ActorTuning.CapsuleRadius;
            Controller.skinWidth = .025f;
            Controller.stepOffset = .20f;
            Controller.minMoveDistance = 0;
            Resize(member.height);
            DrawRoot = new GameObject("Drawn pose").transform;
            DrawRoot.SetParent(transform, false);
            DrawnPose = ActorPose.Of(member);
            visual = AttachVisual(DrawRoot, "Cat");
            visual.localScale *= ActorTuning.CatScale;
            animator = visual.GetComponentInChildren<Animator>();
            Place(member.position);
            transform.rotation = Quaternion.Euler(0, member.yaw, 0);
            if (animator)
            {
                animator.applyRootMotion = false;
                // The own cat draws only its shadow in first person, and the wardrobe mirror renders outside camera
                // culling. A culled Animator would freeze the running cat there.
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            }
            ragdoll = new ActorRagdoll(transform, visual, animator);
            var rig = visual.GetComponent<ActorRagdollRig>();
            if (rig && rig.hips && rig.left.thigh && rig.left.shin && rig.left.foot &&
                rig.right.thigh && rig.right.shin && rig.right.foot)
                gait = new CatGait(DrawRoot, rig);
            head = ragdoll.Head;
            eyeAnchor = head ? head : visual;
            eyeOffset = eyeAnchor.InverseTransformPoint(transform.position + Vector3.up * ActorTuning.StandingEye +
                transform.forward * ActorTuning.FaceAhead);
            leftArm = ragdoll.LeftArm;
            rightArm = ragdoll.RightArm;
            if (leftArm) leftRest = leftArm.localRotation;
            if (rightArm) rightRest = rightArm.localRotation;
            restPosition = visual.localPosition;
            restRotation = visual.localRotation;
            if (head) headRest = head.localRotation;
            surfaces = visual.GetComponentsInChildren<Renderer>();
            Arms = ReachArms.Attach(transform, leftArm, rightArm);
            appearance = visual.GetComponent<CatAppearance>();
            previousVisual = member.position;
            initialized = true;
        }

        internal CollisionFlags Move(Vector3 displacement, Vector3 intendedVelocity)
        {
            doorPushVelocity = intendedVelocity;
            try { return Controller.Move(displacement); }
            finally { doorPushVelocity = Vector3.zero; }
        }

        void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (doorPushVelocity.sqrMagnitude < ActorTuning.DoorBodyMinSpeed * ActorTuning.DoorBodyMinSpeed ||
                !Expedition.I || !Expedition.I.IsHost || !RadioLink.CanAdvance) return;
            var door = ReachArms.DoorLeaf(hit.collider);
            if (door) door.PushByCat(hit.point, hit.normal, doorPushVelocity, transform.position);
        }

        internal static Transform AttachVisual(Transform parent, string prefabName)
        {
            var prefab = Resources.Load<GameObject>("MeowDeep/" + prefabName);
            if (prefab) return Instantiate(prefab, parent, false).transform;
            // A missing art asset remains visible when previewing a work-in-progress scene.
            GameObject pod = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            pod.name = "Visual";
            var shape = pod.GetComponent<Collider>();
            shape.enabled = false;
            Destroy(shape);
            pod.transform.SetParent(parent, false);
            pod.transform.localPosition = Vector3.up * .5f;
            pod.transform.localScale = Vector3.one * .5f;
            return pod.transform;
        }

        public void Place(Vector3 feet)
        {
            if ((transform.position - feet).sqrMagnitude < .000001f) return;
            bool on = Controller.enabled;
            Controller.enabled = false;
            transform.position = feet;
            Controller.enabled = on;
        }

        public void Resize(float h)
        {
            h = Mathf.Clamp(h, ActorTuning.CrouchHeight, ActorTuning.StandingHeight);
            if (Mathf.Approximately(h, Controller.height)) return;
            Controller.height = h;
            Controller.center = new Vector3(0, h * .5f, 0);
        }

        internal Vector3 DrawnCenter => ragdoll.Center;
        internal Vector3 BodyCenter => ragdoll.Active ? ragdoll.Center : transform.TransformPoint(DrawRoot.InverseTransformPoint(ragdoll.Center));

        internal Vector3 FirstPersonEye(CrewMember actor, float recovery, float viewYaw)
        {
            if (actor.reaction == CrewReaction.Normal)
                return FaceEye(DrawnPose.Eye, DrawnPose.Face(viewYaw));
            var normalEye = FaceEye(CrewMotion.Eyes(actor), CrewMotion.Face(actor));
            if (actor.reaction == CrewReaction.Hit) return normalEye;

            Vector3 anchor = eyeAnchor.position;
            Vector3 offset = eyeAnchor.TransformPoint(eyeOffset) - anchor;
            float length = offset.magnitude;
            if (length > .001f && Physics.SphereCast(anchor, .06f, offset / length, out var wall, length,
                Physics.DefaultRaycastLayers & ~LayerMask.GetMask("Crew"), QueryTriggerInteraction.Ignore))
                offset *= Mathf.Max(0f, wall.distance - .02f) / length;

            var poseEye = anchor + offset;
            if (actor.reaction == CrewReaction.Fall)
                return Vector3.Lerp(normalEye, poseEye, Mathf.SmoothStep(0f, 1f, actor.reactionTime / ActorTuning.FallTime));
            return Vector3.Lerp(poseEye, normalEye, recovery);
        }

        // The camera on the cat's face. A face pressed to a wall stops short of it, so the view never
        // passes into the wall.
        internal static Vector3 FaceEye(Vector3 axis, Vector3 face)
        {
            Vector3 ahead = face - axis;
            float length = ahead.magnitude;
            if (length > .001f && Physics.SphereCast(axis, .08f, ahead / length, out var wall, length,
                Physics.DefaultRaycastLayers & ~LayerMask.GetMask("Crew"), QueryTriggerInteraction.Ignore))
                return axis + ahead / length * Mathf.Max(0f, wall.distance - .02f);
            return face;
        }

        // `launch` is the velocity of the blow that killed the cat: zero for a quiet death.
        internal void StartDeath(CrewMember actor, Vector3 launch)
        {
            if (!ragdoll.Active && actor.reaction == CrewReaction.Ragdoll)
                StartPhysics(actor, Vector3.zero, 0f, actor.ragdollPose);
            var direction = ActorTuning.Horizontal(launch).normalized;
            if (ragdoll.Active)
            {
                if (launch.sqrMagnitude > 0f) ragdoll.Kick(launch * ActorTuning.DownedPushShare, ActorTuning.LaunchSpin * .5f);
            }
            else if (launch.sqrMagnitude > .01f)
            {
                StartPhysics(actor, direction, 0f);
                ragdoll.Launch(launch, ActorTuning.LaunchSpin);
            }
            else StartPhysics(actor, direction, ActorTuning.DeathImpulse);
            actor.reaction = CrewReaction.Ragdoll;
            actor.reactionTime = 0;
            actor.ragdollStillTime = 0;
            actor.ragdollPose = ragdoll.Capture();
        }

        // A strong blow: the cat goes limp at once and flies along the arc given by `launch`.
        // A cat that is already on the ground is pushed further instead, without restarting its timers.
        internal void Launch(CrewMember actor, Vector3 launch)
        {
            if (actor.reaction == CrewReaction.Ragdoll)
            {
                if (!ragdoll.Active) StartPhysics(actor, Vector3.zero, 0f, actor.ragdollPose);
                ragdoll.Kick(launch * ActorTuning.DownedPushShare, ActorTuning.LaunchSpin * .5f);
                actor.ragdollStillTime = 0;
                actor.ragdollPose = ragdoll.Capture();
                return;
            }
            if (ragdoll.Active) ragdoll.End();
            StartPhysics(actor, ActorTuning.Horizontal(launch).normalized, 0f);
            ragdoll.Launch(launch, ActorTuning.LaunchSpin);
            actor.reaction = CrewReaction.Ragdoll;
            actor.reactionTime = 0;
            actor.ragdollStillTime = 0;
            actor.ragdollPose = ragdoll.Capture();
        }

        void StartPhysics(CrewMember actor, Vector3 direction, float speed, RagdollJointPose[] pose = null)
        {
            DrawRoot.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            Presentation.Reset();
            if (actor.reaction != CrewReaction.GetUp) Place(actor.position);
            Controller.enabled = false;
            if (animator) animator.enabled = false;
            var velocity = actor.velocity + direction * speed;
            velocity.y = Mathf.Clamp(velocity.y, -ActorTuning.MaxRagdollSpeed, ActorTuning.MaxLaunchLift);
            ragdoll.Begin(Vector3.ClampMagnitude(velocity, ActorTuning.MaxRagdollSpeed), direction, 5f, pose);
            actor.grounded = actor.sprinting = false;
            actor.velocity = actor.knockback = Vector3.zero;
        }

        internal void AdvanceReaction(CrewMember actor, float dt)
        {
            actor.reactionTime += dt;
            switch (actor.reaction)
            {
                case CrewReaction.Hit when actor.reactionTime >= ActorTuning.HitTime &&
                    (actor.grounded || actor.reactionTime >= ActorTuning.MaxHitTime):
                    actor.reaction = CrewReaction.Normal;
                    actor.knockback = Vector3.zero;
                    actor.velocity = Vector3.up * actor.velocity.y;
                    break;
                case CrewReaction.Fall when actor.reactionTime >= ActorTuning.FallTime:
                    StartPhysics(actor, actor.reactionDirection, 0f);
                    actor.reaction = CrewReaction.Ragdoll;
                    actor.reactionTime = 0;
                    actor.ragdollPose = ragdoll.Capture();
                    break;
                case CrewReaction.Ragdoll:
                    if (!ragdoll.Active) StartPhysics(actor, Vector3.zero, 0f, actor.ragdollPose);
                    ragdoll.Contain();
                    if (OutOfMap(dt) && !(actor.hp > 0 && WorldMap.Current && WorldMap.Current.InPit(ragdoll.Center, true)))
                    {
                        Rescue(actor);
                        break;
                    }
                    actor.ragdollPose = ragdoll.Capture();
                    actor.position = ragdoll.FeetEstimate;
                    if (actor.hp <= 0 || actor.reactionTime < ActorTuning.RagdollTime) break;
                    bool stood = ragdoll.TryStand(Controller, actor.yaw, dt, ref actor.ragdollStillTime, out var feet, out var yaw, out var pose);
                    // Wedged under a table or behind furniture the body may never settle or find room: after a
                    // while the cat stands up anyway in the nearest free spot.
                    if (!stood && actor.reactionTime >= ActorTuning.RagdollRescueTime && ragdoll.Speed < ActorTuning.RescueSpeed)
                    {
                        ragdoll.ForceStand(Controller, actor.yaw, hasSafe ? safeFeet : null, out feet, out yaw, out pose);
                        stood = true;
                    }
                    if (stood)
                    {
                        if (!InsideMap(feet)) feet = SafePoint(feet);
                        ragdoll.Present(null, true);
                        ragdoll.End();
                        actor.reaction = CrewReaction.GetUp;
                        actor.recoveryPose = pose;
                        actor.reactionTime = 0;
                        actor.reactionDuration = GetUpDuration(pose);
                        actor.position = feet;
                        actor.yaw = yaw;
                        actor.height = ActorTuning.StandingHeight;
                        actor.crouched = false;
                        actor.crouchHold = 0;
                    }
                    break;
                case CrewReaction.GetUp when actor.reactionTime >= actor.reactionDuration:
                    if (!ActorRagdoll.HasStandingRoom(Controller, actor.position))
                    {
                        // Something moved over the cat while it rose: wait a little, then step aside.
                        if (actor.reactionTime < actor.reactionDuration + ActorTuning.GetUpRoomWait) break;
                        if (ActorRagdoll.FindRoom(Controller, actor.position, out var room)) actor.position = room;
                    }
                    actor.ResetReaction();
                    actor.grounded = true;
                    break;
            }
        }

        // Host, after each movement step: remembers where the cat last stood on solid ground and brings back
        // one that fell far below it.
        internal void NoteFooting(CrewMember actor)
        {
            var map = WorldMap.Current;
            if (actor.hp > 0 && map && map.Deadly(actor.position))
            {
                Expedition.I.FallIntoPit(actor, SafePoint(actor.position));
                return;
            }
            if (actor.hp <= 0 || actor.reaction != CrewReaction.Normal) return;
            // A puzzle chasm that is not lethal sends the cat back to where it last stood, like a fall out of the map.
            if (!Finite(actor.position) || hasSafe && actor.position.y < safeFeet.y - ActorTuning.VoidDepth ||
                map && map.InPit(actor.position))
            {
                actor.position = SafePoint(actor.position);
                actor.velocity = actor.knockback = Vector3.zero;
                Place(actor.position);
                return;
            }
            if (!actor.grounded || actor.crouched) return;
            safeFeet = actor.position;
            hasSafe = true;
        }

        // No floor anywhere below the body for a moment: it left the level through a gap or over a wall.
        bool OutOfMap(float dt)
        {
            var center = ragdoll.Center;
            bool lost = !Finite(center) || hasSafe && center.y < safeFeet.y - ActorTuning.VoidDepth ||
                !Physics.Raycast(center, Vector3.down, ActorTuning.VoidDepth, Physics.DefaultRaycastLayers & ~LayerMask.GetMask("Crew"),
                    QueryTriggerInteraction.Ignore);
            voidTime = lost ? voidTime + dt : 0f;
            return voidTime >= ActorTuning.VoidRescueTime;
        }

        void Rescue(CrewMember actor)
        {
            voidTime = 0f;
            var point = SafePoint(ragdoll.Center);
            if (actor.hp > 0)
            {
                ragdoll.End();
                actor.ResetReaction();
                actor.position = point;
                actor.velocity = actor.knockback = Vector3.zero;
                actor.height = ActorTuning.StandingHeight;
                actor.crouched = false;
                actor.grounded = true;
                Place(point);
                return;
            }
            // A fallen cat's body is set down where its teammates can reach it.
            ragdoll.Shift(point + Vector3.up * .5f - ragdoll.Center);
            ragdoll.Stop();
            actor.ragdollPose = ragdoll.Capture();
            actor.position = ragdoll.FeetEstimate;
        }

        // Where a standing cat may end up: on the floor's navigation mesh, when the floor has one.
        bool InsideMap(Vector3 feet)
        {
            if (!hasSafe || !NavMesh.SamplePosition(safeFeet, out _, 2f, NavMesh.AllAreas)) return true;
            return NavMesh.SamplePosition(feet, out _, 3f, NavMesh.AllAreas);
        }

        internal Vector3 SafePoint(Vector3 near)
        {
            if (hasSafe && ActorRagdoll.HasStandingRoom(Controller, safeFeet)) return safeFeet;
            if (Finite(near) && NavMesh.SamplePosition(near, out var nav, 10f, NavMesh.AllAreas))
            {
                var feet = nav.position + Vector3.up * Controller.skinWidth;
                if (ActorRagdoll.HasStandingRoom(Controller, feet)) return feet;
            }
            var map = WorldMap.Current;
            if (map && map.spawns.Length > 0) return map.spawns[0];
            return hasSafe ? safeFeet : Vector3.zero;
        }

        static bool Finite(Vector3 v) => float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);

        internal void ShowFirstPersonBodyInMirror(bool visible)
        {
            if (!wasHidden) return;
            foreach (var surface in surfaces)
                surface.shadowCastingMode = visible ? ShadowCastingMode.On : ShadowCastingMode.ShadowsOnly;
        }

        // `facing` turns only the drawn body, for example towards the wardrobe camera; the cat keeps its heading.
        internal void Present(CrewMember actor, bool firstPerson, bool simulated, float? facing = null, ActorPose? pose = null)
        {
            if (!initialized) return;
            HearDamage(actor);
            HearHands(actor);
            DrawnPose = pose ?? ActorPose.Of(actor);
            if (pose == null)
            {
                Presentation.Reset();
                DrawRoot.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            }
            if (ragdoll.Active && (!simulated || actor.reaction != CrewReaction.Ragdoll)) ragdoll.End();
            bool observer = actor.hp <= 0 && !actor.participated && actor.reaction == CrewReaction.Normal;
            if (visual.gameObject.activeSelf == observer) visual.gameObject.SetActive(!observer);
            bool trackGait = gait != null && actor.grounded && !actor.noclip && !observer && actor.hp > 0 &&
                actor.reaction == CrewReaction.Normal;
            bool plantFeet = trackGait && actor.emoteTime <= 0;
            if (!trackGait) gait?.Reset();
            if (observer) { Controller.enabled = false; return; }
            if (wasHidden != firstPerson)
            {
                foreach (var surface in surfaces)
                    surface.shadowCastingMode = firstPerson ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
                wasHidden = firstPerson;
            }
            if (actor.color != lastColor)
            {
                lastColor = actor.color;
                if (appearance) appearance.SetCoat(actor.color, surfaces, Arms);
            }
            if (actor.reaction == CrewReaction.Ragdoll || actor.hp <= 0)
            {
                Controller.enabled = false;
                if (animator) animator.enabled = false;
                if (simulated && !ragdoll.Active)
                {
                    if (actor.reaction == CrewReaction.Ragdoll) StartPhysics(actor, Vector3.zero, 0f, actor.ragdollPose);
                    else StartDeath(actor, Vector3.zero);
                }
                ragdoll.Present(actor.ragdollPose, ragdoll.Active);
                displayedReaction = CrewReaction.Ragdoll;
                return;
            }

            if (actor.reaction == CrewReaction.GetUp && displayedReaction != CrewReaction.GetUp)
            {
                if (displayedReaction != CrewReaction.Ragdoll && actor.ragdollPose?.Length > 0)
                    ragdoll.Present(actor.ragdollPose, false);
                ragdoll.SaveBlendPose();
            }
            if (actor.reaction == CrewReaction.Normal && displayedReaction != CrewReaction.Normal)
            {
                ragdoll.RestoreReferencePose();
                lastAnimation = 0;
            }
            displayedReaction = actor.reaction;
            Resize(actor.height);
            Place(actor.position);
            Controller.enabled = !actor.noclip && actor.reaction != CrewReaction.GetUp;
            transform.rotation = Quaternion.Euler(0, facing ?? actor.yaw, 0);
            DrawRoot.SetPositionAndRotation(DrawnPose.feet, Quaternion.Euler(0, facing ?? DrawnPose.yaw, 0));
            if (actor.reaction != CrewReaction.Normal)
            {
                PresentReaction(actor);
                previousVisual = actor.position;
                return;
            }

            float crouch = Mathf.InverseLerp(ActorTuning.StandingHeight, ActorTuning.CrouchHeight, DrawnPose.height);
            if (trackGait) gait.Advance(Time.deltaTime, crouch, actor.sprinting);
            if (animator && animator.runtimeAnimatorController)
            {
                animator.enabled = true;
                if (trackGait) animator.SetFloat(GaitPhase, gait.ClipPhase);
                bool moving = ActorTuning.Horizontal(actor.velocity).sqrMagnitude > .12f || trackGait && gait.Traveling;
                bool jumping = !actor.grounded && (actor.velocity.y > .1f || lastAnimation == JumpState);
                string state = jumping ? "Jump" : actor.crouched ? moving ? "CrouchWalk" : "Crouch" :
                    moving ? actor.sprinting ? "Run" : "Walk" : "Idle";
                int hash = Animator.StringToHash(state);
                animator.speed = state == "Crouch" ? 0f : 1f;
                if (hash != lastAnimation && animator.HasState(0, hash))
                {
                    if (state == "Crouch") animator.Play(hash, 0, .5f);
                    else animator.CrossFadeInFixedTime(hash, .10f);
                }
                lastAnimation = hash;
                if (plantFeet)
                {
                    animator.Update(0f);
                    gait.WidenSwing(actor.held <= 0);
                }
            }
            if (head && animator) head.localRotation = headRest * Quaternion.AngleAxis(DrawnPose.pitch * .37f, Vector3.right);
            Pose(actor);
            if (plantFeet) gait.ApplyContacts();
            float distance = ActorTuning.Horizontal(actor.position - previousVisual).magnitude;
            previousVisual = actor.position;
            // A cat that leaves the ground going up has jumped; one of its footsteps marks the leap.
            if (wasGrounded && !actor.grounded && actor.velocity.y > 1.2f) Soundscape.Jump(actor.position);
            wasGrounded = actor.grounded;
            if (distance < 2f && actor.grounded)
            {
                // The steps keep time with the camera bob; a crouching cat takes shorter, softer ones.
                float stride = ActorTuning.StepStride(ActorTuning.Horizontal(actor.velocity).magnitude, actor.crouched);
                stepTravel += distance;
                while (stepTravel >= stride)
                {
                    stepTravel -= stride;
                    if (actor.crouched) Soundscape.Sneak(actor.position, foot++ % 3);
                    else Soundscape.Step(actor.position, foot++ % 3);
                }
            }
        }

        // Every machine: an item drawn from a quick slot into the paws or put back, and a paw stretching out.
        void HearHands(CrewMember actor)
        {
            int slot = actor.selectedSlot;
            if (shownSlot >= 0 && slot != shownSlot && actor.CanAct)
            {
                bool drawn = Slotted(actor, slot), stowed = Slotted(actor, shownSlot);
                if (drawn || stowed) Soundscape.Equip(actor.position, drawn);
            }
            shownSlot = slot;
            leftOut = Reached(actor, actor.leftArm, leftOut);
            rightOut = Reached(actor, actor.rightArm, rightOut);
        }

        static bool Slotted(CrewMember actor, int slot) =>
            slot is >= 1 and <= Hotbar.Size && !string.IsNullOrEmpty(actor.quickSlots[slot - 1]);

        static bool Reached(CrewMember actor, ArmState arm, bool wasOut)
        {
            bool isOut = arm.extend > (wasOut ? .02f : .08f);
            if (isOut && !wasOut && actor.CanAct) Soundscape.Reach(actor.position + Vector3.up * .8f);
            return isOut;
        }

        // Every machine: health the snapshot takes away is a blow the cat feels, and an enemy striking beside it
        // adds the knock of its blow.
        void HearDamage(CrewMember actor)
        {
            int last = heardHp;
            heardHp = actor.hp;
            if (last <= actor.hp || Expedition.I?.State.phase != "Dungeon") return;
            Soundscape.Hurt(actor.position);
            var enemy = WatcherBrain.StrikingNear(actor.position);
            if (enemy) Soundscape.EnemyHit(Vector3.Lerp(enemy.transform.position, actor.position, .6f) + Vector3.up * .6f);
        }

        void PresentReaction(CrewMember actor)
        {
            visual.SetLocalPositionAndRotation(restPosition, restRotation);
            if (actor.reaction == CrewReaction.GetUp)
            {
                float progress = Mathf.Clamp01(actor.reactionTime / actor.reactionDuration);
                ragdoll.RestoreReferencePose();
                bool animated = Sample(GetUpState(actor.recoveryPose), progress);
                // The placeholder rig rises through a lowered pose and keeps the body's original heading.
                if (!animated)
                {
                    float rise = Mathf.Sin(progress * Mathf.PI);
                    float lean = actor.recoveryPose is RagdollBodyPose.FaceDown or RagdollBodyPose.SideDown ? 26f : -18f;
                    visual.localPosition = restPosition - Vector3.up * (.28f * rise);
                    visual.localRotation = restRotation * Quaternion.Euler(lean * rise, 0, 0);
                }
                float blend = animated ? Mathf.Clamp01(actor.reactionTime / ActorTuning.GetUpBlend) : progress;
                ragdoll.BlendToAnimation(Mathf.SmoothStep(0f, 1f, blend));
                return;
            }

            bool falling = actor.reaction == CrewReaction.Fall;
            float phase = Mathf.Clamp01(actor.reactionTime / (falling ? ActorTuning.FallTime : ActorTuning.HitTime));
            string name = falling ? actor.fallForward ? "FallForward" : "FallBackward" : "HitReaction";
            if (Sample(name, phase)) return;
            float tilt = falling ? Mathf.SmoothStep(0, 28f, phase) : 11f * Mathf.Sin(phase * Mathf.PI);
            var direction = transform.InverseTransformDirection(actor.reactionDirection);
            visual.localRotation = restRotation * Quaternion.Euler(direction.z * tilt, 0, -direction.x * tilt);
        }

        bool Sample(string state, float progress)
        {
            if (!animator) return false;
            int hash = StateHash(state);
            animator.enabled = hash != 0;
            if (hash == 0) return false;
            animator.Play(hash, 0, Mathf.Min(progress, .9999f));
            animator.Update(0);
            return true;
        }

        int StateHash(string name)
        {
            if (!animator || !animator.runtimeAnimatorController || animator.layerCount == 0) return 0;
            int hash = Animator.StringToHash(animator.GetLayerName(0) + "." + name);
            return animator.HasState(0, hash) ? hash : 0;
        }

        string GetUpState(RagdollBodyPose pose)
        {
            if ((pose == RagdollBodyPose.SideUp || pose == RagdollBodyPose.SideDown) &&
                StateHash("GetUpFromSide") != 0) return "GetUpFromSide";
            return pose is RagdollBodyPose.FaceUp or RagdollBodyPose.SideUp ? "GetUpFromBack" : "GetUpFromFront";
        }

        float GetUpDuration(RagdollBodyPose pose)
        {
            string state = GetUpState(pose);
            if (StateHash(state) != 0)
                foreach (var clip in animator.runtimeAnimatorController.animationClips)
                    if (clip.name == state || clip.name.EndsWith("|" + state, System.StringComparison.Ordinal))
                        return Mathf.Max(ActorTuning.GetUpBlend, clip.length);
            return ActorTuning.GetUpTime;
        }

        // The paws are drawn apart from the body, which hides from its own first-person camera.
        internal void PresentArms(CrewMember actor, bool local, float yaw, float pitch)
        {
            if (!initialized || !Arms) return;
            var frame = new ArmFrame(DrawnPose.Eye, local ? yaw : DrawnPose.yaw, local ? pitch : DrawnPose.pitch, actor.id);
            Arms.Present(actor, local, frame, Time.deltaTime);
            if (appearance)
            {
                appearance.leftArm.enabled = !Arms.Shown(true);
                appearance.rightArm.enabled = !Arms.Shown(false);
            }
        }

        void Pose(CrewMember actor)
        {
            Quaternion rotation = Quaternion.identity;
            Vector3 offset = Vector3.zero;
            if (actor.emoteTime > 0 && actor.emote >= 0)
            {
                float blend = Mathf.Clamp01(actor.emoteTime * 4f);
                float wave = Mathf.Sin(actor.emoteTime * 12f);
                switch (actor.emote)
                {
                    case 0: rotation = Quaternion.Euler(18, -10, -14); break;
                    case 1: rotation = Quaternion.Euler(42, 0, 0); break;
                    case 2: rotation = Quaternion.Euler(-9, wave * 17, wave * 9); offset.y = Mathf.Abs(wave) * .10f; break;
                    case 3: rotation = Quaternion.Euler(0, wave * 27, wave * 19); break;
                }
                rotation = Quaternion.Slerp(Quaternion.identity, rotation, blend);
            }
            if (actor.emoteTime > 0)
            {
                float wave = Mathf.Sin(actor.emoteTime * 12f);
                switch (actor.emote)
                {
                    case 0:
                        Twist(rightArm, rightRest, -130, -18);
                        if (head) head.localRotation = headRest * Quaternion.Euler(20, 0, 12);
                        break;
                    case 1: Twist(rightArm, rightRest, -65, -28); break;
                    case 2:
                        Twist(leftArm, leftRest, -115, 38 + wave * 18);
                        Twist(rightArm, rightRest, -115, -38 - wave * 18);
                        break;
                    case 3:
                        Twist(leftArm, leftRest, -64 - wave * 52, 42);
                        Twist(rightArm, rightRest, -64 + wave * 52, -42);
                        break;
                }
            }
            else if (actor.held > 0)
            {
                // Keep the paws around the relic while the locomotion clip drives the feet.
                Twist(leftArm, leftRest, -69, -12);
                Twist(rightArm, rightRest, -69, 12);
            }
            visual.localRotation = restRotation * rotation;
            visual.localPosition = restPosition + offset;
        }

        static void Twist(Transform arm, Quaternion bind, float reach, float spread)
        {
            if (arm) arm.localRotation = bind * Quaternion.Euler(reach, 0, spread);
        }
    }
}
