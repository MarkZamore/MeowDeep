using UnityEngine;

namespace MeowDeep
{
    // How the own first-person camera moves on top of the eyes: a gentle bob and sway that follow the feet, a lean
    // into strafes and turns of the view, a small tip up on a leap, a dip and tip on landing and a wider view while running. An item in the paws
    // bobs with the steps and trails the view a little. It only draws: aim, reach and the game state ignore it.
    // The numbers live in ActorTuning. Every effect fades in and out smoothly and stays small, so nobody gets seasick.
    public sealed class ViewSway
    {
        public struct Motion
        {
            public Vector3 velocity;   // The cat's velocity; the bob and the view use its horizontal part.
            public float yaw, pitch;   // The view angles this frame.
            public bool grounded, crouched;
            public bool steady;        // The cat moves on its own: not knocked down, getting up or turned by a cut.
        }

        // Look turns faster than this in one frame are cuts or teleports, not a turning head.
        const float CutAngle = 60f;
        const float SpringStep = 1f / 120f;
        const float SoftLanding = 1.2f;   // m/s of landing speed that the legs take without a dip.
        const float Rest = .0001f;

        float phase, weight, speed, yawSpeed, pitchSpeed, strafeLean, dip, dipSpeed, fallSpeed, lastYaw, lastPitch;
        float nod, nodSpeed, roll, rollSpeed, rollSide = 1f;
        bool primed, airborne;
        Vector3 itemShift, itemTurn;

        // Camera shift in the body's yaw frame: x to the right, y up, z forward.
        public Vector3 Offset { get; private set; }
        // Camera turn applied after the aim.
        public Quaternion Tilt { get; private set; } = Quaternion.identity;
        public float FieldOfView { get; private set; } = ActorTuning.PlayerFieldOfView;
        // Shift and turn of an item in the paws, in camera space.
        public Vector3 ItemOffset { get; private set; }
        public Quaternion ItemTilt { get; private set; } = Quaternion.identity;

        public void Reset()
        {
            phase = weight = speed = yawSpeed = pitchSpeed = strafeLean = dip = dipSpeed = fallSpeed = 0f;
            nod = nodSpeed = roll = rollSpeed = 0f;
            primed = airborne = false;
            itemShift = itemTurn = Vector3.zero;
            Offset = ItemOffset = Vector3.zero;
            Tilt = ItemTilt = Quaternion.identity;
            FieldOfView = ActorTuning.PlayerFieldOfView;
        }

        public void Step(in Motion motion, float dt)
        {
            if (dt <= 0f) return;
            dt = Mathf.Min(dt, .1f);
            bool steady = motion.steady;

            // How fast the view turns, in degrees per second.
            float yawStep = primed ? Mathf.DeltaAngle(lastYaw, motion.yaw) : 0f;
            float pitchStep = primed ? motion.pitch - lastPitch : 0f;
            lastYaw = motion.yaw;
            lastPitch = motion.pitch;
            primed = true;
            if (!steady || Mathf.Abs(yawStep) > CutAngle || Mathf.Abs(pitchStep) > CutAngle) yawStep = pitchStep = 0f;
            yawSpeed = Ease(yawSpeed, yawStep / dt, ActorTuning.LeanBlend, dt);
            pitchSpeed = Ease(pitchSpeed, pitchStep / dt, ActorTuning.LeanBlend, dt);

            var flat = ActorTuning.Horizontal(motion.velocity);
            float actual = steady ? Mathf.Clamp(flat.magnitude, 0f, ActorTuning.SprintSpeed) : 0f;
            speed = Ease(speed, actual, ActorTuning.BobBlend, dt);
            float run = Mathf.InverseLerp(ActorTuning.WalkSpeed, ActorTuning.SprintSpeed, speed);

            // One step is half a turn of the phase: the head dips at every footfall and sways once per stride.
            float stride = Mathf.Lerp(ActorTuning.BobStride, ActorTuning.BobSprintStride, run) * (motion.crouched ? .8f : 1f);
            phase = Mathf.Repeat(phase + speed * dt / stride * Mathf.PI, 2f * Mathf.PI);
            float intensity = steady && motion.grounded
                ? Mathf.Clamp01(speed / ActorTuning.WalkSpeed) * Mathf.Lerp(1f, ActorTuning.BobSprintBoost, run) *
                  (motion.crouched ? ActorTuning.BobCrouchShare : 1f)
                : 0f;
            weight = Ease(weight, intensity, ActorTuning.BobBlend, dt);
            if (intensity == 0f && weight < Rest) weight = 0f;
            if (actual == 0f && speed < Rest) speed = 0f;
            float sway = Mathf.Sin(phase);
            float footfall = (Mathf.Cos(2f * phase) - 1f) * .5f;   // From 0 down to -1 as a foot lands.

            var yawFrame = Quaternion.Euler(0, motion.yaw, 0);
            float sideways = Vector3.Dot(flat, yawFrame * Vector3.right);
            Land(motion, steady, sideways, dt);
            float forward = Vector3.Dot(flat, yawFrame * Vector3.forward);
            strafeLean = Ease(strafeLean, steady ? -sideways / ActorTuning.SprintSpeed * ActorTuning.StrafeLean : 0f,
                ActorTuning.LeanBlend, dt);
            float turnLean = Mathf.Clamp(-yawSpeed * ActorTuning.TurnLean, -ActorTuning.MaxTurnLean, ActorTuning.MaxTurnLean);

            Offset = new Vector3(sway * ActorTuning.BobSideways * weight, footfall * ActorTuning.BobHeight * weight - dip, 0f);
            Tilt = Quaternion.Euler(-footfall * ActorTuning.BobNod * weight + nod, 0f,
                sway * ActorTuning.BobRoll * weight + strafeLean + turnLean + roll);

            // A wider view while running: the speed is clamped to the sprint, so nothing past it widens it further.
            float wide = steady ? ActorTuning.SprintFieldOfView * Mathf.SmoothStep(0f, 1f,
                Mathf.InverseLerp(ActorTuning.WalkSpeed, ActorTuning.SprintSpeed, actual)) : 0f;
            float fov = ActorTuning.PlayerFieldOfView + wide;
            FieldOfView = Ease(FieldOfView, fov, ActorTuning.FieldOfViewBlend, dt);
            if (Mathf.Abs(FieldOfView - fov) < .01f) FieldOfView = fov;

            // The item in the paws bobs a little behind the head, trails the turning view and leans back from the walk.
            float itemWeight = weight * ActorTuning.ItemBob;
            var bob = new Vector3(Mathf.Sin(phase - .35f) * ActorTuning.BobSideways,
                (Mathf.Cos(2f * phase - .7f) - 1f) * .5f * ActorTuning.BobHeight, 0f) * itemWeight;
            float lagX = Mathf.Clamp(-yawSpeed * ActorTuning.ItemLag, -ActorTuning.MaxItemLag, ActorTuning.MaxItemLag);
            float lagY = Mathf.Clamp(pitchSpeed * ActorTuning.ItemLag, -ActorTuning.MaxItemLag, ActorTuning.MaxItemLag);
            var shift = steady
                ? new Vector3(lagX - sideways * ActorTuning.ItemMoveLag, lagY, -Mathf.Max(0f, forward) * ActorTuning.ItemMoveLag)
                : Vector3.zero;
            itemShift = Ease(itemShift, shift, ActorTuning.ItemBlend, dt);
            float turnX = Mathf.Clamp(-pitchSpeed * ActorTuning.ItemTurnLag, -ActorTuning.MaxItemTurnLag, ActorTuning.MaxItemTurnLag);
            float turnY = Mathf.Clamp(-yawSpeed * ActorTuning.ItemTurnLag, -ActorTuning.MaxItemTurnLag, ActorTuning.MaxItemTurnLag);
            var turn = steady ? new Vector3(turnX, turnY, -turnY * .6f) : Vector3.zero;
            itemTurn = Ease(itemTurn, turn, ActorTuning.ItemBlend, dt);
            ItemOffset = bob + itemShift;
            ItemTilt = Quaternion.Euler(itemTurn.x, itemTurn.y, itemTurn.z + sway * ActorTuning.BobRoll * 2f * itemWeight);
        }

