using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FishNet.Managing;
using MetaVoiceChat.Input.Mic;
using MeowDeep;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;

namespace MeowDeep.Acceptance
{
    // This source is compiled only in the QA project copy. Commands come from a per-process local directory.
    [DefaultExecutionOrder(600)]
    public sealed class LanAcceptanceDriver : MonoBehaviour
    {
        [Serializable] sealed class Command { public int seq, index, mode; public string op, text, target, secret; public float value; public LobbyInfo listing; }
        [Serializable] sealed class Voice { public string id; public float spatial, volume, minDistance, maxDistance, rms, decodedRms; public bool muted; public Vector3 position; }
        [Serializable] sealed class Reading
        {
            public int hostEpoch, snapshot, unlocked, command, slot, difficulty, floor, sockets, delivered, victory, microphoneDevices;
            public bool connected, busy, host, solo, test, movingMap, cinema, microphone, speaking, exitOpen;
            public string scene, phase, id, status, message, error, transport, protocol, panel, enemyMode, captureDevice;
            public string runId, lanStandby, version;
            public bool nameConfirmed;
            public LobbyInfo[] rooms;
            public string[] avatars, captureDevices;
            public CrewMember[] crew;
            public CatReading[] cats;
            public Relic[] relics;
            public WatcherState[] enemies;
            public int openedChests, mimicChestIndex, keyChests, openDoors;
            public bool gateOpen, incubatorActive;
            public Vector3 incubatorPoint;
            public bool finalArtifactTaken;
            public string navigationThought, barracksThought, barracksWitness;
            public int barracksScene;
            public int barracksVotes;
            public bool barracksCanVote, barracksSkipped;
            public float barracksDoor;
            public long barracksVideoFrame;
            public string liftThought;
            public float liftDoor;
            public bool cutscenePhysicsPaused;
            public float navigationCharge;
            public int navigationPrints;
            public ChatLine[] chat;
            public Voice[] voices;
            public Vector3 enemy;
        }

        [Serializable] sealed class CatReading
        {
            public string id, coat;
            public Vector3 hips;
            public bool controllable;
        }

