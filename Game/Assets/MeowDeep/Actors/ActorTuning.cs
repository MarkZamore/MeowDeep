using UnityEngine;

namespace MeowDeep
{
    public static class ActorTuning
    {
        public const float WalkSpeed = 3.4f;             // m/s
        public const float SprintMultiplier = 1.7f;      // 5.8 m/s
        public const float CrouchMultiplier = .49f;      // 1.67 m/s, as before the slower walk.
        public const float HeavyMultiplier = .55f;
        public const float SprintSpeed = WalkSpeed * SprintMultiplier;
        // Inertia: the walk eases towards the wished velocity instead of starting and stopping dead. Each rate is
        // the share per second of the remaining change; a small constant rate finishes the last of it.
        public const float AccelerationSharpness = 10f;  // 90% of a new speed in about .23 s.
        public const float DecelerationSharpness = 7.5f; // 90% of a stop in about .31 s.
        public const float SettleAcceleration = 2f;      // m/s²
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
        // The feel of the own first-person camera, drawn by ViewSway. Kept small so that nobody gets seasick.
        public const float BobStride = 1.6f;             // Metres per step at a walk: the bob follows the feet,
        public const float BobSprintStride = 2.1f;       // with longer strides at a run.
        public const float BobHeight = .022f;            // Metres the head dips at each step of a walk,
        public const float BobSideways = .014f;          // sways from foot to foot,
        public const float BobRoll = .45f;               // and rolls with that sway, in degrees.
        public const float BobNod = .25f;                // Degrees the head nods at each step.
        // Metres per footfall at a ground speed: the camera bob dips and the footstep sounds at the same rate.
        public static float StepStride(float speed, bool crouched) =>
            Mathf.Lerp(BobStride, BobSprintStride, Mathf.InverseLerp(WalkSpeed, SprintSpeed, speed)) * (crouched ? .8f : 1f);
        public const float BobSprintBoost = 1.35f;       // A run bobs this much more than a walk,
        public const float BobCrouchShare = .7f;         // a crouching walk this share of it.
        public const float BobBlend = .12f;              // Seconds the bob takes to fade in or out.
        public const float StrafeLean = 1.4f;            // Degrees of roll at a full sideways run.
        public const float TurnLean = .0055f;            // Degrees of roll per degree per second of turning the view,
        public const float MaxTurnLean = 1.7f;           // never more than this.
        public const float LeanBlend = .14f;             // Seconds the leans take to follow.
        public const float LandingDip = .008f;           // Metres the head dips per m/s of landing speed,
        public const float MaxLandingDip = .05f;         // never more than this.
        public const float LandingSpring = 12f;          // 1/s: how fast the head comes back up.
        public const float JumpNod = 1.6f;               // Degrees the view tips up as the cat leaps.
        public const float LandingNod = .55f;            // Degrees the view tips down per m/s of landing speed,
        public const float MaxLandingNod = 3f;           // never more than this,
        public const float LandingRoll = .35f;           // and rolls aside by this share of the nod.
        public const float NodSpring = 9f;               // 1/s: how fast the view levels out again.
        public const float SprintFieldOfView = 9f;       // Extra degrees of view at full running speed.
        public const float FieldOfViewBlend = .3f;       // Seconds the view takes to widen or narrow.
        public const float ItemBob = 1.6f;               // An item in the paws bobs this many times as far as the head,
        public const float ItemLag = .00012f;            // trails the turning view by these metres per degree per second
        public const float MaxItemLag = .035f;           // up to this far,
        public const float ItemTurnLag = .02f;           // turns behind it by these degrees per degree per second
        public const float MaxItemTurnLag = 5f;          // up to this angle,
        public const float ItemMoveLag = .006f;          // and trails the walk by these metres per m/s.
        public const float ItemBlend = .09f;             // Seconds the item takes to catch up.
        public const float JumpHeight = .42f;
        internal const float ScratchPostJumpHeight = 1.12f, ScratchPostApproach = 1.85f;
        // The highest ledge a standing cat gets onto with a jump and the step offset: .64 m measured against a box,
        // less a margin. The crates and step crates on the floors keep every rise within it.
        public const float ClimbHeight = .6f;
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
        // The ordinary rat's pace. Each kind has its own in Enemy(kind); these stay the reference for the animations.
        public const float PatrolSpeed = 1.6f;
        public const float PursuitSpeed = 3f;
        public const float EnemyStride = 1.4f;          // Metres per footstep sound: about one a second on patrol, two in a chase.
        public const float ArrivalDistance = .24f;
        public const float SearchTime = 3.5f;
        public const float AttentionLoss = 1.35f;
        public const float AttackRange = .945f;
        public const float AttackWindup = .26f;
        public const float AttackDuration = .72f;
        // After a strike the enemy waits this long before the next one. A knocked-down cat is never bitten: the pause
        // starts again once it is back on its feet, so it always gets the chance to stand and run.
        public const float AttackCooldown = .5f;
        // The club: a swing reaches ClubReach metres ahead of the eyes, and an enemy within ClubAim degrees of the view
        // and that reach counts as hit even when the swing passes over a small body such as the mimic.
        public const float ClubStun = 2.5f, ClubRecovery = 3.5f, ClubSwing = .28f;
        public const float ClubReach = 2.4f, ClubRadius = .32f, ClubAim = 32f;
        public const float HitProtection = 1.25f;
        // A knocked-down cat is never bitten while it lies, and for this long after it stands up. It also gets up with
        // full stamina, so that it can always run from the enemy that threw it.
        public const float GetUpGrace = 2.5f;
        public const int BiteDamage = 25;
        public const float AlertSoundCooldown = 8f;     // Seconds before the same enemy plays its alarm sting again.
        public const float BiteForce = 1.2f;          // About 3.5 m of flight and a 0.6 m peak.
        public const float LungingBiteForce = 1.75f;  // A strike out of a chase: about 6.5 m and a 1.2 m peak.
        public const float HideMargin = .35f;
        // An enemy keeps to the rooms of its patrol: a chase or a noise that draws it further than its leash from every
        // patrol point is given up, and for EnemyCalmTime it walks back deaf to noise and blind beyond arm's length.
        public const float EnemyCalmTime = 4f;