        // A leap tips the view up a little. Landing pushes the head down and tips the view down and aside by the fall
        // speed; critically damped springs bring both back.
        void Land(in Motion motion, bool steady, float sideways, float dt)
        {
            if (!steady)
            {
                airborne = false;
                fallSpeed = 0f;
            }
            else if (!motion.grounded)
            {
                if (!airborne && motion.velocity.y > SoftLanding) nodSpeed -= Kick(ActorTuning.JumpNod, ActorTuning.NodSpring);
                airborne = true;
                fallSpeed = Mathf.Min(fallSpeed, motion.velocity.y);
            }
            else if (airborne)
            {
                airborne = false;
                // A step down a stair lands too softly to dip the head.
                float depth = Mathf.Min((-fallSpeed - SoftLanding) * ActorTuning.LandingDip, ActorTuning.MaxLandingDip);
                // A critically damped spring kicked at this speed peaks at the wished depth.
                if (depth > 0f) dipSpeed += Kick(depth, ActorTuning.LandingSpring);
                float tip = Mathf.Min((-fallSpeed - SoftLanding) * ActorTuning.LandingNod, ActorTuning.MaxLandingNod);
                if (tip > 0f)
                {
                    nodSpeed += Kick(tip, ActorTuning.NodSpring);
                    // The head rolls towards a sideways move, otherwise to alternate sides.
                    rollSide = Mathf.Abs(sideways) > .3f ? -Mathf.Sign(sideways) : -rollSide;
                    rollSpeed += Kick(tip * ActorTuning.LandingRoll * rollSide, ActorTuning.NodSpring);
                }
                fallSpeed = 0f;
            }
            Spring(ref dip, ref dipSpeed, ActorTuning.LandingSpring, .0001f, dt);
            Spring(ref nod, ref nodSpeed, ActorTuning.NodSpring, .001f, dt);
            Spring(ref roll, ref rollSpeed, ActorTuning.NodSpring, .001f, dt);
        }

        // The speed that makes a critically damped spring peak at `peak`.
        static float Kick(float peak, float omega) => peak * omega * 2.7182818f;

        static void Spring(ref float value, ref float speed, float omega, float rest, float dt)
        {
            for (float left = dt; left > 0f; left -= SpringStep)
            {
                float h = Mathf.Min(left, SpringStep);
                speed += (-omega * omega * value - 2f * omega * speed) * h;
                value += speed * h;
            }
            if (Mathf.Abs(value) < rest && Mathf.Abs(speed) < rest * 10f) value = speed = 0f;
        }

        // Frame-rate independent approach: `seconds` is the time constant.
        static float Ease(float current, float target, float seconds, float dt) =>
            Mathf.Lerp(current, target, 1f - Mathf.Exp(-dt / Mathf.Max(.001f, seconds)));

        static Vector3 Ease(Vector3 current, Vector3 target, float seconds, float dt) =>
            Vector3.Lerp(current, target, 1f - Mathf.Exp(-dt / Mathf.Max(.001f, seconds)));
    }
}
