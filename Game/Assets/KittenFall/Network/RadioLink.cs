using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using UnityEngine;

namespace MeowDeep
{
    [Serializable]
    public sealed class ChatLine { public string sender, name, text; public bool dead; }

    public sealed partial class RadioLink : MonoBehaviour
    {
        const int Capacity = 6;
        static RadioLink self;
        static readonly List<ChatLine> history = new List<ChatLine>(64);
        static readonly Dictionary<string, float> volume = new Dictionary<string, float>();
        static readonly LobbyInfo[] Empty = Array.Empty<LobbyInfo>();

        readonly Dictionary<int, string> roster = new Dictionary<int, string>();
        readonly Dictionary<int, Queue<double>> quotas = new Dictionary<int, Queue<double>>();
        readonly List<int> expired = new List<int>();
        INetworkAdapter wire;
        NetworkIdentity identity;
        Mutex profileReservation;
        string profile, profileBase, profileDirectory, legacyId, identityDirectory, localName, hostId, password, voiceRoom, deferredFailure;
        LobbyInfo room;
        NetworkMode mode;
        bool host, connected, pending, migrating;
        double deadline;

        static double Now => Time.realtimeSinceStartupAsDouble;
        public static bool Busy => self && (self.pending || self.migrating);
        public static bool IsConnected => self && self.connected && !self.migrating;
        public static bool Migrating => self && self.migrating;
        public static bool CanAdvance => !self || (!self.migrating &&
            (!self.host || self.wire is not IAuthorityLease lease || lease.HasAuthorityLease));
        public static string LanStandby => self && self.wire is IAuthorityLease lease ? lease.WitnessedStandby : null;
        public static bool IsInternet => self && self.mode == NetworkMode.Internet;
        public static string TransportName => IsConnected
            ? (IsInternet ? "Photon Fusion Host Mode" : "FishNet / Tugboat IPv4") : "Отключено";
        public static int Ping => self ? self.wire?.Ping ?? 0 : 0;
        public static string Status { get; private set; } = "";
        public static bool SendingVoice => IsConnected && self.wire.Talking;
        static string buildVersion;

        public static string Protocol
        {
            get
            {
                buildVersion ??= CompatibilityVersion(Application.version, Application.buildGUID, Application.isEditor);
                return Expedition.I && Expedition.I.TestMode ? buildVersion + "-test" : buildVersion;
            }
        }

        internal static string CompatibilityVersion(string version, string buildGuid, bool editor)
        {
            if (editor) return "editor-" + version;
            return GameIdentity.IsPrereleaseTag(version) ? version : "build-" + buildGuid;
        }
        public static string LocalId => self ? self.identity?.Id : null;
        public static string HostId => self ? self.hostId : null;
        public static string RoomPassword => self?.password ?? "";
        public static string VoiceRoom => IsConnected ? self.voiceRoom : null;
        public static LobbyInfo CurrentRoom => self ? self.room : null;
        public static IReadOnlyList<LobbyInfo> Rooms => self ? self.wire?.Rooms ?? Empty : Empty;
        public static string InstallationId => self.GetIdentity().Id;
        public static string PeerId(int peer) =>
            IsConnected && self.host && self.roster.TryGetValue(peer, out var id) ? id : null;

        public static IReadOnlyList<ChatLine> Chat
        {
            get
            {
                var session = Expedition.I;
                if (session && session.State.Find(session.LocalId)?.hp > 0) history.RemoveAll(line => line.dead);
                return history;
            }
        }

        public static Transform Avatar(string id)
        {
            var member = Expedition.I?.State.Find(id);
            return member == null ? null : ActorStage.Body(member)?.transform;
        }

        public static bool CanHear(string sender, string receiver)
        {
            if (!IsConnected || sender == receiver) return false;
            var world = Expedition.I.State;
            var from = world.Find(sender);
            var to = world.Find(receiver);
            return from != null && to != null && (from.hp <= 0) == (to.hp <= 0);
        }

