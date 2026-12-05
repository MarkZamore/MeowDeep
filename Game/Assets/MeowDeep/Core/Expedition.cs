using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("MeowDeep.RunTests")]
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("MeowDeep.RunPlayTests")]
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("MeowDeep.Editor")]

namespace MeowDeep
{
    [DefaultExecutionOrder(100)]
    public sealed partial class Expedition : MonoBehaviour
    {
        public static Expedition I { get; private set; }
        public static event Action<string> PanelRequested;
        public WorldState State { get; private set; } = new WorldState();
        public string LocalId { get; private set; } = "";
        public bool IsHost { get; private set; }
        public bool IsSolo { get; private set; }
        public string Message { get; private set; } = "";
        public bool TestMode
        {
            get => State.test;
            set { if (State.phase == "Intro" || State.phase == "Menu") State.test = value; }
        }

        internal sealed class Controls
        {
            readonly Queue<PilotInput> actions = new Queue<PilotInput>();
            PilotInput motion;
            int lastAction;
            double received;
            public int Sequence => motion.sequence;

            public void Receive(PilotInput input, double now)
            {
                if (input.sequence > motion.sequence)
                {
                    motion = input;
                    received = now;
                }
                if (input.sequence <= lastAction || !input.HasAction)
                    return;
                // Actions arrive in order on a reliable channel. Motion can overtake them.
                lastAction = input.sequence;
                if (actions.Count < 50) actions.Enqueue(input);
            }

            public PilotInput Read(double now, CrewMember actor, out PilotInput action)
            {
                var input = now - received <= .35 ? motion : new PilotInput { yaw = actor.yaw, pitch = actor.pitch };
                action = actions.Count > 0 ? actions.Dequeue() : default;
                input.jump = action.jump;
                input.drop = action.drop;
                input.interact = action.interact;
                input.emote = action.emote;
                input.colorSelection = action.colorSelection;
                input.quickSlot = action.quickSlot;
                input.toss = action.toss;
                input.voiceCommand = action.voiceCommand;
                return input;
            }
        }

        readonly Dictionary<string, Controls> controls = new Dictionary<string, Controls>();
        bool active, directPreview, waitingForMap, returningToMenu, colorContact;
        string requestedScene;
        readonly Queue<int> quickSelections = new Queue<int>();
        int sentQuickSlot, sentQuickSequence;
        readonly Dictionary<string, (int coins, long revision)> departedWallets =
            new Dictionary<string, (int, long)>();
        const string ShopWaitingForHost = "Дождитесь, пока хост выберет сохранение.";
        int lastSnapshot = -1, localColor, localSequence, localShopOrder;
        double nextBroadcast;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            if (I == null) new GameObject("MeowDeep Session").AddComponent<Expedition>();
        }

        void Awake()
        {
            if (I != null && I != this) { Destroy(gameObject); return; }
            I = this;
            DontDestroyOnLoad(gameObject);
            SceneManager.sceneLoaded += SceneLoaded;
        }

        void OnDestroy()
        {
            if (I != this) return;
            SceneManager.sceneLoaded -= SceneLoaded;
            I = null;
            PanelRequested = null;
        }

        void StartHost(string id, string name, bool solo)
        {
            ResetSession(State.test);
            IsHost = true;
            IsSolo = solo;
            active = true;
            LocalId = id;
            State.crew = new[] { Person(id, name, 0) };
            State.crew[0].dev = State.test;
            var wallet = ReadLocalWallet(id);
            State.crew[0].coins = wallet.coins;
            State.crew[0].coinRevision = wallet.revision;
        }

        static CrewMember Person(string id, string name, int index)
        {
            if (!GameSettings.TryPlayerName(name, out var displayName)) displayName = "Кот";
            return new CrewMember { id = id, name = displayName, index = index };
        }

        public void Solo()
        {
            RadioLink.Stop();
            StartHost(RadioLink.InstallationId, GameSettings.Data.playerName, true);
            MoveTo("Lobby");
        }

        public void HostReady(string id, string name)
        {
            StartHost(id, name, false);
            MoveTo("Lobby");
        }

        public void ClientReady(string id)
        {
            ResetSession(State.test);
            active = true;
            LocalId = id;
        }