        // How one kind of enemy moves and strikes. Each floor has one kind: the rat on the first, the blind rat in the
        // Library, the golem on the third, the mimic on the fourth and the rat king in the Barracks.
        public readonly struct EnemyProfile
        {
            public readonly float patrol, pursuit, investigate;    // m/s on patrol, in a chase, towards a noise.
            public readonly float range, windup, duration, cooldown; // Reach and timing of a strike, s.
            public readonly int damage;
            public readonly float force, lunge;                    // Knock-back of a strike, standing or out of a chase.
            public readonly float respite;                         // s the enemy stands after a strike that landed.
            public readonly float hearing, search, leash;          // Noise radius multiplier, s of searching, m.
            public readonly float burst, winded, windedSpeed;      // A short-winded chaser runs out after `burst` s.

            public EnemyProfile(float patrol, float pursuit, float investigate, float range, float windup, float duration,
                float cooldown, int damage, float force, float lunge, float respite, float hearing, float search,
                float leash, float burst = 0f, float winded = 0f, float windedSpeed = 0f)
            {
                this.patrol = patrol;
                this.pursuit = pursuit;
                this.investigate = investigate;
                this.range = range;
                this.windup = windup;
                this.duration = duration;
                this.cooldown = cooldown;
                this.damage = damage;
                this.force = force;
                this.lunge = lunge;
                this.respite = respite;
                this.hearing = hearing;
                this.search = search;
                this.leash = leash;
                this.burst = burst;
                this.winded = winded;
                this.windedSpeed = windedSpeed;
            }
        }

