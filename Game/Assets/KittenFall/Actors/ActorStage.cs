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
        WorldMap map;
        Camera playerCamera;
        CrewMember lastSnapshot;
        int sequence, acknowledged = -1, spectator = -1, hostEpoch;
        float yaw, pitch;
        Quaternion impactLook;
        bool initializedLook, jump, use, drop, reachLeft, reachRight;
        public static bool DirectorActive { get; set; }
        public static Camera PlayerCamera => instance ? instance.playerCamera : null;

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
            jump = use = drop = reachLeft = reachRight = false;
            DirectorActive = false;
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
            playerCamera.fieldOfView = 72;
            EncounterDirector.For(map);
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
                jump = use = drop = false;
                return;
            }
            if (actor.hp <= 0)
            {
                if (Mouse.current?.leftButton.wasPressedThisFrame == true || CrewControls.Pressed("jump")) spectator++;
                return;
            }
            if (!actor.CanAct)
            {
                yaw = actor.yaw;
                pitch = actor.pitch;
                jump = use = drop = false;
                CrewMotion.SelectedEmote = 0;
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
            drop |= CrewControls.Pressed("drop");
        }

        void FixedUpdate()
        {
            if (!GetActor(out var session, out var actor) || !initializedLook || session.State.transitioning) return;
            if (hostEpoch != session.State.hostEpoch)
            {
                hostEpoch = session.State.hostEpoch;
                unconfirmed.Clear();
                lastSnapshot = null;
                acknowledged = -1;
                yaw = actor.yaw;
                pitch = actor.pitch;
                impactLook = CrewMotion.Look(actor);
                jump = use = drop = false;
                CrewMotion.SelectedEmote = 0;
            }
            sequence = Mathf.Max(sequence, actor.lastInput);
            if (!actor.CanAct || !RadioLink.CanAdvance)
            {
                unconfirmed.Clear();
                acknowledged = -1;
                jump = use = drop = reachLeft = reachRight = false;
                yaw = actor.yaw;
                pitch = actor.pitch;
                CrewMotion.SelectedEmote = 0;
                return;
            }
            var input = new PilotInput { sequence = ++sequence, yaw = yaw, pitch = pitch };
            reachLeft = reachRight = false;
            if (!GameScreen.BlocksInput && !DirectorActive)
            {
                input.move = new Vector2(Axis("right", "left"), Axis("forward", "back"));
                input.sprint = CrewControls.Held("sprint");
                input.crouch = CrewControls.Held("crouch");
                input.reachLeft = reachLeft = CrewControls.Held("reachLeft");
                input.reachRight = reachRight = CrewControls.Held("reachRight");
                input.jump = jump;
                input.interact = use;
                input.drop = drop;
                input.emote = CrewMotion.SelectedEmote;
                CrewMotion.SelectedEmote = 0;
            }
            jump = use = drop = false;
            session.Submit(input);
            if (session.IsHost) return;
            // The host acknowledges a sequence in each snapshot. Reapply only newer inputs.
            if (!ReferenceEquals(lastSnapshot, actor) || acknowledged != actor.lastInput)
            {
                Restore(actor);
                acknowledged = actor.lastInput;
                lastSnapshot = actor;
                unconfirmed.RemoveAll(p => p.sequence <= acknowledged);
                foreach (var pending in unconfirmed) Predict(pending);
            }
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
            var party = session.State.crew;
            bool usePrediction = !session.IsHost && RadioLink.CanAdvance && local.CanAct && acknowledged >= 0 &&
                hostEpoch == session.State.hostEpoch && predicted.id == local.id;
            bool firstPerson = local.hp > 0;
            if (firstPerson) spectator = -1;
            else if (spectator < 0 && !local.participated && local.reaction == CrewReaction.Normal) spectator = 0;
            CrewMember watching = firstPerson || spectator < 0 ? local : Spectate(party) ?? local;
            bool wardrobe = GameScreen.WardrobeOpen && !DirectorActive && firstPerson && local.CanAct;
            foreach (var member in party)
            {
                var body = Body(member);
                if (!body) continue;
                var displayed = member;
                if (member == local && usePrediction) displayed = predicted;
                body.Present(displayed, !DirectorActive && firstPerson && member == local && !wardrobe,
                    session.IsHost && RadioLink.CanAdvance);
            }
            // Paws can hold partners, so draw them once every body stands in its final place.
            foreach (var member in party)
            {
                if (!bodies.TryGetValue(member.id, out var body) || !body) continue;
                bool own = member == local && local.CanAct && !DirectorActive;
                var displayed = member == local && !session.IsHost && predicted.id == local.id && local.CanAct && acknowledged >= 0
                    ? predicted : member;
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
            if (!playerCamera || DirectorActive) return;
            bodies.TryGetValue(watching.id, out var bodyView);
            if (wardrobe && bodyView)
            {
                WardrobeView(local, bodyView);
                return;
            }
            if (!firstPerson)
            {
                Vector3 center = (bodyView ? bodyView.BodyCenter : CrewMotion.Eyes(watching)) + Vector3.up * .12f;
                var offset = Quaternion.Euler(0, watching.yaw, 0) * new Vector3(0, .80f, -1.55f);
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
            Vector3 eye = bodyView ? bodyView.FirstPersonEye(target, recovery) : CrewMotion.Eyes(target);
            playerCamera.transform.SetPositionAndRotation(eye + recoil, aim);
        }

        // Second-person view of the local cat for the fur colour panel. The cat stands in the right
        // half of the screen; the panel takes the left half.
        void WardrobeView(CrewMember local, ActorView model)
        {
            Vector3 center = model.BodyCenter + Vector3.up * .05f;
            var facing = Quaternion.Euler(0, local.yaw, 0);
            Vector3 offset = facing * new Vector3(0, .35f, 2.1f);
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