        public bool Admit(string id, string name, out string reason, int coins = 0, long coinRevision = 0)
        {
            if (!active || !IsHost || !RadioLink.CanAdvance || IsSolo || (State.phase != "Lobby" && State.phase != "Dungeon"))
                reason = "Сессия недоступна.";
            else if (string.IsNullOrWhiteSpace(id) || id.Length > 128 || State.Find(id) != null)
                reason = "Идентификатор участника занят или недействителен.";
            else if (!GameSettings.TryPlayerName(name, out var displayName))
                reason = "Недопустимое имя участника.";
            else if (State.crew.Length >= 6)
                reason = "Все шесть мест заняты.";
            else
            {
                int index = 0;
                while (Array.Exists(State.crew, member => member.index == index)) index++;
                var newcomer = Array.Find(State.absent, actor => actor.id == id);
                if (newcomer != null)
                {
                    State.absent = Array.FindAll(State.absent, actor => actor.id != id);
                    newcomer.index = index;
                    newcomer.name = displayName;
                    newcomer.lastInput = 0;
                    newcomer.shopReceipt = 0;
                    newcomer.shopResult = ShopResult.None;
                }
                else
                {
                    newcomer = Person(id, displayName, index);
                    if (State.phase == "Dungeon") newcomer.hp = 0;
                    if (!State.transitioning && WorldMap.Current && WorldMap.Current.floor == State.floor)
                        Place(newcomer, WorldMap.Current);
                }
                if (departedWallets.TryGetValue(id, out var known))
                    newcomer.ImportCoins(known.coins, known.revision);
                newcomer.ImportCoins(coins, coinRevision);
                var crew = new List<CrewMember>(State.crew) { newcomer };
                State.crew = crew.ToArray();
                if (newcomer.hp <= 0 && newcomer.participated) ScheduleRebirth(newcomer);
                if (newcomer.hp > 0) State.defeatRemaining = -1;
                reason = "";
                BroadcastSoon();
                return true;
            }
            return false;
        }

        public void Depart(string id)
        {
            if (IsHost && RadioLink.CanAdvance) RemoveParticipant(id);
        }

        void RemoveParticipant(string id)
        {
            var member = State.Find(id);
            if (id == LocalId || member == null) return;
            departedWallets[id] = (member.coins, member.coinRevision);
            DropHeldItem(member, Vector3.zero);
            if (State.phase == "Dungeon" || State.phase == "Lobby") SpillLoot(member, Vector3.zero);
            if (State.phase == "Dungeon" && member.participated)
            {
                Array.Resize(ref State.absent, State.absent.Length + 1);
                State.absent[State.absent.Length - 1] = member;
            }
            var crew = new List<CrewMember>(State.crew);
            crew.RemoveAll(actor => actor.id == id);
            State.crew = crew.ToArray();
            FloorCutscene.RemoveViewer(State, id);
            controls.Remove(id);
            if (State.phase == "Dungeon" && !waitingForMap && !State.transitioning && !FloorCutscene.Playing(State))
            {
                if (NoSurvivors()) BeginDefeat();
                else CheckExit();
            }
            BroadcastSoon();
        }

        public void Leave()
        {
            RadioLink.Stop();
            Disconnected("");
        }

        public void Disconnected(string reason)
        {
            bool hadQueuedLoad = waitingForMap;
            ScreenCinema.Cancel();
            ResetSession(false);
            State.phase = State.scene = "Menu";
            Message = reason ?? "";
            returningToMenu = hadQueuedLoad || SceneManager.GetActiveScene().name != "Menu";
            if (returningToMenu) SceneManager.LoadScene("Menu");
        }

        void ResetSession(bool test)
        {
            State = new WorldState { test = test };
            active = IsHost = IsSolo = directPreview = waitingForMap = returningToMenu = colorContact = false;
            requestedScene = null;
            LocalId = Message = "";
            controls.Clear();
            voiceHeardAt.Clear();
            departedWallets.Clear();
            queuedVoice = 0;
            ForgetRun();
            Hotbar.Clear();
            lastSnapshot = -1;
            ClearLocalActions();
            localSequence = 0;
        }

