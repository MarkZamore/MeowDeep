using UnityEngine;

namespace MeowDeep
{
    public static class ActorTuning
    {
        public const float WalkSpeed = 3.7f;
        public const float SprintMultiplier = 1.65f;
        public const float CrouchMultiplier = .45f;
        public const float HeavyMultiplier = .55f;
        public const float Acceleration = 46f;
        public const float Deceleration = 42f;
        public const float StaminaCapacity = 4f;
        public const float StaminaRecovery = .45f;
        public const float CapsuleRadius = .25f;
        public const float StandingHeight = 1.55f;
        public const float CrouchHeight = .85f;
        public const float CrouchHold = .28f;
        public const float CrouchDownTime = .11f;
        public const float CrouchUpTime = .15f;
        public const float StandingEye = 1.10f;
        public const float CrouchEye = .70f;
        public const float JumpHeight = .34f;
        public const float JumpTime = .55f;
        public const float Gravity = 8f * JumpHeight / (JumpTime * JumpTime);
        public const float BoostHeight = 1.9f;
        public const float BoostRange = .95f;
        public const float MaxPitch = 78f;
        public const float StepDistance = 1.65f;
        public const float WalkingNoise = 3f;
        public const float RunningNoise = 6f;
        public const float LandingNoise = 8f;
        public const float DropNoise = 9f;
        public const float BellNoise = 12f;

        public const float HitTime = .24f;
        public const float MaxHitTime = .42f;
        public const float FallTime = .16f;
        public const float KnockbackPerForce = 2f;
        public const float MaxKnockbackForce = 2f;
        public const float MaxKnockbackSpeed = 3f;
        public const float KnockbackLiftPerForce = 1.45f;
        public const float MaxKnockbackLift = 1.4f;
        public const float KnockbackDeceleration = 10f;
        public const float KnockdownThreshold = 1f;
        public const float DeathImpulse = 1.5f;
        public const float MaxRagdollSpeed = 4f;
        public const float RagdollTime = .55f;
        public const float RagdollLinearStability = .22f;
        public const float RagdollAngularStability = .8f;
        public const float RagdollStabilityTime = .24f;
        public const float RagdollOrientationThreshold = .44f;
        public const float GetUpTime = 1f;
        public const float GetUpBlend = .22f;
        public const float DefeatDelay = 2.3f;

        public const float EnemyRadius = .5f;
        public const float EnemyEye = 1.90f;
        public const float PatrolSpeed = 1.6f;
        public const float PursuitSpeed = 3f;
        public const float ArrivalDistance = .24f;
        public const float SearchTime = 3.5f;
        public const float SearchTurn = 78f;
        public const float AttentionLoss = 1.35f;
        public const float AttackRange = .90f;
        public const float AttackWindup = .26f;
        public const float AttackDuration = .72f;
        public const float HitProtection = 1.25f;
        public const int BiteDamage = 25;
        public const float BiteForce = .8f;
        public const float LungingBiteForce = 1.45f;
        public const float HideMargin = .35f;

        public const float BlindProximity = 2.2f;
        public static float HearingMultiplier(EnemyKind kind, bool exitOpen)
            => kind == EnemyKind.Golem && exitOpen ? 1.5f : 1f;

        public static Color EnemyColor(EnemyKind kind) => kind switch
        {
            EnemyKind.Blind => new Color(.89f, .94f, .98f),
            EnemyKind.Golem => new Color(.38f, .62f, .42f),
            EnemyKind.Mimic => new Color(.91f, .45f, .23f),
            EnemyKind.RatKing => new Color(.60f, .12f, .23f),
            _ => Color.white
        };

        // The king is broader through the shoulders. Its ears still clear the 3 m ceiling.
        public static Vector3 VisualScale(EnemyKind kind) => kind == EnemyKind.RatKing
            ? new Vector3(1.36f, 1.11f, 1.28f) : Vector3.one;

        public readonly struct Vision
        {
            public readonly float distance, angle, recognition, proximity;
            public Vision(float distance, float angle, float recognition, float proximity)
            {
                this.distance = distance;
                this.angle = angle;
                this.recognition = recognition;
                this.proximity = proximity;
            }
        }

        public static Vision Field(bool crouched, int visibleSamples, float distance)
        {
            float near = crouched ? 1.12f : 1.4f;
            if (distance <= near) return new Vision(near, 360f, crouched ? 1f : .55f, near);
            if (!crouched) return new Vision(6.8f, 106f, .9f, near);
            return visibleSamples == 3
                ? new Vision(4.76f, 84.8f, 2f, near)
                : new Vision(2.72f, 42.4f, 5f, near);
        }

        public static float Attention(float previous, bool seen, float delay, bool sheltered, float dt)
            => sheltered ? 0 : Mathf.Clamp01(previous + dt * (seen ? 1f / delay : -AttentionLoss));

        public static float EyeHeight(float height)
            => Mathf.Lerp(CrouchEye, StandingEye, Mathf.InverseLerp(CrouchHeight, StandingHeight, height));

        public static Vector3 Horizontal(Vector3 value) => new Vector3(value.x, 0, value.z);

        public static Vector3 Wish(Vector2 axes, float yaw)
        {
            Vector2 direction = Vector2.ClampMagnitude(axes, 1f);
            return Quaternion.Euler(0, yaw, 0) * new Vector3(direction.x, 0, direction.y);
        }

        public static bool Sprint(bool requested, bool moving, bool crouched, float dt, ref float reserve, ref bool exhausted)
        {
            if (!requested) exhausted = false;
            bool run = requested && moving && !crouched && !exhausted && reserve > 0;
            reserve = Mathf.Clamp(reserve + (run ? -1 : StaminaRecovery) * dt, 0, StaminaCapacity);
            if (run && reserve <= 0f) exhausted = true;
            return run;
        }

        public static bool BoostPossible(Vector3 origin, Vector3 helper, bool alive, bool crouched, bool grounded)
        {
            var difference = helper - origin;
            return alive && crouched && grounded && Mathf.Abs(difference.y) <= BoostRange
                && Horizontal(difference).sqrMagnitude <= BoostRange * BoostRange;
        }

        public static float JumpSpeed(bool boosted)
            => Mathf.Sqrt(2f * Gravity * (boosted ? BoostHeight : JumpHeight));
    }
}