        public static float Volume(string id) => id != null && volume.TryGetValue(id, out float v) ? v : 1f;
        public static void SetVolume(string id, float linear)
        {
            if (!string.IsNullOrEmpty(id)) volume[id] = Mathf.Clamp01(linear);
        }

        public static void ReportVoiceStatus(string reason)
        {
            Status = Clean(reason);
            Debug.LogWarning("MeowDeep voice: " + Status);
        }

        public static string Clean(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            var b = new StringBuilder(value.Length);
            foreach (var c in value)
            {
                var cat = char.GetUnicodeCategory(c);
                if (cat == UnicodeCategory.DashPunctuation || "\u00ad\u2043\u2212\u2053\u207b\u208b\u301c\u3030".Contains(c.ToString())) b.Append('-');
                else if (!char.IsControl(c)) b.Append(c);
            }
            return b.ToString().Trim();
        }

        static string Bound(string text, int limit)
        {
            var clean = Clean(text);
            if (clean.Length <= limit) return clean;
            return clean.Substring(0, char.IsHighSurrogate(clean[limit - 1]) ? limit - 1 : limit);
        }

        public static string ProfileUserData => self ? self.GetProfileDirectory() : GameSettings.UserData;

        public static string LegacyInstallationId
        {
            get
            {
                if (!self) return GameSettings.Data.installationId;
                self.GetProfileDirectory();
                return self.legacyId;
            }
        }

        static string LegacyId(string basis, int instance)
        {
            if (instance == 0) return basis;
            using var sha = SHA256.Create();
            var bytes = new byte[16];
            Array.Copy(sha.ComputeHash(Encoding.UTF8.GetBytes(basis + "/" + instance)), bytes, bytes.Length);
            return new Guid(bytes).ToString("D");
        }

        string GetProfileDirectory()
        {
            string root = GameSettings.UserData;
            if (profile == null || profileBase != root)
            {
                // A second Player launched from the same folder owns a distinct persistent identity.
                profileReservation?.Dispose();
                profileBase = root;
                string basis = Guid.Parse(GameSettings.Data.installationId).ToString("D");
                for (int i = 0; ; i++)
                {
                    var mutex = new Mutex(false, @"Local\MeowDeep_" + basis + "_" + i, out bool created);
                    if (created)
                    {
                        profileReservation = mutex;
                        profile = basis + "-" + i;
                        legacyId = LegacyId(basis, i);
                        profileDirectory = i == 0 ? root : Path.Combine(root, "profiles", profile);
                        break;
                    }
                    mutex.Dispose();
                }
            }
            return profileDirectory;
        }

        NetworkIdentity GetIdentity()
        {
            var directory = Path.Combine(GetProfileDirectory(),
                Expedition.I && Expedition.I.TestMode ? "test-network" : "network");
            if (identity != null && identityDirectory == directory) return identity;
            identity?.Dispose();
            identity = null;
            identity = NetworkIdentity.Load(directory, profile);
            identityDirectory = directory;
            return identity;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            if (self) return;
            var obj = new GameObject("MeowDeep Radio");
            DontDestroyOnLoad(obj);
            self = obj.AddComponent<RadioLink>();
        }

        void OnDestroy()
        {
            if (self != this) return;
            Clear();
            identity?.Dispose();
            profileReservation?.Dispose();
            self = null;
        }

        public static string[] LanAddresses()
        {
            try
            {
                return NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up)
                    .SelectMany(n => n.GetIPProperties().UnicastAddresses.Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
                    .Select(a => Clean(n.Name) + "  " + a.Address)).ToArray();
            }
            catch (NetworkInformationException) { return new[] { "Loopback  127.0.0.1" }; }
        }

        public static void Browse(NetworkMode mode, string location = null)
        {
            if (!self || self.pending || self.connected) return;
            try
            {
                if (self.wire == null || self.mode != mode)
                {
                    self.Clear();
                    self.mode = mode;
                    self.wire = NetworkAdapters.Create(mode);
                }
                Status = "";
                self.wire.Browse(location);
            }
            catch (Exception ex) { self.Fail(ex.Message); }
        }

