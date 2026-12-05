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
        bool watchedCutscene;
        int sequence, acknowledged = -1, spectator = -1, hostEpoch, sceneEpoch;
        float yaw, pitch, pressStarted = -1f, chargeStarted = -1f, toss, doorDrag, quake;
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

        internal static ArmFrame LocalAim(CrewMember actor) => instance && instance.initializedLook
            ? ArmFrame.Of(actor, instance.yaw, instance.pitch) : ArmFrame.Of(actor);

        // A paw of the local cat holds a door leaf, so the mouse stroke forward and back turns the leaf, not the view.
        public static bool DraggingDoor { get; private set; }

        // Shakes the own view, strongest beside the source and gone at ActorTuning.DoorShakeRadius.
        internal static void Shake(Vector3 source, float strength)
        {
            if (!instance) return;
            var camera = instance.playerCamera;
            float distance = camera ? Vector3.Distance(camera.transform.position, source) : 0f;
            float amount = strength * Mathf.Clamp01(1f - distance / ActorTuning.DoorShakeRadius);
            instance.quake = Mathf.Clamp01(Mathf.Max(instance.quake, amount));
        }

        // Turns the local view, for example when a test or a cut places the cat.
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
            quake = 0f;
            DirectorActive = false;
        }

        void ClearActions()
        {
            jump = use = useItem = drop = reachLeft = reachRight = false;
            pressStarted = chargeStarted = -1f;
            toss = 0;
            DraggingDoor = false;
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
            // The wardrobe panel frees the cursor to pick a coat: the cat still walks, the mouse turns the view only
            // while the right button is held, and the buttons press the panel, not the paws.
            bool wardrobe = GameScreen.WardrobeOpen;
            DraggingDoor = !actor.noclip && !wardrobe && HoldsDoor(actor);
            var mouse = Mouse.current;
            if (mouse != null && (!wardrobe || GameScreen.LookingAround))
            {
                Vector2 delta = mouse.delta.ReadValue() * (.10f * GameSettings.Data.sensitivity);
                // A paw on a door locks the view: the mouse only pushes and pulls the leaf.
                if (DraggingDoor) doorDrag = DoorRules.AddDrag(doorDrag, delta.y);
                else
                {
                    yaw = Mathf.Repeat(yaw + delta.x, 360f);
                    pitch = Mathf.Clamp(pitch - delta.y, -ActorTuning.MaxPitch, ActorTuning.MaxPitch);
                }
            }
            if (actor.noclip) { ClearActions(); return; }
            jump |= CrewControls.Pressed("jump");
            use |= CrewControls.Pressed("interact");
            useItem |= !wardrobe && LootKinds.Parse(LootKinds.InPaws(actor), out var kind, out _) &&
                (kind is LootKinds.Potion or LootKinds.Club) && CrewControls.Pressed("reachLeft");
            if (session.State.phase == "Lobby")
            {
                pressStarted = chargeStarted = -1f;
                return;
            }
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

        // A held paw button whose paw grips a door leaf, as the host reported, or has just reached one locally.
        bool HoldsDoor(CrewMember actor)
        {
            if (!LootKinds.PawsEmpty(actor)) return false;
            bodies.TryGetValue(actor.id, out var body);
            var arms = body ? body.Arms : null;
            for (int side = 0; side < 2; side++)
            {
                bool left = side == 0;
                if (!CrewControls.Held(left ? "reachLeft" : "reachRight")) continue;
                var arm = left ? actor.leftArm : actor.rightArm;
                if (arm.grip == ArmGrip.Surface && arm.target == 0 && FloorDoor.LeafAt(arm.hand)) return true;
                if (arms && arms.TouchesDoor(left)) return true;
            }
            return false;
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
            if (FloorCutscene.Playing(session.State))
            {
                ClearActions();
                return;
            }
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
            var input = new PilotInput { sequence = ++sequence, yaw = yaw, pitch = pitch, voice = VoiceEar.NoiseLevel, doorDrag = doorDrag };
            reachLeft = reachRight = false;
            // Keep the shop counter on the same eye line while the catalog captures input.
            if (GameScreen.ShopOpen) input.crouch = actor.crouched;
            if (!GameScreen.BlocksInput && !DirectorActive)
            {
                input.move = new Vector2(Axis("right", "left"), Axis("forward", "back"));
                input.sprint = CrewControls.Held("sprint");
                if (actor.noclip) input.flyVertical = Axis("jump", "crouch");
                input.crouch = CrewControls.Held("crouch");
                bool paws = !actor.noclip && !GameScreen.WardrobeOpen;
                input.reachLeft = reachLeft = paws && CrewControls.Held("reachLeft");
                input.reachRight = reachRight = paws && CrewControls.Held("reachRight");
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
            bool watchingCutscene = FloorCutscene.Playing(session.State);
            if (watchingCutscene != watchedCutscene)
            {
                watchedCutscene = watchingCutscene;
                unconfirmed.Clear();
                lastSnapshot = null;
                acknowledged = -1;
                ClearActions();
                sway.Reset();
                foreach (var view in bodies.Values)
                    if (view) view.Presentation.Reset();
                if (!watchingCutscene && session.State.floor == 5 && session.State.cutscenePhase == FloorCutscenePhase.Seen &&
                    session.State.cutsceneWitness == local.id) Face(local.yaw, local.pitch);
            }
            bool running = RadioLink.CanAdvance && !session.State.transitioning && !watchingCutscene;
            bool usePrediction = !session.IsHost && running && local.CanAct && acknowledged >= 0 &&
                hostEpoch == session.State.hostEpoch && predicted.id == local.id;
            bool firstPerson = local.hp > 0;
            if (firstPerson) spectator = -1;
            else if (spectator < 0 && !local.participated && local.reaction == CrewReaction.Normal) spectator = 0;
            CrewMember watching = firstPerson || spectator < 0 ? local : Spectate(party) ?? local;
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
                body.Present(displayed, !DirectorActive && firstPerson && member == local,
                    session.IsHost && RadioLink.CanAdvance, null, pose);
                body.PauseRagdoll(watchingCutscene);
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
            if (!firstPerson)
            {
                sway.Reset();
                quake = 0f;
                playerCamera.fieldOfView = sway.FieldOfView;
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
            // A breaking door shakes the view: a quick jolt that fades within a second.
            if (quake > 0f)
            {
                float jolt = quake * quake;
                float t = Time.time * 31f;
                recoil += aim * new Vector3(Mathf.PerlinNoise(t, 5.1f) - .5f, Mathf.PerlinNoise(8.3f, t) - .5f, 0) * (.16f * jolt);
                aim *= Quaternion.Euler((Mathf.PerlinNoise(t, 1.7f) - .5f) * 7f * jolt, (Mathf.PerlinNoise(2.9f, t) - .5f) * 5f * jolt,
                    (Mathf.PerlinNoise(t * .9f, 4.4f) - .5f) * 6f * jolt);
                quake = Mathf.Max(0f, quake - Time.deltaTime * 1.1f);
            }
            Vector3 eye = bodyView ? bodyView.FirstPersonEye(target, recovery, yaw) : CrewMotion.Eyes(target);
            // The head bobs and sways with the walk and leans into turns; a run widens the view.
            sway.Step(new ViewSway.Motion
            {
                velocity = target.velocity, yaw = yaw, pitch = pitch,
                grounded = target.grounded, crouched = target.crouched, steady = local.CanAct
            }, Time.deltaTime);
            // Without the head bob the sway still runs: the footsteps keep its rhythm and the item in the paws its swing.
            bool bob = GameSettings.Data.cameraSway;
            playerCamera.transform.SetPositionAndRotation(eye + recoil + (bob ? Quaternion.Euler(0, yaw, 0) * sway.Offset : Vector3.zero),
                bob ? aim * sway.Tilt : aim);
            playerCamera.fieldOfView = sway.FieldOfView;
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
