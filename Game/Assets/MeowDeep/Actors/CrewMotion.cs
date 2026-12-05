using System;
using UnityEngine;

namespace MeowDeep
{
    public static class CrewMotion
    {
        public static event Action<Vector3, float> NoiseMade;
        internal static int SelectedEmote;
        static readonly RaycastHit[] hits = new RaycastHit[48];

        public static void Emote(int index)
        {
            if (index >= 0 && index < 4) SelectedEmote = index + 1;
        }

        public static void Noise(Vector3 position, float radius)
        {
            if (radius > 0 && Expedition.I && Expedition.I.IsHost) NoiseMade?.Invoke(position, radius);
        }

        // The eye line on the body's axis: aiming and reach start here, inside the capsule.
        public static Vector3 Eyes(CrewMember actor) => actor.position + Vector3.up *
            (actor.reaction == CrewReaction.Ragdoll ? ActorTuning.RagdollEye : ActorTuning.EyeHeight(actor.height));

        // The eyes on the cat's face, ahead of the axis: where the first-person camera looks from.
        public static Vector3 Face(CrewMember actor) => Eyes(actor) +
            Quaternion.Euler(0, actor.yaw, 0) * Vector3.forward * ActorTuning.FaceDistance(actor.height);
        public static Quaternion Look(CrewMember actor) => Quaternion.Euler(actor.pitch, actor.yaw, 0);

        // All eye queries ignore the querying cat and stop on the first opaque object.
        public static Station Aim(CrewMember actor) => actor == null ? null : Aim(actor, actor.yaw, actor.pitch);

        internal static Station Aim(CrewMember actor, float yaw, float pitch) =>
            Aim(actor, Quaternion.Euler(pitch, yaw, 0) * Vector3.forward);

        internal static Station Aim(CrewMember actor, Vector3 direction)
        {
            if (actor == null || !actor.CanAct) return null;
            var axis = Eyes(actor);
            var forward = ActorTuning.Horizontal(direction).normalized;
            var eye = ActorView.FaceEye(axis, axis + forward * ActorTuning.FaceDistance(actor.height));
            int count = Physics.RaycastNonAlloc(eye, direction, hits, 2.3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            Station candidate = null;
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = hits[i];
                if (hit.distance >= nearest || IsActor(hit.collider, actor.id)) continue;
                var marker = hit.collider.GetComponentInParent<Station>();
                if (marker == null && hit.collider.isTrigger) continue;
                nearest = hit.distance;
                candidate = marker;
            }
            if (!candidate) return null;
            bool collectible = candidate.kind == StationKind.Part || candidate.kind == StationKind.Key;
            float reach = candidate.kind == StationKind.HandIn && actor.held == 6 ? 2f : collectible ? 2.3f : 2.2f;
            return Vector3.Distance(axis, eye + direction * nearest) <= reach ? candidate : null;
        }

        internal static bool IsActor(Collider collider, string id)
        {
            return collider.TryGetComponent<ActorView>(out var view) && view.Id == id;
        }

        public static void Step(CrewMember actor, PilotInput input, float dt)
        {
            if (actor == null || actor.hp <= 0 || actor.reaction is CrewReaction.Ragdoll or CrewReaction.GetUp ||
                !WorldMap.Current || dt <= 0 || Expedition.I.State.transitioning) return;
            if (!actor.CanAct)
                input = new PilotInput { yaw = actor.yaw, pitch = actor.pitch, crouch = actor.crouched };
            ActorView view = ActorStage.Body(actor);
            if (!view) return;
            // Split a long render frame so a late host frame cannot skip a small obstacle.
            int ticks = Mathf.Max(1, Mathf.CeilToInt(Mathf.Min(dt, .15f) / .03334f));
            for (int i = 0; i < ticks; i++)
            {
                Integrate(actor, input, Mathf.Min(dt, .15f) / ticks, view);
                input.jump = false;
            }
        }

