using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace MeowDeep
{
    [DefaultExecutionOrder(30)]
    public sealed class ActorStage : MonoBehaviour
    {
        static ActorStage instance;
        readonly Dictionary<string, ActorView> bodies = new Dictionary<string, ActorView>();
        readonly List<string> removed = new List<string>();
        readonly List<PilotInput> unconfirmed = new List<PilotInput>();
        readonly CrewMember predicted = new CrewMember();
        readonly ViewSway sway = new ViewSway();
        WorldMap map;
        Camera playerCamera;
        CrewMember lastSnapshot;
        int sequence, acknowledged = -1, spectator = -1, hostEpoch, sceneEpoch;
        const float WardrobeTurnSpeed = 540f; // Degrees per second.
        float yaw, pitch, pressStarted = -1f, chargeStarted = -1f, toss, wardrobeTurn;
        bool wardrobeTurning;
        Quaternion impactLook;
        bool initializedLook, jump, use, useItem, drop, reachLeft, reachRight;
        public static bool DirectorActive { get; set; }
        public static Camera PlayerCamera => instance ? instance.playerCamera : null;
        // The throw charge in [0, 1] while the drop key is held long enough with an item in the paws, otherwise -1.
        // It grows only as far as the local cat's stamina pays for.
        public static float TossCharge => instance && instance.chargeStarted >= 0 ? instance.Charge() : -1f;

        public static bool TryGetPresentation(string id, out Vector3 feet)
        {
            feet = default;
            if (!instance || !instance.bodies.TryGetValue(id, out var body) || !body) return false;
            feet = body.DrawnPose.feet;
            return true;
        }

        internal static Vector3 DrawCarried(Transform item, CrewMember carrier, Quaternion tilt)
        {
            var pose = instance && instance.bodies.TryGetValue(carrier.id, out var body) && body
                ? body.DrawnPose : ActorPose.Of(carrier);
            var look = Quaternion.Euler(pose.pitch, pose.yaw, 0);
            item.SetPositionAndRotation(pose.Face(pose.yaw) + look * new Vector3(.21f, -.24f, .52f),
                Quaternion.Euler(0, pose.yaw, 0) * tilt);
            return pose.Eye;
        }

        // Draws an item in the local cat's paws at `local` in view space, with the bob and sway of the walk.
        internal static void HoldInView(Transform item, Vector3 local, Quaternion tilt)
        {
            var camera = PlayerCamera;
            if (!camera) return;
            var view = camera.transform;
            item.SetPositionAndRotation(view.TransformPoint(local + instance.sway.ItemOffset),
                view.rotation * instance.sway.ItemTilt * tilt);
        }

        float Charge()
        {
            float charge = Mathf.Clamp01((Time.time - chargeStarted) / ActorTuning.TossChargeTime);
            var session = Expedition.I;
            var actor = session ? session.State.Find(session.LocalId) : null;
            return actor == null ? charge : ActorTuning.AffordableToss(charge, actor.stamina, actor.held == 4);
        }

        // The paw buttons that the local cat sent with its last input.
        internal static bool Reaching(bool left) => instance && (left ? instance.reachLeft : instance.reachRight);

        // Turns the local view, for example after the wardrobe moves the cat.
        internal static void Face(float newYaw, float newPitch = 0)
        {
            if (!instance) return;
            instance.yaw = Mathf.Repeat(newYaw, 360f);
            instance.pitch = newPitch;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Open()
        {
            if (instance) return;
            var root = new GameObject("Участники экспедиции");
            DontDestroyOnLoad(root);
            instance = root.AddComponent<ActorStage>();
        }

        void Awake()
        {
            instance = this;
            SceneManager.activeSceneChanged += ChangedScene;
        }

        void OnDestroy()
        {
            SceneManager.activeSceneChanged -= ChangedScene;
            if (instance == this) instance = null;
        }

        void ChangedScene(Scene previous, Scene next)
        {
            bodies.Clear();
            unconfirmed.Clear();
            lastSnapshot = null;
            map = null;
            acknowledged = -1;
            spectator = -1;
            playerCamera = null;
            initializedLook = false;
            ClearActions();
            sway.Reset();
            DirectorActive = false;
        }

        void ClearActions()
        {
            jump = use = useItem = drop = reachLeft = reachRight = false;
            pressStarted = chargeStarted = -1f;
            toss = 0;
            CrewMotion.SelectedEmote = 0;
        }

        internal static ActorView Body(CrewMember member)
        {
            if (!instance || !WorldMap.Current) return null;
            if (instance.bodies.TryGetValue(member.id, out var view) && view) return view;
            var go = new GameObject(member.name ?? "Путешественник") { layer = LayerMask.NameToLayer("Crew") };
            go.transform.SetParent(WorldMap.Current.transform, false);
            go.transform.position = member.position;
            view = go.AddComponent<ActorView>();
            view.Bind(member);
            instance.bodies[member.id] = view;
            return view;
        }

        void SetupMap(WorldMap world)
        {
            map = world;
            playerCamera = Camera.main;
            if (!playerCamera)
            {
                var cameraObject = new GameObject("Взгляд", typeof(Camera));
                cameraObject.tag = "MainCamera";
                cameraObject.transform.SetParent(map.transform, false);
                playerCamera = cameraObject.GetComponent<Camera>();
            }
            if (!FindFirstObjectByType<AudioListener>()) playerCamera.gameObject.AddComponent<AudioListener>();
            playerCamera.nearClipPlane = .035f;
            playerCamera.fieldOfView = ActorTuning.PlayerFieldOfView;
            EncounterDirector.For(map);
            if (map.floor is >= 1 and <= 5)
            {
                var dust = Resources.Load<GameObject>("Dungeon Dust");
                Instantiate(dust, playerCamera.transform, false);
            }
            // Every map has loose items: artifacts and souls on the floors, the test cube in the lobby.
            var items = new GameObject("Свободные предметы");
            items.transform.SetParent(map.transform, false);
            items.AddComponent<LooseItems>();
        }

        bool GetActor(out Expedition session, out CrewMember actor)
        {
            session = Expedition.I;
            actor = null;
            var world = WorldMap.Current;
            if (!session || !world || session.State == null || session.State.scene != world.gameObject.scene.name) return false;
            if (world != map) SetupMap(world);
            actor = session.State.Find(session.LocalId);
            return actor != null;
        }

        void Update()
        {
            if (!GetActor(out var session, out var actor)) return;
            if (!initializedLook)
            {
                yaw = actor.yaw;
                pitch = actor.pitch;
                impactLook = CrewMotion.Look(actor);
                initializedLook = true;
            }
            if (GameScreen.BlocksInput || DirectorActive || session.State.transitioning || !RadioLink.CanAdvance)
            {
                ClearActions();
                return;
            }
            if (actor.hp <= 0)
            {
                pressStarted = chargeStarted = -1f;
                if (!session.IsSolo && (Mouse.current?.leftButton.wasPressedThisFrame == true || CrewControls.Pressed("jump")))
                    spectator++;
                return;
            }
            if (!actor.CanAct)
            {
                yaw = actor.yaw;
                pitch = actor.pitch;
                ClearActions();
                return;
            }
            var mouse = Mouse.current;
            if (mouse != null)
            {
                Vector2 delta = mouse.delta.ReadValue() * (.10f * GameSettings.Data.sensitivity);
                yaw = Mathf.Repeat(yaw + delta.x, 360f);
                pitch = Mathf.Clamp(pitch - delta.y, -ActorTuning.MaxPitch, ActorTuning.MaxPitch);
            }
            jump |= CrewControls.Pressed("jump");
            use |= CrewControls.Pressed("interact");
            useItem |= LootKinds.Parse(LootKinds.InPaws(actor), out var kind, out _) &&
                (kind is LootKinds.Potion or LootKinds.Club) && CrewControls.Pressed("reachLeft");
            bool holding = !LootKinds.PawsEmpty(actor);
            // Q with something in the paws: a tap drops it; held past TossHoldDelay it charges a throw,
            // and releasing the key throws.
            if (CrewControls.Pressed("drop"))
            {
                if (holding) pressStarted = Time.time;
                else drop = true;
            }
            if (pressStarted >= 0)
            {
                if (!holding)
                    pressStarted = chargeStarted = -1f;
                else
                {
                    if (chargeStarted < 0 && Time.time - pressStarted >= ActorTuning.TossHoldDelay)
                        chargeStarted = pressStarted + ActorTuning.TossHoldDelay;
                    if (!CrewControls.Held("drop"))
                    {
                        if (chargeStarted >= 0) toss = Mathf.Max(.01f, TossCharge);
                        else drop = true;
                        pressStarted = chargeStarted = -1f;
                    }
                }
            }
        }

        void CheckGeneration(WorldState world, CrewMember actor)
        {
            if (hostEpoch == world.hostEpoch && sceneEpoch == world.sceneEpoch) return;
            hostEpoch = world.hostEpoch;
            sceneEpoch = world.sceneEpoch;
            unconfirmed.Clear();
            lastSnapshot = null;
            acknowledged = -1;
            yaw = actor.yaw;
            pitch = actor.pitch;
            impactLook = CrewMotion.Look(actor);
            foreach (var body in bodies.Values) if (body) body.Presentation.Reset();
            ClearActions();
            sway.Reset();
        }

        void FixedUpdate()
        {
            if (!GetActor(out var session, out var actor) || !initializedLook || session.State.transitioning) return;
            CheckGeneration(session.State, actor);
            if (session.IsHost && RadioLink.CanAdvance)
                foreach (var member in session.State.crew)
                    if (member.CanAct) Body(member).Presentation.BeforeStep(member);
            sequence = Mathf.Max(sequence, actor.lastInput);
            if (!actor.CanAct || !RadioLink.CanAdvance)
            {
                unconfirmed.Clear();
                acknowledged = -1;
                ClearActions();
                yaw = actor.yaw;
                pitch = actor.pitch;
                return;
            }
            var input = new PilotInput { sequence = ++sequence, yaw = yaw, pitch = pitch, voice = VoiceEar.NoiseLevel };
            reachLeft = reachRight = false;
            // Keep the shop counter on the same eye line while the catalog captures input.
            if (GameScreen.ShopOpen) input.crouch = actor.crouched;
            if (!GameScreen.BlocksInput && !DirectorActive)
            {
                input.move = new Vector2(Axis("right", "left"), Axis("forward", "back"));
                input.sprint = CrewControls.Held("sprint");
                input.crouch = CrewControls.Held("crouch");
                input.reachLeft = reachLeft = CrewControls.Held("reachLeft");
                input.reachRight = reachRight = CrewControls.Held("reachRight");
                input.jump = jump;
                input.interact = use;
                input.useItem = useItem;
                input.drop = drop;
                input.toss = toss;
                input.emote = CrewMotion.SelectedEmote;
                CrewMotion.SelectedEmote = 0;
            }
            jump = use = useItem = drop = false;
            toss = 0;
            session.Submit(input);
            if (session.IsHost) return;
            // The host acknowledges a sequence in each snapshot. Reapply only newer inputs.
            var presentation = Body(actor).Presentation;
            if (!ReferenceEquals(lastSnapshot, actor) || acknowledged != actor.lastInput)
            {
                var oldFeet = predicted.position;
                bool wasPredicting = acknowledged >= 0 && predicted.id == actor.id;
                Restore(actor);
                acknowledged = actor.lastInput;
                lastSnapshot = actor;
                unconfirmed.RemoveAll(p => p.sequence <= acknowledged);
                foreach (var pending in unconfirmed) Predict(pending);
                if (wasPredicting) presentation.Reconcile(oldFeet - predicted.position);
            }
            presentation.BeforeStep(predicted);
            if (unconfirmed.Count == 64) unconfirmed.RemoveAt(0);
            unconfirmed.Add(input);
            Predict(input);
        }

        // The same step the host runs, including the pull of a gripping paw, so the cat stops at the tether.
        void Predict(PilotInput step)
        {
            var feet = predicted.position;
            CrewMotion.Step(predicted, step, Time.fixedDeltaTime);
            var body = Body(predicted);
            if (body && body.Arms) body.Arms.Tether(predicted, feet, Time.fixedDeltaTime);
        }

        static int Axis(string positive, string negative)
            => (CrewControls.Held(positive) ? 1 : 0) - (CrewControls.Held(negative) ? 1 : 0);

        void Restore(CrewMember source)
        {
            predicted.id = source.id;
            predicted.name = source.name;
            predicted.index = source.index;
            predicted.color = source.color;
            predicted.held = source.held;
            // The quick slots decide whether the paws are empty, so the own paws hide while holding an item.
            predicted.selectedSlot = source.selectedSlot;
            predicted.quickSlots = source.quickSlots;
            predicted.emote = source.emote;
            predicted.hp = source.hp;
            predicted.position = source.position;
            predicted.velocity = source.velocity;
            predicted.yaw = source.yaw;
            predicted.pitch = source.pitch;
            predicted.stamina = source.stamina;
            predicted.flash = source.flash;
            predicted.hurt = source.hurt;
            predicted.knockback = source.knockback;
            predicted.emoteTime = source.emoteTime;
            predicted.crouched = source.crouched;
            predicted.grounded = source.grounded;
            predicted.sprinting = source.sprinting;
            predicted.exhausted = source.exhausted;
            predicted.height = source.height;
            predicted.crouchHold = source.crouchHold;
            predicted.noiseTravel = source.noiseTravel;
            predicted.leftArm = source.leftArm;
            predicted.rightArm = source.rightArm;
        }

        void LateUpdate()
        {
            if (!GetActor(out var session, out var local)) return;
            CheckGeneration(session.State, local);
            var party = session.State.crew;
            bool running = RadioLink.CanAdvance && !session.State.transitioning;
            bool usePrediction = !session.IsHost && running && local.CanAct && acknowledged >= 0 &&
                hostEpoch == session.State.hostEpoch && predicted.id == local.id;
            bool firstPerson = local.hp > 0;
            if (firstPerson) spectator = -1;
            else if (spectator < 0 && !local.participated && local.reaction == CrewReaction.Normal) spectator = 0;
            CrewMember watching = firstPerson || spectator < 0 ? local : Spectate(party) ?? local;
            bool wardrobe = GameScreen.WardrobeOpen && !DirectorActive && firstPerson && local.CanAct;
            // In the wardrobe the own cat turns round to face the camera, which stands on the room side.
            // Only the drawn body turns: the cat keeps facing the wardrobe, so choosing a coat still works.
            if (wardrobe)
            {
                float turnTo = WardrobeFacing(local).eulerAngles.y;
                if (!wardrobeTurning) wardrobeTurn = local.yaw;
                wardrobeTurning = true;
                wardrobeTurn = Mathf.MoveTowardsAngle(wardrobeTurn, turnTo, WardrobeTurnSpeed * Time.deltaTime);
            }
            else wardrobeTurning = false;
            foreach (var member in party)
            {
                var body = Body(member);
                if (!body) continue;
                var displayed = member;
                if (member == local && usePrediction) displayed = predicted;
                ActorPose? pose = null;
                if (running && displayed.CanAct)
                {
                    if (session.IsHost || member == local && usePrediction)
                        pose = body.Presentation.Local(displayed);
                    else if (member != local)
                        pose = body.Presentation.Remote(displayed);
                }
                body.Present(displayed, !DirectorActive && firstPerson && member == local && !wardrobe,
                    session.IsHost && RadioLink.CanAdvance, wardrobe && member == local ? wardrobeTurn : (float?)null, pose);
            }
            // Paws can hold partners, so draw them once every body stands in its final place.
            foreach (var member in party)
            {
                if (!bodies.TryGetValue(member.id, out var body) || !body) continue;
                bool own = member == local && local.CanAct && !DirectorActive;
                var displayed = member == local && usePrediction ? predicted : member;
                // The own paws use the arm states from the snapshot and the current mouse angles.
                if (displayed != member) { predicted.leftArm = member.leftArm; predicted.rightArm = member.rightArm; }
                body.PresentArms(displayed, own, own ? yaw : member.yaw, own ? pitch : member.pitch);
            }
            removed.Clear();
            foreach (var pair in bodies)
                if (session.State.Find(pair.Key) == null) removed.Add(pair.Key);
            foreach (var id in removed)
            {
                if (bodies[id]) Destroy(bodies[id].gameObject);
                bodies.Remove(id);
            }
            if (!playerCamera || DirectorActive)
            {
                // The free camera owns the lens, including its angle.
                sway.Reset();
                return;
            }
            bodies.TryGetValue(watching.id, out var bodyView);
            if (wardrobe && bodyView || !firstPerson)
            {
                sway.Reset();
                playerCamera.fieldOfView = sway.FieldOfView;
            }
            if (wardrobe && bodyView)
            {
                WardrobeView(local, bodyView);
                return;
            }
            if (!firstPerson)
            {
                if (session.IsSolo && session.State.defeatRemaining == 0) return;
                Vector3 center = (bodyView ? bodyView.DrawnCenter : CrewMotion.Eyes(watching)) + Vector3.up * .12f;
                var offset = Quaternion.Euler(0, bodyView ? bodyView.DrawnPose.yaw : watching.yaw, 0) * new Vector3(0, .80f, -1.55f) * ActorTuning.CatScale;
                float distance = offset.magnitude;
                if (Physics.SphereCast(center, .10f, offset / distance, out var wall, distance,
                    Physics.DefaultRaycastLayers & ~LayerMask.GetMask("Crew"), QueryTriggerInteraction.Ignore))
                    offset = offset.normalized * Mathf.Max(.02f, wall.distance - .05f);
                playerCamera.transform.SetPositionAndRotation(center + offset, Quaternion.LookRotation(-offset, Vector3.up));
                return;
            }

            var target = usePrediction ? predicted : local;
            float recovery = local.reaction == CrewReaction.GetUp
                ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.45f, 1f, local.reactionTime / local.reactionDuration)) : 0f;
            if (local.CanAct) impactLook = Quaternion.Euler(pitch, yaw, 0);
            var aim = Quaternion.Slerp(impactLook, CrewMotion.Look(local), recovery);
            float shake = Mathf.Min(local.hurt, .26f);
            Vector3 recoil = aim * new Vector3(Mathf.Sin(Time.time * 78f), Mathf.Sin(Time.time * 91f), 0) * (.09f * shake);
            // The paws strain while a throw charges: a fine tremor that grows with the charge.
            float strain = TossCharge;
            if (strain > 0)
            {
                float amount = strain * strain;
                float t = Time.time * 23f;
                recoil += aim * new Vector3(Mathf.PerlinNoise(t, .3f) - .5f, Mathf.PerlinNoise(.7f, t) - .5f, 0) *
                    (2f * ActorTuning.TossShake * amount);
                aim *= Quaternion.Euler((Mathf.PerlinNoise(t * .8f, 2.1f) - .5f) * .7f * amount, 0,
                    (Mathf.PerlinNoise(3.3f, t * .8f) - .5f) * .9f * amount);
            }
            Vector3 eye = bodyView ? bodyView.FirstPersonEye(target, recovery, yaw) : CrewMotion.Eyes(target);
            // The head bobs and sways with the walk and leans into turns; a run widens the view.
            sway.Step(new ViewSway.Motion
            {
                velocity = target.velocity, yaw = yaw, pitch = pitch,
                grounded = target.grounded, crouched = target.crouched, steady = local.CanAct
            }, Time.deltaTime);
            playerCamera.transform.SetPositionAndRotation(eye + recoil + Quaternion.Euler(0, yaw, 0) * sway.Offset,
                aim * sway.Tilt);
            playerCamera.fieldOfView = sway.FieldOfView;
        }

        // Second-person view of the local cat for the fur colour panel. The cat stands in the right
        // half of the screen; the panel takes the left half.
        void WardrobeView(CrewMember local, ActorView model)
        {
            Vector3 center = model.DrawnCenter + Vector3.up * .05f;
            Vector3 offset = WardrobeFacing(local) * new Vector3(0, .35f, 2.1f) * ActorTuning.CatScale;
            float distance = offset.magnitude;
            if (Physics.SphereCast(center, .10f, offset / distance, out var wall, distance,
                Physics.DefaultRaycastLayers & ~LayerMask.GetMask("Crew"), QueryTriggerInteraction.Ignore))
                offset = offset.normalized * Mathf.Max(.4f, wall.distance - .05f);
            Vector3 eye = center + offset;
            var toCat = Quaternion.LookRotation(center - eye, Vector3.up);
            // Aim to the left of the cat so that it appears on the right side of the frame.
            Vector3 focus = center - toCat * Vector3.right * (.42f * offset.magnitude);
            playerCamera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(focus - eye, Vector3.up));
        }

        // From the cat towards the wardrobe camera: towards the middle of the guild hall, away from the wardrobe.
        static Quaternion WardrobeFacing(CrewMember local)
        {
            var map = WorldMap.Current;
            return map && map.floor == 0 && map.color.sqrMagnitude > .01f
                ? Quaternion.LookRotation(Vector3.ProjectOnPlane(-map.color, Vector3.up).normalized)
                : Quaternion.Euler(0, local.yaw, 0);
        }

        CrewMember Spectate(CrewMember[] party)
        {
            int count = 0;
            foreach (var member in party) if (member.hp > 0) count++;
            if (count == 0) return null;
            int pick = spectator % count;
            foreach (var member in party)
                if (member.hp > 0 && pick-- == 0) return member;
            return null;
        }
    }
}