        public static void Host(NetworkMode mode, string roomName, string password, string location = null)
        {
            if (!GameSettings.TryPlayerName(roomName, out var name))
            { Status = "Укажите название комнаты от 1 до 32 символов."; return; }
            self.Open(true, new LobbyInfo
            {
                mode = mode, id = Guid.NewGuid().ToString("N"), name = name, location = location ?? "",
                locked = !string.IsNullOrEmpty(password), capacity = Capacity, players = 1, stage = "Лобби"
            }, password);
        }

        public static void Join(LobbyInfo room, string password)
        {
            if (room == null || string.IsNullOrEmpty(room.id))
            { Status = "Выберите комнату."; return; }
            self.Open(false, room, password);
        }

        public static void JoinLan(string name, string ipv4, string password = "")
        {
            if (!IPAddress.TryParse(ipv4, out var ip) || ip.AddressFamily != AddressFamily.InterNetwork ||
                ip.ToString() != ipv4)
            { Status = "Введите полный IPv4-адрес хоста."; return; }
            Join(new LobbyInfo { mode = NetworkMode.Lan, id = ipv4, location = ipv4 }, password);
        }

        void Open(bool server, LobbyInfo info, string secret)
        {
            if (connected || pending) return;
            if (!GameSettings.TryPlayerName(GameSettings.Data.playerName, out var name))
            { Status = "Укажите имя перед подключением."; return; }
            if (Encoding.UTF8.GetByteCount(secret ?? "") > 64)
            { Status = "Пароль может занимать до 64 байт UTF-8."; return; }
            Clear();
            host = server;
            mode = info.mode;
            localName = name;
            password = secret ?? "";
            room = info;
            pending = true;
            deadline = Now + 45;
            Status = server ? "Создание лобби..." : "Подключение...";
            try
            {
                string id = GetIdentity().Id;
                if (host) PrepareAdmission();
                wire = NetworkAdapters.Create(mode);
                wire.Open(server, info, id);
            }
            catch (Exception ex) { Fail(ex.Message); }
        }

        public static void HostOnline()
        {
            if (!self || !self.pending || !self.host || self.migrating) return;
            self.connected = true;
            self.pending = false;
            self.hostId = LocalId;
            Status = "";
            Expedition.I.HostReady(LocalId, self.localName);
            self.StartVoice();
            Debug.Log("MeowDeep: host ready / " + TransportName);
        }

        void StartVoice()
        {
            if (voiceStarted) return;
            voiceStarted = true;
            try { wire.EnableVoice(); }
            catch (Exception error) { ReportVoiceStatus(error.Message); }
        }

        public static void QueueFailure(string reason)
        {
            if (self && self.wire != null && self.deferredFailure == null)
                self.deferredFailure = string.IsNullOrWhiteSpace(reason) ? "Соединение закрыто." : reason;
        }

        void Fail(string reason)
        {
            bool wasConnected = connected;
            Clear();
            Status = Clean(reason);
            Debug.Log("MeowDeep radio: " + Status);
            if (wasConnected && Expedition.I) Expedition.I.Disconnected(Status);
        }

        public static void Cancel() => Stop();
        public static void Stop() { if (self) self.Clear(); }

        void Clear()
        {
            var previous = wire;
            wire = null;
            connected = pending = host = migrating = false;
            deferredFailure = hostId = password = voiceRoom = null;
            salt = null; roomKey = null; answerNonce = clientNonce = expectedHost = null;
            room = null;
            waiting.Clear(); bindings.Clear(); quotas.Clear(); roster.Clear(); history.Clear();
            previous?.Dispose();
            Status = "";
        }

        void Update()
        {
            if (wire == null) return;
            wire.Tick();
            if (deferredFailure != null) { Fail(deferredFailure); return; }
            if ((pending || migrating) && Now > deadline) { Fail("Время ожидания соединения истекло."); return; }
            if (host && connected && CanAdvance) TickAdmission();
        }
    }
}