        internal static void Integrate(CrewMember actor, PilotInput input, float dt, ActorView view)
        {
            var controller = view.Controller;
            view.Place(actor.position);
            if (!controller.enabled) controller.enabled = true;
            actor.yaw = Mathf.Repeat(input.yaw, 360f);
            actor.pitch = Mathf.Clamp(input.pitch, -ActorTuning.MaxPitch, ActorTuning.MaxPitch);
            if (input.crouch && !actor.crouched) actor.crouchHold = ActorTuning.CrouchHold;
            actor.crouchHold = Mathf.Max(0, actor.crouchHold - dt);
            bool crouch = input.crouch || actor.crouchHold > 0;
            if (!crouch && actor.height < ActorTuning.StandingHeight && !Headroom(actor, controller)) crouch = true;
            actor.crouched = crouch;
            var targetHeight = crouch ? ActorTuning.CrouchHeight : ActorTuning.StandingHeight;
            var postureDuration = crouch ? ActorTuning.CrouchDownTime : ActorTuning.CrouchUpTime;
            actor.height = Mathf.MoveTowards(actor.height, targetHeight,
                dt * (ActorTuning.StandingHeight - ActorTuning.CrouchHeight) / postureDuration);
            view.Resize(actor.height);
            Vector3 direction = ActorTuning.Wish(input.move, actor.yaw);
            actor.sprinting = ActorTuning.Sprint(input.sprint, direction.sqrMagnitude > .0001f, crouch, CarryCost(actor), dt,
                ref actor.stamina, ref actor.exhausted);
            float speed = ActorTuning.WalkSpeed * (crouch ? ActorTuning.CrouchMultiplier : actor.sprinting ? ActorTuning.SprintMultiplier : 1f);
            if (actor.held == 4) speed *= ActorTuning.HeavyMultiplier;
            Vector3 horizontal = actor.CanAct ? ActorTuning.Horizontal(actor.velocity) : Vector3.zero;
            var velocity = ActorTuning.Accelerate(horizontal, direction * speed, dt);
            float vertical = actor.grounded && actor.velocity.y < 0 ? -1f : actor.velocity.y;
            if (input.jump && actor.grounded && ActorTuning.CanJump(actor.stamina))
            {
                vertical = JumpSpeed(actor, direction);
                ActorTuning.Spend(ref actor.stamina, ActorTuning.JumpCost);
            }
            float nextVertical = vertical - ActorTuning.Gravity * dt;
            // Keep the horizontal impulse through the flight and brake when the capsule lands.
            Vector3 push = actor.grounded && vertical <= 0f
                ? Vector3.MoveTowards(actor.knockback, Vector3.zero, ActorTuning.KnockbackDeceleration * dt)
                : actor.knockback;
            Vector3 displacement = (velocity + (actor.knockback + push) * .5f +
                Vector3.up * ((vertical + nextVertical) * .5f)) * dt;
            Vector3 previous = controller.transform.position;
            var result = view.Move(displacement, actor.CanAct ? direction * speed : Vector3.zero);
            bool grounded = (result & CollisionFlags.Below) != 0;
            if (grounded && !actor.grounded && nextVertical < -1f) Noise(controller.transform.position, ActorTuning.LandingNoise);
            actor.grounded = grounded;
            actor.position = controller.transform.position;
            actor.velocity = ActorTuning.Horizontal(actor.position - previous) / dt;
            actor.knockback = (result & CollisionFlags.Sides) != 0
                ? Vector3.ClampMagnitude(actor.velocity, push.magnitude) : push;
            actor.velocity.y = grounded ? -1f : (result & CollisionFlags.Above) != 0 && nextVertical > 0f ? 0f : nextVertical;
            if (grounded && !crouch && actor.CanAct)
            {
                actor.noiseTravel += ActorTuning.Horizontal(actor.position - previous).magnitude;
                if (actor.noiseTravel >= ActorTuning.StepDistance)
                {
                    actor.noiseTravel %= ActorTuning.StepDistance;
                    Noise(actor.position, actor.sprinting ? ActorTuning.RunningNoise : ActorTuning.WalkingNoise);
                }
            }
        }

        static bool Headroom(CrewMember actor, CharacterController controller)
        {
            float radius = controller.radius - controller.skinWidth;
            float height = actor.height - radius;
            var start = actor.position + Vector3.up * height;
            int count = Physics.SphereCastNonAlloc(start, radius, Vector3.up, hits,
                ActorTuning.StandingHeight - actor.height + .005f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (hits[i].collider != controller) return false;
            return true;
        }

        // Stamina per second for the loose props in the paws, from the arm states every machine has.
        // Both paws on one prop carry its mass once.
        internal static float CarryCost(CrewMember actor)
        {
            bool left = actor.leftArm.grip == ArmGrip.Prop, right = actor.rightArm.grip == ArmGrip.Prop;
            if (!left && !right) return 0f;
            float mass = left ? PropMass(actor.leftArm.target) : 0f;
            if (right && !(left && actor.rightArm.target != 0 && actor.rightArm.target == actor.leftArm.target))
                mass += PropMass(actor.rightArm.target);
            return ActorTuning.CarryCost((left ? 1 : 0) + (right ? 1 : 0), mass);
        }

        // A rigid body without PhysicsProp counts as a light crate.
        static float PropMass(int id)
        {
            var prop = PhysicsProp.Find(id);
            return prop ? prop.Weight : 6f;
        }

        static float JumpSpeed(CrewMember actor, Vector3 direction)
        {
            if (HasBoost(actor)) return ActorTuning.JumpSpeed(true);
            var post = WorldMap.Current.scratchPost;
            bool parkour = post && ActorTuning.Horizontal(actor.position - post.position).sqrMagnitude <=
                ActorTuning.ScratchPostApproach * ActorTuning.ScratchPostApproach;
            float height = parkour ? ActorTuning.ScratchPostJumpHeight : CrateJumpHeight(actor, direction);
            return Mathf.Sqrt(2f * ActorTuning.Gravity * height);
        }

        // A step crate is taller than the normal jump. Give the cat clearance when it jumps towards a crate
        // within climbing height, including when approaching the next crate from the top of the first one.
        static float CrateJumpHeight(CrewMember actor, Vector3 direction)
        {
            if (direction == Vector3.zero) return ActorTuning.JumpHeight;
            var start = actor.position + Vector3.up * ActorTuning.JumpHeight;
            int count = Physics.SphereCastNonAlloc(start, .12f, direction.normalized, hits, 1.05f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            RaycastHit nearest = default;
            float distance = float.PositiveInfinity;
            for (int i = 0; i < count; ++i)
            {
                var hit = hits[i];
                if (hit.distance <= 0f || hit.distance >= distance || IsActor(hit.collider, actor.id)) continue;
                nearest = hit;
                distance = hit.distance;
            }
            if (nearest.collider is BoxCollider box && nearest.rigidbody &&
                nearest.rigidbody.TryGetComponent<PhysicsProp>(out var prop) && prop.Loose && !prop.Beam)
            {
                float rise = box.bounds.max.y - actor.position.y;
                if (rise > ActorTuning.JumpHeight && rise <= ActorTuning.ClimbHeight) return rise + .08f;
            }
            return ActorTuning.JumpHeight;
        }

        static bool HasBoost(CrewMember actor)
        {
            foreach (var helper in Expedition.I.State.crew)
                if (helper.id != actor.id && ActorTuning.BoostPossible(actor.position, helper.position, helper.CanAct,
                    helper.crouched, helper.grounded)) return true;
            return false;
        }
    }
}
