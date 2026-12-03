using UnityEngine;

namespace MeowDeep
{
    public static class ActorTuning
    {
        public const float WalkSpeed = 3.4f;             // m/s
        public const float SprintMultiplier = 1.7f;      // 5.8 m/s
        public const float CrouchMultiplier = .49f;      // 1.67 m/s, as before the slower walk.
        public const float HeavyMultiplier = .55f;
        public const float Acceleration = 46f;
        public const float Deceleration = 42f;
        // Stamina: seconds of sprinting. Sprinting, loads in the paws, jumps and throws spend it;
        // it recovers only while nothing spends it.
        public const float StaminaCapacity = 4f;
        public const float StaminaRecovery = .45f;
        public const float SprintCost = 1f;              // Per second of sprinting.
        public const float CarryPawCost = .2f;           // Per second for each paw that grips a loose prop,
        public const float CarryMassCost = .02f;         // plus this per second for every kilogram held.
        public const float CarryMinStamina = .5f;        // A paw drops its load at zero and grips again only from here.
        public const float JumpCost = .4f;               // A jump needs this much and spends it.
        public const float TossMinCost = .15f;           // A throw spends from the lightest
        public const float TossMaxCost = 1.2f;           // to the strongest charge,
        public const float TossHeavyCost = 1.5f;         // times this for the lead weight.
        // The cat model is drawn at this multiple of its authored size. Eye heights below follow it.
        public const float CatScale = 2f;
        public const float CapsuleRadius = .25f;
        public const float StandingHeight = 1.55f;
        public const float CrouchHeight = .85f;
        public const float CrouchHold = .28f;
        public const float CrouchDownTime = .11f;
        public const float CrouchUpTime = .15f;
        // Eye heights in metres match the player model's idle and crouching poses at CatScale.
        public const float StandingEye = 1.36f;
        public const float CrouchEye = .76f;
        // The first-person camera sits on the face: the eyes are this far ahead of the body's axis.
        // A crouching cat stretches its head forward.
        public const float FaceAhead = .43f;
        public const float CrouchFaceAhead = .68f;
        public const float RagdollEye = .34f * CatScale;
        public const float PlayerFieldOfView = 62f;
        public const float JumpHeight = .42f;
        public const float JumpTime = .64f;              // Gravity 8.2 m/s²: a little floatier than before.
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
        // From this force on a blow throws the cat as a ragdoll along a ballistic arc.
        public const float KnockdownThreshold = 1f;
        public const float LaunchSpeedPerForce = 3.6f;   // Horizontal m/s per unit of force.
        public const float LaunchLiftPerForce = 2.8f;    // Upward m/s per unit of force.
        public const float MaxLaunchSpeed = 7.2f;
        public const float MaxLaunchLift = 5.4f;
        public const float LaunchSpin = 6.5f;            // rad/s: the struck chest leads, the paws trail.
        public const float LaunchChestBoost = 1.18f;     // The point of impact moves faster than the limbs.
        public const float DownedPushShare = .6f;        // A cat already on the ground takes this share of a new launch.
        public const float DeathImpulse = 1.5f;
        public const float MaxRagdollSpeed = 12f;
        public const float RagdollTime = .55f;
        public const float RagdollLinearStability = .22f;
        public const float RagdollAngularStability = .8f;
        public const float RagdollStabilityTime = .24f;
        public const float RagdollOrientationThreshold = .44f;
        public const float StandSearchStep = .2f;        // Spacing of the spots tried around a cat pinned under furniture,
        public const float StandSearchNear = 1.6f;       // up to this distance,
        public const float StandSearchFarStep = .4f;     // then wider apart
        public const float StandSearchRadius = 4f;       // up to this distance.
        public const float RagdollRescueTime = 3.5f;     // A cat still unable to stand by then is lifted to the nearest free spot.
        public const float VoidRescueTime = .35f;        // Seconds with no ground below before a cat is brought back.
        public const float GetUpRoomWait = 1.5f;         // A finished get-up waits this long for headroom, then moves aside.
        public const float RescueSpeed = 3f;             // m/s: a body still flying faster is left to land first.
        public const float VoidDepth = 60f;              // Metres of empty space below that count as outside the level.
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
        public const float ClubStun = 2.5f, ClubRecovery = 3.5f, ClubSwing = .28f;
        public const float HitProtection = 1.25f;
        public const int BiteDamage = 25;
        public const float BiteForce = 1.2f;          // About 3.5 m of flight and a 0.6 m peak.
        public const float LungingBiteForce = 1.75f;  // A strike out of a chase: about 6.5 m and a 1.2 m peak.
        public const float HideMargin = .35f;

