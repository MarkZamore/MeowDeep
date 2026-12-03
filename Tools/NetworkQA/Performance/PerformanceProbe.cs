using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;

namespace MeowDeep
{
    // The isolated QA Player buffers traces in memory until the measurement has ended.
    [DefaultExecutionOrder(2000)]
    public sealed class PerformanceProbe : MonoBehaviour
    {
        [Serializable] sealed class Options { public string role, transport, room, password, region, scene; public int targetFps; }
        struct Sample
        {
            public double t, ms;
            public int phase, revision, rtt, lastInput, remoteLastInput, submitted, replay, gc;
            public Vector3 localAuth, localView, remoteAuth, remoteView, camera;
        }
        struct Arrival { public double t; public int revision, bytes; }
        readonly Sample[] frames = new Sample[16000];
        readonly Arrival[] arrivals = new Arrival[6000];
        static PerformanceProbe active;
        public static int Replays, Submitted;
        static double Clock => (double)Stopwatch.GetTimestamp() / Stopwatch.Frequency;
        string directory;
        Options options;
        Keyboard keyboard;
        bool started, browsing, departed, connected, recording, finished;
        double poll, start, previous;
        int count, received;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-meowPerf");
            if (index < 0 || index + 1 >= args.Length) return;
            var root = new GameObject("QA performance recorder");
            DontDestroyOnLoad(root);
            active = root.AddComponent<PerformanceProbe>();
            active.directory = args[index + 1];
            active.options = JsonUtility.FromJson<Options>(File.ReadAllText(Path.Combine(active.directory, "options.json")));
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            active.keyboard = InputSystem.AddDevice<Keyboard>();
            Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = active.options.targetFps;
        }

        public static void ArrivalObserved(int revision, int bytes)
        {
            if (!active || !active.recording || active.received >= active.arrivals.Length) return;
            active.arrivals[active.received++] = new Arrival { t = Clock - active.start, revision = revision, bytes = bytes };
        }

        void Update()
        {
            if (finished) return;
            if (!recording)
            {
                if (Clock >= poll) { poll = Clock + .2; SetUp(); }
                return;
            }
            double t = Clock - start;
            int phase = Phase(t);
            bool moving = phase == 3 || (options.role == "guest" ? phase == 2 : phase == 1);
            int key = moving ? ((int)(t / 1.25) % 2 == 0 ? 1 : 2) : 0;
            if (Keyboard.current != keyboard) keyboard.MakeCurrent();
            InputSystem.QueueStateEvent(keyboard, key == 0 ? new KeyboardState() : new KeyboardState(key == 1 ? Key.W : Key.S));
        }

        void SetUp()
        {
            var game = Expedition.I;
            if (!game) return;
            if (!started && SceneManager.GetActiveScene().name == "Menu" && !ScreenCinema.BlocksInput)
            {
                started = true;
                GameSettings.ConfirmPlayerName("Perf " + options.role);
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = options.targetFps;
                var mode = options.transport == "lan" ? NetworkMode.Lan : NetworkMode.Internet;
                if (options.role == "solo") game.Solo();
                else if (options.role == "host") RadioLink.Host(mode, options.room, options.password, options.region);
                else { RadioLink.Browse(mode, mode == NetworkMode.Lan ? "127.0.0.1" : options.region); browsing = true; }
            }
            if (browsing)
                foreach (var room in RadioLink.Rooms)
                    if (room.name == options.room) { browsing = false; RadioLink.Join(room, options.password); break; }
            if (!started) return;
            bool partyReady = options.role == "solo" ? game.IsSolo : RadioLink.IsConnected && game.State.crew.Length == 2;
            if (partyReady && game.IsHost && options.scene == "Floor1" && !departed && game.State.scene == "Lobby" &&
                !game.State.transitioning && !ScreenCinema.BlocksInput)
            {
                departed = game.SelectSlot(1, 1, false, true) && game.Depart();
            }
            if (!connected && partyReady && game.State.scene == options.scene && SceneManager.GetActiveScene().name == options.scene &&
                !game.State.transitioning && !ScreenCinema.BlocksInput)
            {
                connected = true;
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = options.targetFps;
                File.WriteAllText(Path.Combine(directory, "ready.txt"), SystemInfo.graphicsDeviceName + " / " +
                    SystemInfo.graphicsDeviceType + " / " + Screen.width + "x" + Screen.height + " / fps cap " + Application.targetFrameRate);
            }
            if (!connected) File.WriteAllText(Path.Combine(directory, "status.txt"), game.State.scene + " / " + RadioLink.Status);
            string go = Path.Combine(directory, "go.txt");
            if (!connected || !File.Exists(go)) return;
            var requested = long.Parse(File.ReadAllText(go), CultureInfo.InvariantCulture);
            if (DateTime.UtcNow.Ticks < requested) return;
            recording = true;
            start = previous = Clock;
            Replays = 0;
        }