        // A walking cat (3.4 m/s) outpaces the rat, the blind rat and the golem; a running one (5.8 m/s) outpaces the
        // mimic too, but only while its stamina lasts, so a mimic is escaped by breaking its sight or while it pants.
        static readonly EnemyProfile rat = new EnemyProfile(1.7f, 3f, 2.6f, AttackRange, AttackWindup, AttackDuration,
            AttackCooldown, BiteDamage, BiteForce, LungingBiteForce, 1.4f, 1f, SearchTime, 9f);
        // Blind: it shuffles, hears far, and rushes at what it hears or bumps into.
        static readonly EnemyProfile blind = new EnemyProfile(1.4f, 3.3f, 3.3f, AttackRange, .3f, AttackDuration,
            .6f, BiteDamage, BiteForce, LungingBiteForce, 1.4f, 1.5f, 4.5f, 9f);
        // Golem: slow and heavy. Its swing is long, telegraphed and throws a cat far.
        static readonly EnemyProfile golem = new EnemyProfile(1.3f, 2.7f, 2.2f, 1.25f, .42f, 1f,
            1f, 34, 1.55f, 2f, 1.8f, 1.25f, 5f, 10f);
        // Mimic: small and quick. It bites lightly but often and runs a cat down unless it hides or the mimic tires.
        static readonly EnemyProfile mimic = new EnemyProfile(2.4f, 5f, 3.6f, .8f, .18f, .5f,
            .45f, 20, 1.1f, 1.35f, .7f, 1f, 3f, 12f, 6f, 2.5f, 2f);
        // Rat king: a little faster than the rat and harder hitting; its rats report a cat they touch.
        static readonly EnemyProfile king = new EnemyProfile(1.6f, 3.1f, 2.8f, 1f, .3f, .8f,
            .7f, 30, 1.35f, 1.85f, 1.4f, 1.1f, 4f, 10f);

        public static EnemyProfile Enemy(EnemyKind kind) => kind switch
        {
            EnemyKind.Blind => blind,
            EnemyKind.Golem => golem,
            EnemyKind.Mimic => mimic,
            EnemyKind.RatKing => king,
            _ => rat
        };