        static int FloorNumber(string scene)
        {
            if (scene.Length == 6 && scene.StartsWith("Floor", StringComparison.Ordinal) &&
                scene[5] >= '1' && scene[5] <= '5') return scene[5] - '0';
            return 0;
        }

        void MoveTo(string scene, bool finale = false)
        {
            State.scene = scene;
            State.floor = FloorNumber(scene);
            State.phase = State.floor >= 1 && State.floor <= 5 ? "Dungeon" : scene;
            State.sceneEpoch++;
            State.transitioning = true;
            ClearLocalActions();
            State.finale = finale;
            State.watcher = null;
            State.watchers = Array.Empty<WatcherState>();
            State.finalArtifactTaken = false;
            FloorCutscene.Reset(State);
            State.mimicChestIndex = -1;
            State.openedChests = State.keyChests = State.openDoors = State.reversedDoors = State.voiceSwitches = 0;
            State.brokenDoors = 0;
            State.doorAngles = Array.Empty<float>();
            State.doorDebris = Array.Empty<DoorDebris>();
            State.keyChestsOpen = State.gateKeys = 0;
            State.keyChestMask = State.claimedChestGear = 0;
            State.chestGear = Array.Empty<ChestGear>();
            State.gateOpen = false;
            State.defeatRemaining = -1;
            State.elevatorVisitors = Array.Empty<string>();
            State.items = Array.Empty<Relic>();
            State.props = Array.Empty<PropState>();
            State.switches = Array.Empty<bool>();
            State.values = Array.Empty<int>();
            ForgetSouls();
            State.sockets = State.fusedParts = 0;
            RitualRules.Reset(State);
            State.exitOpen = false;
            State.enemyMode = "";
            controls.Clear();
            foreach (var actor in State.crew) { actor.held = 0; actor.leftArm = actor.rightArm = default; }
            colorContact = false;
            BroadcastSoon();
            LoadMap(scene, finale);
        }

        void LoadMap(string scene, bool finale)
        {
            if (scene != "Menu" && SceneManager.GetActiveScene().name == "Menu") Soundscape.LeaveMenu();
            requestedScene = scene;
            waitingForMap = true;
            if (finale)
            {
                var receiver = WorldMap.Current ? WorldMap.Current.finalReceiver : null;
                if (receiver) receiver.OpenPortal();
                ScreenCinema.Finale();
            }
            else if (FloorNumber(scene) is >= 1 and <= 5) ScreenCinema.Travel(scene);
            else if (scene == "Lobby" && IsHost && SceneManager.GetActiveScene().name == "Menu" && ScreenCinema.EnterLobby()) return;
            else SceneManager.LoadScene(scene);
        }