        static int Phase(double t) => t < 6 ? 0 : t < 15 ? 1 : t < 24 ? 2 : 3;
        static Vector3 Shown(CrewMember actor)
        {
            if (actor == null) return default;
            var body = ActorStage.Body(actor);
            return body && body.transform.childCount > 0 ? body.transform.GetChild(0).position : actor.position;
        }

        void LateUpdate()
        {
            if (!recording) return;
            double now = Clock;
            var game = Expedition.I;
            var state = game.State;
            var local = state.Find(game.LocalId);
            CrewMember remote = null;
            foreach (var member in state.crew) if (member.id != game.LocalId) { remote = member; break; }
            frames[count++] = new Sample {
                t = now - start, ms = (now - previous) * 1000, phase = Phase(now-start),
                revision = state.snapshot, rtt = RadioLink.Ping, lastInput = local?.lastInput ?? 0,
                remoteLastInput = remote?.lastInput ?? 0,
                submitted = Submitted, replay = Replays, gc = GC.CollectionCount(0),
                localAuth = local?.position ?? default, localView = Shown(local), remoteAuth = remote?.position ?? default,
                remoteView = Shown(remote), camera = ActorStage.PlayerCamera ? ActorStage.PlayerCamera.transform.position : default };
            previous = now;
            Replays = 0;
            if (count < frames.Length && now - start < 33) return;
            recording = false;
            finished = true;
            Save();
        }

        static string Xz(Vector3 p) => F(p.x) + "," + F(p.z);
        static string F(double value) => value.ToString("F6", CultureInfo.InvariantCulture);
        static readonly string[] Names = {"idle","host","guest","both"};
        void Save()
        {
            using (var writer = new StreamWriter(Path.Combine(directory, "frames.csv"), false, Encoding.UTF8))
            {
                writer.WriteLine("t,ms,phase,revision,rtt,lastInput,remoteLastInput,submitted,replay,gc,localAuthX,localAuthZ,localViewX,localViewZ,remoteAuthX,remoteAuthZ,remoteViewX,remoteViewZ,cameraX,cameraZ");
                for (int i = 0; i < count; i++)
                {
                    var f = frames[i];
                    writer.WriteLine(string.Join(",", F(f.t), F(f.ms), Names[f.phase], f.revision, f.rtt, f.lastInput,
                        f.remoteLastInput, f.submitted, f.replay, f.gc, Xz(f.localAuth), Xz(f.localView), Xz(f.remoteAuth), Xz(f.remoteView), Xz(f.camera)));
                }
            }
            using (var writer = new StreamWriter(Path.Combine(directory, "arrivals.csv"), false, Encoding.UTF8))
            {
                writer.WriteLine("t,revision,bytes");
                for (int i = 0; i < received; i++)
                    writer.WriteLine(F(arrivals[i].t) + "," + arrivals[i].revision + "," + arrivals[i].bytes);
            }
            File.WriteAllText(Path.Combine(directory, "done.txt"), count.ToString());
        }
    }
}