        // The longest reach of any enemy: presentation looks this far for a strike on show near a cat.
        public const float MaxAttackRange = 1.25f;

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
        // Doors. A paw on a leaf turns it with the mouse: forward pushes the gripped point away from the cat, back pulls
        // it closer, and a faster stroke swings the leaf faster. A released leaf keeps its momentum and slows down.
        public const float DoorMouseReach = .032f;      // Metres the gripped point travels per degree of mouse stroke.
        public const float DoorPawAcceleration = 900f;  // °/s² one paw can speed up or brake a leaf.
        public const float DoorPawSpeed = 260f;         // °/s: the fastest a paw swings a leaf.
        public const float DoorBodyMinSpeed = .9f;      // m/s of intended movement into the leaf.
        public const float DoorBodySpeed = 80f;         // °/s a cat can reach by walking into a leaf.
        public const float DoorBodyAcceleration = 360f; // °/s²: a body builds up the push while it stays in contact.
        public const float DoorFriction = 1.4f;         // 1/s: a free leaf loses this share of its speed per second.
        public const float DoorHingeDrag = 18f;         // °/s²: steady friction of the hinge, so a leaf comes to rest.
        public const float DoorBounce = .3f;            // Share of its speed a leaf keeps when it strikes its stop.
        public const float DoorLatchAngle = 4f;         // A slow leaf this close to the frame latches shut.
        public const float DoorLatchSpeed = 30f;        // °/s.
        // The hinge creaks while the leaf turns: silent below the first speed, full at the second, never loud.
        public const float DoorCreakQuiet = 6f;         // °/s
        public const float DoorCreakLoud = 160f;        // °/s
        public const float DoorCreakGain = .42f;
        public const float DoorCreakLowPitch = .6f;     // A slow turn: a low groan of the hinge.
        public const float DoorCreakHighPitch = .8f;    // The fastest swing still stays below the recording's own pitch.
        // A prop dragged by a paw scrapes along the floor: silent below the first speed, full at the second.
        public const float DragScrapeQuiet = .06f;      // m/s
        public const float DragScrapeLoud = 1.4f;       // m/s
        public const float DragScrapeGain = .45f;
        public const float PropFallSpeed = 1.5f;        // m/s: a slower crate or plank lands without a sound.
        public const float DoorVoiceSpeed = 140f;       // °/s: a spoken word swings the leaf open or shut.
        public const float EnemyDoorSpeed = 150f;       // °/s: an enemy shoves a leaf out of its path.
        public const float RatDoorSpeed = 90f;
        // An enemy that tries to walk on beside a door this long without getting anywhere shoves the leaf away and
        // walks through it, then collides with it again once it has left the doorway or after EnemyDoorPassTime.
        public const float EnemyDoorUnstuckTime = 3f;
        public const float EnemyDoorReach = 1.4f;       // Metres from the doorway or the leaf where an enemy counts as at the door.
        public const float EnemyDoorProgress = .6f;     // Metres an enemy must cover to count as getting anywhere.
        public const float EnemyDoorPassTime = 4f;
        // An enemy at a shut door with a cat close behind it often breaks the door: the leaf flies off its hinges.
        public const float DoorBreakChance = .6f;
        public const float DoorBreakRadius = 3.5f;      // Metres from the doorway to a cat on the far side.
        public const float DoorBreakRetry = 2.5f;       // Seconds before the same door rolls again.
        public const float DoorBreakSpeed = 9f;         // m/s of the flying leaf.
        public const float DoorBreakLift = 1.4f;
        public const float DoorMass = 28f;
        public const int DoorHitDamage = 15;
        public const float DoorHitForce = 1.7f;         // Above KnockdownThreshold: a struck cat goes down as a ragdoll.
        public const float DoorHitSpeed = 2.5f;         // m/s: a slower leaf no longer knocks anyone down.
        public const float DoorBreakShake = 1f;         // Camera shake right beside a breaking door.
        public const float DoorShakeRadius = 10f;       // The shake fades out at this distance.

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
        // The golem listens harder still once the way out is open.
        public static float HearingMultiplier(EnemyKind kind, bool exitOpen)
            => Enemy(kind).hearing * (kind == EnemyKind.Golem && exitOpen ? 1.25f : 1f);

        public static Color EnemyColor(EnemyKind kind) => kind switch
        {
            EnemyKind.Blind => new Color(.89f, .94f, .98f),
            EnemyKind.Golem => new Color(.38f, .62f, .42f),
            EnemyKind.Mimic => new Color(.91f, .45f, .23f),
            EnemyKind.RatKing => new Color(.60f, .12f, .23f),
            _ => Color.white
        };

        // The rats' snouts reach out past the body capsule (EnemyRadius), so a door leaf ahead stops the head and does
        // not swing into it, and a club may land on it. Centre in the enemy's own space (forward +Z) and radius, from the
        // authored standing poses with a little room for the stride. The golem's and the mimic's heads stay inside the
        // capsule and need none.
        public static bool EnemyHead(EnemyKind kind, out Vector3 centre, out float radius)
        {
            (centre, radius) = kind switch
            {
                EnemyKind.Possessed => (new Vector3(0f, 1.38f, .54f), .24f),
                EnemyKind.Blind => (new Vector3(0f, 1.14f, .88f), .26f),
                EnemyKind.RatKing => (new Vector3(.1f, 1.5f, .52f), .26f),
                _ => (Vector3.zero, 0f)
            };
            return radius > 0f;
        }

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

        // Eases the horizontal velocity towards the wished one: quickly at first, then settling softly, so the cat
        // neither starts nor stops dead. Starting and turning use the faster rate. It never overshoots.
        public static Vector3 Accelerate(Vector3 current, Vector3 wished, float dt)
        {
            if (dt <= 0f) return current;
            float sharpness = wished.sqrMagnitude > .0001f ? AccelerationSharpness : DecelerationSharpness;
            var eased = Vector3.Lerp(current, wished, 1f - Mathf.Exp(-sharpness * dt));
            return Vector3.MoveTowards(eased, wished, SettleAcceleration * dt);
        }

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