        void SceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single) return;
            string name = scene.name;
            if (!active)
            {
                // A Unity async load already in progress can finish while Leave is opening the menu.
                if (returningToMenu)
                {
                    if (name == "Menu") returningToMenu = false;
                    return;
                }
                if (name == "Intro" || name == "Menu")
                {
                    State.phase = State.scene = name;
                    return;
                }
                if (WorldMap.Current == null) return;
                State.test = true;
                StartHost(RadioLink.InstallationId, GameSettings.Data.playerName, true);
                directPreview = true;
                State.floor = FloorNumber(name);
                State.phase = State.floor is >= 1 and <= 5 ? "Dungeon" : name;
                State.scene = name;
                State.delivered = State.floor is >= 1 and <= 5 ? (1 << (State.floor - 1)) - 1 : 0;
            }
            if (name != State.scene) return;
            requestedScene = null;
            waitingForMap = false;
            if (!IsHost || !RadioLink.CanAdvance || WorldMap.Current == null) return;
            if (directPreview || State.transitioning) FillMap(WorldMap.Current);
        }

        void FillMap(WorldMap map)
        {
            foreach (var actor in State.crew) Place(actor, map);
            foreach (var actor in State.absent) Place(actor, map);
            State.enemyPosition = map.enemy;
            State.enemyYaw = 90;
            State.enemyMode = State.floor == 0 ? "" : "Patrol";
            EncounterDirector.For(map)?.FillRoster(State);
            ChestRules.Layout(State, map);
            CreateItems(map);
            RestoreIncubator(map);
            State.props = PhysicsProp.Collect(map.gameObject.scene);
            State.switches = Mechanism.Collect(map.gameObject.scene, out State.values);
            State.transitioning = false;
            BroadcastSoon();
        }

        static void Place(CrewMember actor, WorldMap map)
        {
            // From the second floor on the squad arrives in the lift cabin, facing its doorway.
            if (map.LiftPad(actor.index, out var feet, out float yaw))
            {
                actor.position = feet;
                actor.yaw = yaw;
            }
            else
            {
                if (map.spawns.Length > 0) actor.position = map.spawns[Mathf.Min(actor.index, map.spawns.Length - 1)];
                actor.yaw = map.SpawnYaw(actor.position);
            }
            actor.pitch = actor.flash = actor.hurt = actor.crouchHold = actor.emoteTime = 0;
            actor.carryElapsed = actor.biteProtection = actor.noiseTravel = 0;
            actor.clubRecovery = 0;
            actor.velocity = Vector3.zero;
            actor.stamina = 4;
            actor.height = 1.55f;
            actor.emote = -1;
            actor.grounded = true;
            actor.crouched = actor.sprinting = actor.exhausted = false;
            actor.waterTime = 0f;
            actor.noclip = actor.godmode = false;
            actor.leftArm = actor.rightArm = default;
            actor.ResetReaction();
        }

        public void ApplySnapshot(WorldState incoming)
        {
            if (!active || IsHost || incoming == null || incoming.hostEpoch < State.hostEpoch ||
                (incoming.hostEpoch == State.hostEpoch && (incoming.snapshot <= lastSnapshot || incoming.sceneEpoch < State.sceneEpoch))) return;
            bool changedScene = incoming.sceneEpoch != State.sceneEpoch;
            if (changedScene || incoming.hostEpoch != State.hostEpoch ||
                FloorCutscene.Playing(incoming) != FloorCutscene.Playing(State)) ClearLocalActions();
            bool finale = lastSnapshot >= 0 && incoming.victory > State.victory && incoming.scene == "Lobby";
            if (!waitingForMap && incoming.sceneEpoch == State.sceneEpoch)
            {
                foreach (var pickup in incoming.items)
                {
                    if (string.IsNullOrEmpty(pickup.owner)) continue;
                    var previous = Item(pickup.id);
                    if (previous != null && previous.owner != pickup.owner)
                        Soundscape.Pickup(pickup.position);
                }
            }
            lastSnapshot = incoming.snapshot;
            if (incoming.runPrepared && Message == ShopWaitingForHost) Message = "";
            State = incoming;
            SaveLocalWallet();
            RecordLocalVictory();
            if (requestedScene == incoming.scene && waitingForMap) return;
            if (changedScene || SceneManager.GetActiveScene().name != incoming.scene || finale)
                LoadMap(incoming.scene, finale);
        }

        public void Submit(PilotInput input)
        {
            if (!active || LocalId == "" || waitingForMap || State.transitioning || FloorCutscene.Playing(State)) return;
            if (input.sequence <= 0) input.sequence = ++localSequence;
            else localSequence = input.sequence;
            input.sceneEpoch = State.sceneEpoch;
            input.hostEpoch = State.hostEpoch;
            if (quickSelections.Count != 0)
            {
                input.quickSlot = quickSelections.Dequeue();
                sentQuickSlot = input.quickSlot;
                sentQuickSequence = input.sequence;
            }
            if (localShopOrder != 0) { input.shopOrder = localShopOrder; localShopOrder = 0; }
            if (localColor > 0) { input.colorSelection = localColor; localColor = 0; }
            if (queuedVoice != 0) { input.voiceCommand = queuedVoice; queuedVoice = 0; }
            if (input.interact && ShopsOpen) OpenStationPanelIfAimed(input);
            if (IsHost) HostInput(LocalId, input);
            else RadioLink.Send(input);
        }

        void OpenStationPanelIfAimed(PilotInput input)
        {
            var actor = State.Find(LocalId);
            var target = CrewMotion.Aim(actor, input.yaw, input.pitch);
            if (!target) return;
            if (target.kind == StationKind.Shop)
            {
                if (CanBuyFromShop) PanelRequested?.Invoke("Shop");
                else if (IsHost)
                {
                    shown.Clear();
                    PanelRequested?.Invoke("ShopSetup");
                }
                else Message = ShopWaitingForHost;
            }
            if (target.kind == StationKind.Color && State.phase == "Lobby") PanelRequested?.Invoke("Colors");
        }

        static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        public void HostInput(string id, PilotInput input)
        {
            if (!IsHost || !RadioLink.CanAdvance || State.transitioning || FloorCutscene.Playing(State) ||
                input.sceneEpoch != State.sceneEpoch || input.hostEpoch != State.hostEpoch ||
                input.sequence <= 0 ||
                !Finite(input.move.x) || !Finite(input.move.y) || !Finite(input.yaw) || !Finite(input.pitch) || !Finite(input.toss) ||
                !Finite(input.voice) || !Finite(input.doorDrag)) return;
            var actor = State.Find(id);
            if (actor == null || !actor.CanAct) return;
            if (!controls.TryGetValue(id, out var control)) controls[id] = control = new Controls();
            input.toss = input.toss > 0 ? Mathf.Clamp(input.toss, .01f, 1f) : 0;
            input.voice = Mathf.Clamp01(input.voice);
            if (input.voiceCommand < 0 || input.voiceCommand > (int)VoiceLexicon.Highest) input.voiceCommand = 0;
            if (!ShopCatalog.ValidOrder(input.shopOrder)) input.shopOrder = 0;
            input.move = Vector2.ClampMagnitude(input.move, 1);
            input.pitch = Mathf.Clamp(input.pitch, -78, 78);
            input.yaw = Mathf.Repeat(input.yaw, 360);
            input.doorDrag = Mathf.Repeat(input.doorDrag, DoorRules.DragWrap);
            control.Receive(input, Time.realtimeSinceStartupAsDouble);
        }

        void FixedUpdate()
        {
            var map = WorldMap.Current;
            if (active && !waitingForMap && State.transitioning && IsHost && RadioLink.CanAdvance &&
                map && map.gameObject.scene.name == State.scene) FillMap(map);
            if (!active || waitingForMap || State.transitioning || map == null || map.floor != State.floor) return;
            var local = State.Find(LocalId);
            if (local?.CanAct != true) localShopOrder = 0;
            bool inColors = State.phase == "Lobby" && local != null && NearColor(local, map);
            if (inColors && !colorContact) PanelRequested?.Invoke("Colors");
            colorContact = inColors;
            if (!IsHost || !RadioLink.CanAdvance) return;
            Simulate(map, Time.fixedDeltaTime);
        }

        void Simulate(WorldMap map, float dt)
        {
            if (State.phase == "Dungeon") State.tally.seconds += dt;
            if (SimulateCutscene(map, dt)) return;
            if (State.phase == "Dungeon" && NoSurvivors()) BeginDefeat();
            if (State.defeatRemaining == 0)
            {
                FinishDefeat();
                return;
            }
            FloodWater.Tick(this, dt);
            if (State.transitioning) return;
            PhysicsProp.Capture(State);
            Mechanism.Simulate(State, map.gameObject.scene, dt);
            if (WearLanterns(State, dt)) BroadcastSoon();
            var crew = State.crew;
            foreach (var actor in crew)
            {
                actor.flash = Mathf.Max(0, actor.flash - dt);
                actor.hurt = Mathf.Max(0, actor.hurt - dt);
                actor.biteProtection = Mathf.Max(0, actor.biteProtection - dt);
                actor.clubRecovery = Mathf.Max(0, actor.clubRecovery - dt);
                actor.emoteTime = Mathf.Max(0, actor.emoteTime - dt);
                if (actor.reaction != CrewReaction.Normal)
                    ActorStage.Body(actor)?.AdvanceReaction(actor, dt);
                if (!actor.CanAct) ActorStage.Body(actor)?.Arms?.Release(actor);
                if (actor.hp <= 0) { TickRebirth(actor, dt); continue; }
                if (actor.KnockedDown)
                {
                    // No enemy strikes a cat on the ground, and it rises with GetUpGrace left and its breath back.
                    actor.biteProtection = Mathf.Max(actor.biteProtection, ActorTuning.GetUpGrace);
                    actor.stamina = ActorTuning.StaminaCapacity;
                }
                if (!actor.CanAct)
                {
                    CrewMotion.Step(actor, default, dt);
                    ActorStage.Body(actor)?.NoteFooting(actor);
                    ApplyRelicEffect(actor, dt);
                    continue;
                }
                var input = new PilotInput { yaw = actor.yaw, pitch = actor.pitch };
                PilotInput action = default;
                if (controls.TryGetValue(actor.id, out var control))
                {
                    input = control.Read(Time.realtimeSinceStartupAsDouble, actor, out action);
                    actor.lastInput = control.Sequence;
                }
                if (actor.noclip)
                {
                    if (actor.dev) { FlyNoclip(actor, input, dt); continue; }
                    SetNoclip(actor, false);
                }
                if (input.quickSlot != 0) Hotbar.Toggle(actor, input.quickSlot);
                var feet = actor.position;
                CrewMotion.Step(actor, input, dt);
                if (TryStartLiftCutscene(map, actor, feet)) return;
                ActorStage.Body(actor)?.Arms?.Simulate(actor, input, dt, feet);
                ActorStage.Body(actor)?.NoteFooting(actor);
                if (input.emote is >= 1 and <= 4) { actor.emote = input.emote - 1; actor.emoteTime = 1.5f; }
                if (input.colorSelection is >= 1 and <= CrewMember.CoatCount && State.phase == "Lobby" &&
                    CanChooseColor(actor, map, action.yaw, action.pitch))
                    actor.color = input.colorSelection - 1;
                if (action.drop || action.interact || action.toss > 0 || action.voiceCommand != 0 ||
                    action.useItem || action.shopOrder != 0)
                {
                    float yaw = actor.yaw, pitch = actor.pitch;
                    actor.yaw = action.yaw;
                    actor.pitch = action.pitch;
                    if (action.shopOrder != 0) BuyFromShop(actor, action);
                    if (action.useItem) UseItemInPaws(actor);
                    if (action.drop) Drop(actor.id);
                    if (action.interact) Interact(actor.id);
                    if (action.toss > 0) Toss(actor.id, action.toss);
                    if (action.voiceCommand != 0) ObeyVoice(actor, (VoiceCommand)action.voiceCommand);
                    actor.yaw = yaw;
                    actor.pitch = pitch;
                }
                VoiceNoise(actor, input.voice);
                if (State.transitioning) return;
                ApplyRelicEffect(actor, dt);
                if (State.transitioning) return;
            }
            // The paws have stroked the doors; now every leaf swings by one step.
            FloorDoor.Simulate(State, map.gameObject.scene, dt);
            if (TryStartBarracksScreen(map)) return;
            if (State.defeatRemaining >= 0)
            {
                State.defeatRemaining -= dt;
                if (State.defeatRemaining <= 0) FinishDefeat();
                return;
            }
            if (State.phase == "Dungeon") CheckExit();
            if (!State.transitioning) EncounterDirector.For(map)?.Tick(this, dt);
        }

        void LateUpdate()
        {
            if (!IsHost || !RadioLink.CanAdvance) return;
            RecordLocalVictory();
            double now = Time.unscaledTimeAsDouble;
            if (IsSolo || now < nextBroadcast) return;
            State.snapshot++;
            var map = WorldMap.Current;
            if (!waitingForMap && !State.transitioning && !FloorCutscene.Playing(State) &&
                map && map.gameObject.scene.name == State.scene)
                EncounterDirector.For(map)?.Capture(State);
            RadioLink.Broadcast(State);
            const double interval = 1d / 15;
            // Keep the cadence across render frames. After a stall start a fresh interval.
            nextBroadcast = nextBroadcast <= 0 || now - nextBroadcast >= interval
                ? now + interval : nextBroadcast + interval;
        }

        internal void BroadcastSoon() => nextBroadcast = 0;

        // Stepping within 1.5 m of the rug opens the colour panel; it stays open, and colours are accepted, a little
        // further out, so the panel does not flicker at the edge.
        static bool NearColor(CrewMember actor, WorldMap map, float radius = 1.5f)
        {
            Vector3 delta = actor.position - map.color;
            return Mathf.Abs(delta.y) < 2 && delta.x * delta.x + delta.z * delta.z < radius * radius;
        }

        static bool CanChooseColor(CrewMember actor, WorldMap map, float yaw, float pitch)
        {
            if (NearColor(actor, map, WardrobeKeepRadius)) return true;
            var target = CrewMotion.Aim(actor, yaw, pitch);
            return target && target.kind == StationKind.Color;
        }

        void ClearLocalActions()
        {
            quickSelections.Clear();
            sentQuickSlot = sentQuickSequence = 0;
            localColor = 0;
            localShopOrder = 0;
            queuedVoice = 0;
        }

        internal bool ShopsOpen => active && !waitingForMap && !State.transitioning && RadioLink.CanAdvance &&
            (State.phase == "Lobby" || State.phase == "Dungeon" && State.floor is >= 1 and <= 4);

        internal bool CanBuyFromShop => ShopsOpen && (State.phase != "Lobby" || HasPreparedRun);

        public bool OrderFromShop(int order)
        {
            if (!CanBuyFromShop || State.Find(LocalId)?.CanAct != true ||
                localShopOrder != 0 || !ShopCatalog.ValidOrder(order)) return false;
            localShopOrder = order;
            return true;
        }

        void BuyFromShop(CrewMember actor, PilotInput action)
        {
            // Damage can clear the input queue between two deliveries of the same order.
            if (!CanBuyFromShop || action.sequence <= actor.shopReceipt) return;
            var target = CrewMotion.Aim(actor);
            actor.shopResult = target && target.kind == StationKind.Shop
                ? ShopCatalog.Buy(actor, ShopCatalog.Items[action.shopOrder - 1]) : ShopResult.TooFar;
            actor.shopReceipt = action.sequence;
            BroadcastSoon();
        }

        internal void ScrollQuickSlot(int direction)
        {
            var actor = State.Find(LocalId);
            if (direction == 0 || actor == null || actor.held != 0) return;
            int selected = actor.lastInput < sentQuickSequence ? sentQuickSlot : actor.selectedSlot;
            foreach (int pending in quickSelections)
                selected = selected == pending ? Hotbar.Hands : pending;
            ChooseQuickSlot(Hotbar.ScrollFrom(selected, direction));
        }

        internal bool ChooseQuickSlot(int slot)
        {
            var actor = State.Find(LocalId);
            if (!active || waitingForMap || State.transitioning || actor == null || !actor.CanAct ||
                actor.held != 0 || slot is < 1 or > Hotbar.Size) return false;
            if (IsHost && RadioLink.CanAdvance) return Hotbar.Toggle(actor, slot);
            if (IsHost) return false;
            quickSelections.Enqueue(slot);
            return true;
        }

        // The wardrobe rug: the fur colour panel stays open while the cat stands on the rug or aims at the wardrobe,
        // a little beyond the radius that opens it, so it does not flicker at the edge. The cat keeps walking and
        // looking around in first person and sees its new coat in the mirror.
        public bool WardrobeInReach
        {
            get
            {
                var actor = State.Find(LocalId);
                var map = WorldMap.Current;
                if (!active || waitingForMap || State.transitioning || actor == null || !actor.CanAct || !map ||
                    State.phase != "Lobby") return false;
                if (NearColor(actor, map, WardrobeKeepRadius)) return true;
                var target = CrewMotion.Aim(actor);
                return target && target.kind == StationKind.Color;
            }
        }

        const float WardrobeKeepRadius = 1.8f;

        // The local cat stands on the wardrobe rug, where the colour panel opens by itself.
        public bool OnWardrobeRug
        {
            get
            {
                var actor = State.Find(LocalId);
                var map = WorldMap.Current;
                return active && !waitingForMap && !State.transitioning && actor != null && actor.CanAct && map &&
                    State.phase == "Lobby" && NearColor(actor, map);
            }
        }

        public void ChooseColor(int color)
        {
            if (color < 0 || color >= CrewMember.CoatCount || waitingForMap || State.transitioning || State.phase != "Lobby" ||
                IsHost && !RadioLink.CanAdvance) return;
            var actor = State.Find(LocalId);
            var map = WorldMap.Current;
            if (actor == null || !actor.CanAct || !map) return;
            if (!IsHost) localColor = color + 1;
            else if (CanChooseColor(actor, map, actor.yaw, actor.pitch)) actor.color = color;
        }
    }
}