        public static Action<string> SelectCloudMicrophone;
        public static Func<RadioTone, float> CloudLevel;
        static string channel;
        NetworkMode mode;
        string peerName, error="";
        string touchedRatPlayer;
        int done;
        float next, stopKeys;
        readonly float[] samples = new float[512];
        Key? down;
        Keyboard keyboard;
        Mouse mouse;
        NavigationTrail Navigation()
        {
            var screen = FindFirstObjectByType<GameScreen>();
            return screen ? (NavigationTrail)typeof(GameScreen).GetField("navigation",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.GetValue(screen) : null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var args=Environment.GetCommandLineArgs();
            int index=Array.IndexOf(args,"-meowLanProbe");
            if(index<0 || index+2>=args.Length || !Path.IsPathRooted(args[index+1])) return;
            channel=args[index+1];
            Directory.CreateDirectory(channel);
            var root=new GameObject("LAN acceptance observer");
            DontDestroyOnLoad(root);
            var driver=root.AddComponent<LanAcceptanceDriver>();
            driver.peerName=args[index+2];
            driver.mode=Array.IndexOf(args,"-meowInternetProbe")>=0 ? NetworkMode.Internet : NetworkMode.Lan;
            Application.runInBackground=true;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            Application.targetFrameRate=24;
            QualitySettings.vSyncCount=0;
        }

        void Start()
        {
            keyboard=InputSystem.AddDevice<Keyboard>();
            mouse=InputSystem.AddDevice<Mouse>();
        }

        // Move the witness away after a scout has recorded the sighting, before it delivers its report.
        void FixedUpdate()
        {
            var session = Expedition.I;
            if (string.IsNullOrEmpty(touchedRatPlayer) || !session || !session.IsHost) return;
            var king = Array.Find(session.State.watchers, enemy => enemy.kind == EnemyKind.RatKing);
            if (king?.ratScouts?.Any(scout => scout.witness == touchedRatPlayer) != true) return;
            var target = session.State.Find(touchedRatPlayer);
            if (target != null)
            {
                var sighting = target.position;
                target.position = WorldMap.Current.patrol.OrderByDescending(p => (p - sighting).sqrMagnitude).First();
                target.velocity = Vector3.zero;
            }
            touchedRatPlayer = null;
        }

        void Update()
        {
            if (down.HasValue && (Time.realtimeSinceStartup>=stopKeys ||
                down == Key.W && Expedition.I && FloorCutscene.Playing(Expedition.I.State)))
            {
                InputSystem.QueueStateEvent(keyboard,new KeyboardState()); down=null;
            }
            if(Time.realtimeSinceStartup<next || !Expedition.I) return;
            next=Time.realtimeSinceStartup+.17f;
            var commandPath=Path.Combine(channel,"command.json");
            if(File.Exists(commandPath))
            {
                Command c=null;
                try { c=JsonUtility.FromJson<Command>(File.ReadAllText(commandPath)); } catch(IOException){}
                if(c!=null && c.seq>done)
                {
                    done=c.seq; error="";
                    try { Execute(c); }
                    catch(Exception e) { error=e.GetType().Name+": "+e.Message; Debug.LogError("LAN QA: "+error); }
                }
            }
            Publish();
        }
        void Tap(Key key,float duration=.15f)
        {
            InputSystem.QueueStateEvent(keyboard,new KeyboardState(key)); down=key;
            stopKeys=Time.realtimeSinceStartup+duration;
        }
        void Execute(Command c)
        {
            var session=Expedition.I;
            switch(c.op)
            {
                case "solo": session.Solo(); break;
                case "name":
                    if (!GameSettings.ConfirmPlayerName(peerName)) throw new ArgumentException("Invalid player name");
                    break;
                case "host":
                    session.TestMode = false;
                    RadioLink.Host(mode, c.text, c.secret, mode == NetworkMode.Internet ? "eu" : null);
                    break;
                case "browse":
                    session.TestMode = false;
                    RadioLink.Browse(mode, mode == NetworkMode.Internet ? "eu" : c.text);
                    break;
                case "wrong-protocol":
                case "join":
                    var room = RadioLink.Rooms.FirstOrDefault(entry => entry.id == c.target);
                    if (room == null) throw new InvalidOperationException("Room disappeared from catalog");
                    session.TestMode = c.op == "wrong-protocol";
                    RadioLink.Join(room, c.secret);
                    break;
                case "join-direct":
                    if (mode != NetworkMode.Lan) throw new InvalidOperationException("Direct IPv4 requires LAN.");
                    RadioLink.JoinLan(GameSettings.Data.playerName, c.text, c.secret);
                    break;
                case "join-known":
                    if (mode != NetworkMode.Internet || c.listing == null || c.listing.mode != mode)
                        throw new InvalidOperationException("Missing previously discovered Fusion room");
                    RadioLink.Join(c.listing, c.secret);
                    break;
                case "leave": session.Leave(); break;
                case "say": RadioLink.SendChat(c.text); break;
                case "move": Tap(Key.W,Mathf.Clamp(c.value,.15f,1.2f)); break;
                case "interact": Tap(Key.E); break;
                case "drop": Tap(Key.Q); break;
                case "navigation": Tap(Key.T); break;
                case "align-navigation":
                    var prints = GameObject.Find("Navigation Trail").GetComponent<MeshFilter>().sharedMesh.vertices;
                    int quad = Mathf.Max(0, Mathf.Min(3, prints.Length / 4 - 1)) * 4;
                    if (prints.Length < 4) throw new InvalidOperationException("No paw prints to frame");
                    AimAt(session.State.Find(session.LocalId), (prints[quad] + prints[quad + 2]) * .5f);
                    break;
                case "navigation-screenshot":
                    ScreenCapture.CaptureScreenshot(Path.Combine(channel, c.text + ".png"));
                    break;
                case "take-navigation-keys":
                    RequireHost();
                    for (int chest = 0; chest < WorldMap.Current.chests.Length; chest++)
                    {
                        if (ChestRules.KeyAt(session.State, chest) < 0) continue;
                        UseStation(StationKind.Chest, chest, c.target, true);
                        UseStation(StationKind.Chest, chest, c.target, true);
                    }
                    break;
                case "calibration-device":
                    if (string.IsNullOrEmpty(c.target) ||
                        !c.target.StartsWith("CABLE Output (VB-Audio", StringComparison.OrdinalIgnoreCase) ||
                        !Microphone.devices.Contains(c.target))
                        throw new ArgumentException("Select an installed VB-CABLE loopback for this probe");
                    if (mode == NetworkMode.Internet)
                    {
                        if (SelectCloudMicrophone == null) throw new InvalidOperationException("Photon audio probe is unavailable");
                        SelectCloudMicrophone(c.target);
                        break;
                    }
                    var input = FindFirstObjectByType<VcMicAudioInput>();
                    if (!input || !input.IsInitialized) throw new InvalidOperationException("LAN capture not active");
                    input.SetSelectedDevice(c.target);
                    break;
                case "radio":
                    GameSettings.Data.radioMode=c.mode;
                    CrewControls.Bind("radio","Mouse4");
                    InputSystem.QueueStateEvent(mouse,new MouseState().WithButton(MouseButton.Back,c.value>0));
                    break;
                case "volume": RadioLink.SetVolume(c.target,c.value); break;
                case "wardrobe-position": RequireHost();
                    var customer = session.State.Find(c.target);
                    customer.position = WorldMap.Current.color + Vector3.up * .05f;
                    customer.velocity = Vector3.zero;
                    break;
                case "coat": session.ChooseColor(c.index); break;
                case "close-wardrobe": Tap(Key.Escape); break;
                case "knockdown": RequireHost(); session.Damage(c.target, 8, Vector3.forward, 1.45f); break;
                case "damage": RequireHost(); session.Damage(c.target,100); break;
                case "incubator-checkpoint":
                    RequireHost();
                    session.State.Find(session.LocalId).SetCoins(10);
                    UseStation(StationKind.Incubator,0,session.LocalId,true);
                    if (!session.State.incubatorActive) throw new InvalidOperationException("The checkpoint did not activate");
                    break;
                case "kill-crew":
                    RequireHost();
                    foreach (var member in session.State.crew) session.Damage(member.id,100);
                    if (session.State.crew.Any(member => member.hp > 0))
                        throw new InvalidOperationException("The entire crew must be down");
                    break;
                case "protect-migration-actors":
                    RequireHost();
                    if(session.State.phase!="Dungeon") throw new InvalidOperationException("Expected an active floor");
                    foreach (var member in session.State.crew)
                        if (member.hp > 0) member.biteProtection = 120;
                    break;
                case "prepare-run": RequireHost();
                    if (!session.SelectSlot(1, 1, false, false)) throw new InvalidOperationException(session.Message);
                    break;
                case "choose-run": RequireHost();
                    if(!session.SelectSlot(1,1,false,true) || !session.Depart()) throw new InvalidOperationException(session.Message);
                    break;
                case "encounter-checkpoint":
                    RequireHost();
                    if (session.State.phase != "Lobby") throw new InvalidOperationException("Expected lobby");
                    var prepared = new WorldState { floor = 5 };
                    for (int attempt = 0; attempt < 100; attempt++)
                    {
                        prepared.runId = Guid.NewGuid().ToString("N");
                        prepared.watchers = Array.Empty<WatcherState>();
                        EncounterRules.Fill(prepared, 4);
                        if (prepared.watchers.Any(e => e.kind == EnemyKind.RatKing) &&
                            prepared.watchers.Any(e => e.kind == EnemyKind.Mimic)) break;
                    }
                    var checkpointStore = new RunStore(GameSettings.UserData, session.State.test);
                    checkpointStore.Save(checkpointStore.Read(1),
                        RunCheckpoint.AtEntry(5, 1, 15, session.State.crew, prepared.runId));
                    if (!session.SelectSlot(1, 1, true, false) || !session.Depart()) throw new InvalidOperationException(session.Message);
                    break;
                case "barracks-leave-lift": RequireHost();
                    var barracks = WorldMap.Current;
                    if (barracks.floor != 5) throw new InvalidOperationException("Expected Barracks");
                    foreach (var member in session.State.crew)
                    {
                        member.position = barracks.spawns[member.index];
                        member.velocity = Vector3.zero;
                        member.grounded = true;
                    }
                    session.BroadcastSoon();
                    break;
                case "barracks-ritual": RequireHost();
                    if (session.State.floor != 5) throw new InvalidOperationException("Expected Barracks");
                    session.State.sockets = session.State.fusedParts = 31;
                    if (!RitualRules.Complete(session.State)) throw new InvalidOperationException("Failed to complete ritual");
                    session.BroadcastSoon();
                    break;
                case "barracks-take": RequireHost();
                    UseStation(StationKind.Key, 6, c.target, true);
                    if (session.State.Find(c.target)?.held != 6) throw new InvalidOperationException("Expected the combined artifact");
                    break;
                case "barracks-approach": RequireHost();
                    var witness = session.State.Find(c.target);
                    witness.position = BarracksFinale.Approach(FloorDoor.BarracksDoor(WorldMap.Current.gameObject.scene));
                    witness.velocity = Vector3.zero;
                    witness.grounded = true;
                    session.BroadcastSoon();
                    break;
                case "barracks-prior-viewing":
                    GameSettings.RememberBarracksViewing(Guid.NewGuid().ToString("N"));
                    break;
                case "barracks-vote": Tap(Key.Escape); break;
                case "lift-film-checkpoint":
                    RequireHost();
                    if (!FloorCutscene.IsLift(c.index) || session.State.phase != "Lobby")
                        throw new InvalidOperationException("Expected a lift floor and a lobby");
                    var liftStore = new RunStore(GameSettings.UserData, session.State.test);
                    liftStore.Save(liftStore.Read(1), RunCheckpoint.AtEntry(c.index, 1, (1 << (c.index - 1)) - 1, session.State.crew));
                    if (!session.SelectSlot(1, 1, true, false) || !session.Depart()) throw new InvalidOperationException(session.Message);
                    break;
                case "lift-film-start-position":
                    RequireHost();
                    var map = WorldMap.Current;
                    var doorway = map.LiftReturnDoors[c.index];
                    var opening = doorway.NavigationOpening;
                    var inbound = FloorCutscene.Inward(opening, map.handIn);
                    var carrier = session.State.Find(c.target);
                    carrier.position = new Vector3(opening.center.x, opening.min.y, opening.center.z) - inbound * .54f;
                    carrier.velocity = Vector3.zero;
                    carrier.grounded = true;
                    doorway.Obey(session.State, VoiceCommand.Open, carrier);
                    if (c.value > 0f)
                    {
                        var artifact = Array.Find(session.State.items, item => item.id == map.floor);
                        if (!RelicRules.Take(carrier, artifact)) throw new InvalidOperationException("Expected the floor artifact");
                        FloorCutscene.ArmLift(session.State, map.floor);
                    }
                    session.BroadcastSoon();
                    break;
                case "lift-film-walk":
                    var liftMap = WorldMap.Current;
                    var direction = FloorCutscene.Inward(liftMap.LiftReturnDoors[c.index].NavigationOpening, liftMap.handIn);
                    ActorStage.Face(Quaternion.LookRotation(direction).eulerAngles.y);
                    Tap(Key.W, .85f);
                    break;
                case "lift-film-prior-viewing":
                    GameSettings.RememberCutsceneViewing(c.index, Guid.NewGuid().ToString("N"));
                    break;
                case "lift-film-offer":
                    RequireHost();
                    session.State.keyChestsOpen = session.State.keyChests = session.State.gateKeys = KeyRules.Both;
                    session.State.gateOpen = true;
                    UseStation(StationKind.HandIn, 0, c.target, true);
                    break;
                case "touch-rat":
                    RequireHost();
                    var king = session.State.watchers.Single(e => e.kind == EnemyKind.RatKing);
                    var toucher = session.State.Find(c.target);
                    var scoutPoint = king.ratPositions.OrderByDescending(point => (point - king.position).sqrMagnitude).First();
                    toucher.position = scoutPoint + Vector3.up * .02f;
                    toucher.velocity = Vector3.zero;
                    touchedRatPlayer = toucher.id;
                    break;
                case "fill-personal-run-slots":
                    if (session.IsHost || !RadioLink.IsConnected)
                        throw new InvalidOperationException("Expected a guest test profile");
                    var store = new RunStore(GameSettings.UserData, session.State.test);
                    for (int slot=1; slot<=3; slot++)
                    {
                        var existing = store.Read(slot);
                        if (existing.status == SlotCondition.Empty)
                            store.Save(existing, RunCheckpoint.AtEntry(slot, 1, (1 << (slot-1))-1, session.State.crew));
                    }
                    break;
                case "put-in-quick-slot": RequireHost();
                    var recipient = session.State.Find(c.target);
                    if (recipient == null || !Hotbar.Put(recipient,c.text))
                        throw new InvalidOperationException("Cannot place test inventory item");
                    break;
                case "select-second-slot": Tap(Key.Digit2); break;
                case "place-artifact-in-hands": RequireHost();
                    UseStation(StationKind.Part,c.index,c.target,true);
                    if (session.State.Find(c.target)?.held != c.index)
                        throw new InvalidOperationException("Artifact not picked up by the selected player");
                    break;
                case "stance": RequireHost();
                    UseStation((StationKind)Enum.Parse(typeof(StationKind),c.text),c.index,c.target,false); break;
                case "use-station": RequireHost();
                    UseStation((StationKind)Enum.Parse(typeof(StationKind),c.text),c.index,session.LocalId,true); break;
                case "align":
                    var station=FindStation((StationKind)Enum.Parse(typeof(StationKind),c.text),c.index);
                    var state=session.State.Find(session.LocalId);
                    AimAt(state, station.GetComponentInChildren<Collider>().bounds.center);
                    break;
                case "prepare-remote-drop":
                case "prepare-migration-exit":
                    RequireHost();
                    var floor = session.State;
                    var relic = Array.Find(floor.items, item => item.id == 1);
                    var volunteer = floor.Find(c.target);
                    if (floor.floor != 1 || floor.phase != "Dungeon" || floor.transitioning ||
                        !RelicRules.Take(volunteer, relic) ||
                        (c.op == "prepare-migration-exit" && !RelicRules.Offer(floor, volunteer, relic)))
                        throw new InvalidOperationException("Expected the dropped artifact and a living recipient on Floor1");
                    break;
                case "exit-fixture":
                    RequireHost();
                    if(!session.State.exitOpen) throw new InvalidOperationException("Площадка закрыта");
                    foreach(var member in session.State.crew) if(member.hp>0) member.position=WorldMap.Current.exit;
                    break;
                case "quit": Application.Quit(); break;
                default: throw new ArgumentException("Неизвестная команда "+c.op);
            }
        }

        void AimAt(CrewMember actor, Vector3 point)
        {
            var rotation = Quaternion.LookRotation(point - CrewMotion.Eyes(actor)).eulerAngles;
            var delta = new Vector2(Mathf.DeltaAngle(actor.yaw, rotation.y), -Mathf.DeltaAngle(actor.pitch, rotation.x)) /
                (.10f * GameSettings.Data.sensitivity);
            InputSystem.QueueDeltaStateEvent(mouse.delta, delta);
        }

        static void RequireHost()
        {
            if(!Expedition.I.IsHost || !RadioLink.IsConnected) throw new InvalidOperationException("Требуется хост LAN");
        }
        static Station FindStation(StationKind kind,int index)
        {
            var result=FindObjectsByType<Station>(FindObjectsSortMode.None)
                .FirstOrDefault(s=>s.kind==kind && (kind!=StationKind.Part && kind!=StationKind.Socket &&
                    kind!=StationKind.Chest && kind!=StationKind.KeyChest && kind!=StationKind.Door || s.index==index));
            return result ? result : throw new InvalidOperationException("Станция отсутствует: "+kind+" "+index);
        }
        static void UseStation(StationKind kind,int index,string id,bool use)
        {
            var game=Expedition.I;
            var actor=game.State.Find(id);
            if(actor==null) throw new InvalidOperationException("Нет участника "+id);
            var station=FindStation(kind,index);
            var collider=station.GetComponentInChildren<Collider>();
            Physics.SyncTransforms();
            var center=collider.bounds.center;
            var original=actor.position;
            foreach(var side in new[]{Vector3.left,Vector3.back,Vector3.right,Vector3.forward})
            {
                var p=center+side*1.25f;
                if(Physics.Raycast(p+Vector3.up*1.3f,Vector3.down,out var floor,3,~0,QueryTriggerInteraction.Ignore))
                    p.y=floor.point.y+.025f;
                else p.y=original.y;
                actor.position=p; actor.velocity=Vector3.zero;
                var rotation=Quaternion.LookRotation(center-CrewMotion.Eyes(actor)).eulerAngles;
                actor.yaw=rotation.y; actor.pitch=Mathf.DeltaAngle(0,rotation.x);
                if(CrewMotion.Aim(actor)!=station) continue;
                // Prepare an open door through the same host command used by voice.
                if(use && kind==StationKind.Door) station.GetComponent<FloorDoor>().Obey(game.State,VoiceCommand.Open,actor);
                else if(use) game.Interact(id);
                return;
            }
            actor.position=original;
            throw new InvalidOperationException("Не удалось навести прицел на "+kind+" "+index);
        }

        void Publish()
        {
            var game=Expedition.I;
            var state=game.State;
            var net=FindFirstObjectByType<NetworkManager>();
            var voice=new List<Voice>();
            foreach(var tone in FindObjectsByType<RadioTone>(FindObjectsSortMode.None))
            {
                var src=tone.GetComponent<AudioSource>();
                if(!src) continue;
                src.GetOutputData(samples, 0);
                float sum = 0;
                foreach (float sample in samples) sum += sample * sample;
                voice.Add(new Voice{id=tone.Owner,spatial=src.spatialBlend,volume=src.volume,muted=src.mute,
                    minDistance=src.minDistance,maxDistance=src.maxDistance,position=src.transform.position,
                    rms=Mathf.Sqrt(sum / samples.Length),decodedRms=CloudLevel?.Invoke(tone)??0});
            }
            var views = FindObjectsByType<ActorView>(FindObjectsSortMode.None);
            var devices=Microphone.devices;
            var navigation = Navigation();
            var map = WorldMap.Current;
            var barracksDoor = map ? FloorDoor.BarracksDoor(map.gameObject.scene) : null;
            var liftDoor = map ? map.LiftReturnDoors.FirstOrDefault() : null;
            var film = FindObjectsByType<UnityEngine.Video.VideoPlayer>(FindObjectsSortMode.None)
                .FirstOrDefault(player => player.clip && player.clip.name.StartsWith("RatKing", StringComparison.Ordinal));
            var trail = GameObject.Find("Navigation Trail");
            int prints = trail ? trail.GetComponent<MeshFilter>().sharedMesh.vertexCount / 4 : 0;
            var reading=new Reading{command=done,scene=SceneManager.GetActiveScene().name,phase=state.phase,id=game.LocalId,
                navigationThought=navigation?.Thought, navigationCharge=navigation?.Charge ?? 0f, navigationPrints=prints,
                barracksThought=GameScreen.BarracksSubtitle, barracksScene=(int)state.cutscenePhase,
                barracksWitness=state.cutsceneWitness, barracksDoor=barracksDoor ? barracksDoor.Angle : 0f,
                barracksVideoFrame=film ? film.frame : -1,
                barracksVotes=FloorCutscene.CountVotes(state), barracksCanVote=FloorCutscene.CanVote(state),
                barracksSkipped=state.cutsceneSkipped,
                liftThought=GameScreen.LiftSubtitle, liftDoor=liftDoor ? liftDoor.Angle : 0f,
                cutscenePhysicsPaused=Physics.simulationMode == SimulationMode.Script,
                host=game.IsHost,solo=game.IsSolo,connected=RadioLink.IsConnected,busy=RadioLink.Busy,test=state.test,
                status=RadioLink.Status,message=game.Message,error=error,movingMap=state.transitioning,cinema=ScreenCinema.BlocksInput,
                transport=net && net.TransportManager.Transport ? net.TransportManager.Transport.GetType().Name :
                    RadioLink.IsConnected ? RadioLink.TransportName : "",
                lanStandby=RadioLink.LanStandby,runId=state.runId,hostEpoch=state.hostEpoch,snapshot=state.snapshot,unlocked=game.Unlocked,
                rooms=RadioLink.Rooms.ToArray(),nameConfirmed=GameSettings.Data.nameConfirmed,
                protocol=RadioLink.Protocol,version=Application.version,avatars=views.Select(v=>v.Id).ToArray(),
                cats=views.Select(v => new CatReading { id=v.Id, controllable=v.Controller.enabled,
                    hips=v.GetComponentInChildren<ActorRagdollRig>(true).hips.position,
                    coat=v.GetComponentInChildren<CatAppearance>(true).leftArm.sharedMaterial.name }).ToArray(),
                crew=state.crew,relics=state.items,chat=RadioLink.Chat.ToArray(),voices=voice.ToArray(),floor=state.floor,
                enemies=state.watchers, keyChests=state.keyChests, openDoors=state.openDoors, gateOpen=state.gateOpen, incubatorActive=state.incubatorActive, incubatorPoint=state.incubatorPoint, openedChests=state.openedChests, mimicChestIndex=state.mimicChestIndex,
                finalArtifactTaken=state.finalArtifactTaken,
                slot=state.slot,difficulty=state.difficulty,sockets=state.sockets,delivered=state.delivered,
                exitOpen=state.exitOpen,victory=state.victory,microphone=Array.Exists(devices,Microphone.IsRecording),
                microphoneDevices=devices.Length,captureDevices=devices,captureDevice=Array.Find(devices,Microphone.IsRecording)??"",speaking=RadioLink.SendingVoice,panel=GameScreen.CurrentPage,
                enemy=state.enemyPosition,enemyMode=state.enemyMode};
            string path=Path.Combine(channel,"state.json"), temp=path+".writing";
            try
            {
                File.WriteAllText(temp,JsonUtility.ToJson(reading));
                if(File.Exists(path)) File.Replace(temp,path,null); else File.Move(temp,path);
            }
            catch(IOException){} // The runner will consume the next complete snapshot.
        }
    }
}