        // Items. A tap of the drop key drops the item; held past TossHoldDelay it charges a throw.
        public const float TossHoldDelay = .22f;
        public const float TossChargeTime = 1.1f;
        public const float TossFullStamina = 3f;      // Stamina for a full-strength throw; less caps the charge in proportion.
        public const float TossMinSpeed = 3.2f;
        public const float TossMaxSpeed = 12.5f;
        public const float TossMinLift = .7f;
        public const float TossMaxLift = 1.8f;
        public const float TossHeavyShare = .55f;     // The lead weight leaves the paws slower.
        public const float DropForward = .9f;
        public const float TossShake = .006f;         // Metres of camera tremor at full charge.
        public const float RebirthDelay = 1.8f;       // Solo: seconds between death and the incubator's return.
        public const float RebirthProtection = 2f;

        public static float TossSpeed(float charge, bool heavy)
            => Mathf.Lerp(TossMinSpeed, TossMaxSpeed, Mathf.Clamp01(charge)) * (heavy ? TossHeavyShare : 1f);

        // A stronger throw spends more stamina.
        public static float TossCost(float charge, bool heavy)
            => Mathf.Lerp(TossMinCost, TossMaxCost, Mathf.Clamp01(charge)) * (heavy ? TossHeavyCost : 1f);

        // The strongest charge the remaining stamina allows: a full throw needs TossFullStamina, half of it half the charge.
        public static float TossStrength(float stamina) => Mathf.Clamp01(stamina / TossFullStamina);

        // A tired cat throws only as hard as its stamina allows: weaker arms cap the charge, and the throw
        // never costs more than is left. With less than the lightest throw costs, it still drops the item
        // forward at the lowest charge.
        public static float AffordableToss(float charge, float stamina, bool heavy)
        {
            charge = Mathf.Min(Mathf.Clamp01(charge), TossStrength(stamina));
            if (TossCost(charge, heavy) <= stamina) return charge;
            float scale = heavy ? TossHeavyCost : 1f;
            return Mathf.Clamp01(Mathf.InverseLerp(TossMinCost * scale, TossMaxCost * scale, stamina));
        }

        // Stamina per second for loads in the paws: each paw on a loose prop and the mass of every held prop.
        public static float CarryCost(int paws, float mass) => paws <= 0 ? 0f : paws * CarryPawCost + Mathf.Max(0f, mass) * CarryMassCost;

        public static bool CanJump(float stamina) => stamina >= JumpCost;

        public static void Spend(ref float reserve, float amount) => reserve = Mathf.Clamp(reserve - amount, 0f, StaminaCapacity);

        public static Vector3 Launch(Vector3 direction, float force)
        {
            var horizontal = Horizontal(direction);
            if (horizontal.sqrMagnitude < .0001f || force < KnockdownThreshold) return Vector3.zero;
            return horizontal.normalized * Mathf.Min(force * LaunchSpeedPerForce, MaxLaunchSpeed) +
                Vector3.up * Mathf.Min(force * LaunchLiftPerForce, MaxLaunchLift);
        }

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

        public static float FaceDistance(float height)
            => Mathf.Lerp(CrouchFaceAhead, FaceAhead, Mathf.InverseLerp(CrouchHeight, StandingHeight, height));

        public static Vector3 Horizontal(Vector3 value) => new Vector3(value.x, 0, value.z);

        public static Vector3 Wish(Vector2 axes, float yaw)
        {
            Vector2 direction = Vector2.ClampMagnitude(axes, 1f);
            return Quaternion.Euler(0, yaw, 0) * new Vector3(direction.x, 0, direction.y);
        }

        public static bool Sprint(bool requested, bool moving, bool crouched, float dt, ref float reserve, ref bool exhausted)
            => Sprint(requested, moving, crouched, 0f, dt, ref reserve, ref exhausted);

        // `carry` is the stamina per second the paws spend on their loads. Nothing recovers while anything spends.
        public static bool Sprint(bool requested, bool moving, bool crouched, float carry, float dt, ref float reserve, ref bool exhausted)
        {
            if (!requested) exhausted = false;
            bool run = requested && moving && !crouched && !exhausted && reserve > 0;
            float spend = (run ? SprintCost : 0f) + Mathf.Max(0f, carry);
            reserve = Mathf.Clamp(reserve + (spend > 0f ? -spend : StaminaRecovery) * dt, 0, StaminaCapacity);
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
