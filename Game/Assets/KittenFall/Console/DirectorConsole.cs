using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.SceneManagement;

namespace MeowDeep
{
    [DefaultExecutionOrder(-900)]
    public sealed partial class DirectorConsole : MonoBehaviour
    {
        public const string CameraHelp = "cam free|stop|exit|list|replay\ncam mark|unmark|go|save|load <имя>\ncam fly A B <сек> | path A,B,C <сек>\ncam follow <id> <behind|side|front> | orbit <id> <угол> <сек>\ncam fov <10-140> | hud on|off | record <имя|status|save|stop>";
        const string ArtifactHelp = "artifact spawn <all|hot|noisy|voice|heavy|flash> | take <вид>\nartifact drop|fuse|exit|unlock|status|clear";
        const string AiHelp = "ai vision|proximity|noise|all <on|off>\nai status";
        const string VoiceHelp = "voice status | say <фраза> | lang <ru|en|kk> | commands";
        const string FloorHelp = "floor <1-5|next|prev|restart|list>";
        const string NoclipHelp = "noclip [on|off|status]";
        const string GodmodeHelp = "godmode [on|off|status]";
        const string BoundsHelp = "bounds [on|off|status]";
        const string HelpTopics = "help [ai|cam|artifact|voice|floor|noclip|godmode|bounds|obj|planned]";
        const string DeveloperOnly = "Нужна роль dev.";
        const string HostOnly = "Действие доступно хосту.";

        static DirectorConsole instance;
        static int swallowed = -1;
        bool open, wasDev, focusField;
        enum Hotkey { Toggle, Escape, Submit }
        readonly bool[] deviceHeld = new bool[3], guiHeld = new bool[3];
        readonly int[] lastPress = { -1, -1, -1 };
        readonly Queue<string> history = new Queue<string>(64);
        string draft = "";
        Vector2 scroll;
        GUIStyle panel, logStyle, header, commandField;
        ShotDirector shots;
        SenseDisplay senses;

        public static bool IsOpen => instance && instance.open;
        public static bool ConsumedFrame => Time.frameCount == swallowed;
        public static bool BlocksInput => IsOpen || ConsumedFrame || instance && instance.shots && instance.shots.Active;
        public static bool HideHud => instance && instance.shots && instance.shots.HideHud;
        public static bool TestRequested => Expedition.I && Expedition.I.TestMode;
        // The speech test room shows the hearing radius of every sound without the developer role.
        public static void ShowNoise(bool on) { if (instance) instance.senses.noise = on; }
        Expedition Game => Expedition.I;
        bool Dev => Game && (Game.State.phase == "Menu" ? Game.TestMode : Game.State.Find(Game.LocalId)?.dev == true);
        bool InWorld => WorldMap.Current && !Game.State.transitioning;
        bool Hunt => Game.State.phase == "Dungeon";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            if (!instance) new GameObject("MeowDeep Director").AddComponent<DirectorConsole>();
        }

        void Awake()
        {
            if (instance) { Destroy(gameObject); return; }
            instance = this;
            DontDestroyOnLoad(gameObject);
            shots = gameObject.AddComponent<ShotDirector>();
            senses = gameObject.AddComponent<SenseDisplay>();
            SceneManager.sceneLoaded += SceneChanged;
        }

        void OnDestroy()
        {
            SceneManager.sceneLoaded -= SceneChanged;
            if (instance == this) instance = null;
        }

        void SceneChanged(Scene scene, LoadSceneMode mode)
        {
            Close();
            shots.ResetForScene();
            senses.Clear();
        }

        void Update()
        {
            if (!Game) return;
            if (!Dev && wasDev) { shots.ResetForScene(); senses.Clear(); }
            wasDev = Dev;
            if (!KeyboardAvailable) { Close(); return; }
            var keyboard = Keyboard.current;
            if (keyboard == null) return;
            ReadDevice(Hotkey.Toggle, keyboard.f10Key);
            ReadDevice(Hotkey.Escape, keyboard.escapeKey);
            ReadDevice(Hotkey.Submit, keyboard.enterKey, keyboard.numpadEnterKey);
        }

        bool KeyboardAvailable => Game && !Game.State.transitioning && !ScreenCinema.BlocksInput &&
            !GameScreen.ChatOpen && Game.State.phase != "Intro" &&
            (Game.State.phase != "Menu" || GameSettings.Data.nameConfirmed);

        void ReadDevice(Hotkey key, ButtonControl first, ButtonControl second = null)
        {
            if (first.wasPressedThisFrame || second?.wasPressedThisFrame == true)
                ProcessKey(key, true, deviceHeld);
            if (!first.isPressed && second?.isPressed != true) deviceHeld[(int)key] = false;
        }

        bool ProcessKey(Hotkey key, bool down, bool[] source)
        {
            int i = (int)key;
            if (!down) { source[i] = false; return open || ConsumedFrame; }
            if (!KeyboardAvailable || key != Hotkey.Toggle && !open) return false;
            // A physical key can reach both the Input System and IMGUI. Share the press until both release.
            bool newPress = !deviceHeld[i] && !guiHeld[i] && lastPress[i] != Time.frameCount;
            source[i] = true;
            if (!newPress) return true;
            lastPress[i] = Time.frameCount;
            switch (key)
            {
                case Hotkey.Toggle:
                    if (open) Close();
                    else { open = true; focusField = true; swallowed = Time.frameCount; }
                    break;
                case Hotkey.Escape: Close(); break;
                case Hotkey.Submit:
                    if (!string.IsNullOrWhiteSpace(draft))
                    {
                        string command = draft;
                        draft = "";
                        Print("> " + command);
                        Print(Execute(command));
                    }
                    focusField = true;
                    break;
            }
            return true;
        }

        internal bool HandleGuiKey(Event current)
        {
            if (current.type != EventType.KeyDown && current.type != EventType.KeyUp) return false;
            bool down = current.type == EventType.KeyDown;
            switch (current.keyCode)
            {
                case KeyCode.F10: return ProcessKey(Hotkey.Toggle, down, guiHeld);
                case KeyCode.Escape: return ProcessKey(Hotkey.Escape, down, guiHeld);
                case KeyCode.Return: case KeyCode.KeypadEnter: return ProcessKey(Hotkey.Submit, down, guiHeld);
                default: return false;
            }
        }

        void OnApplicationFocus(bool focused)
        {
            if (focused) return;
            Array.Clear(deviceHeld, 0, deviceHeld.Length);
            Array.Clear(guiHeld, 0, guiHeld.Length);
        }

        void Close()
        {
            if (!open) return;
            open = false; draft = ""; swallowed = Time.frameCount;
        }

        void OnGUI()
        {
            if (HandleGuiKey(Event.current)) Event.current.Use();
            if (!open) return;
            int oldDepth = GUI.depth;
            GUI.depth = -20000;
            if (panel == null)
            {
                panel = new GUIStyle(GUI.skin.box) { padding = new RectOffset(16, 16, 10, 12) };
                logStyle = new GUIStyle(GUI.skin.label) { font = GameTypography.Font, wordWrap = true, richText = false };
                commandField = new GUIStyle(GUI.skin.textField) { font = GameTypography.Font };
                header = new GUIStyle(logStyle) { fontStyle = FontStyle.Bold };
                header.normal.textColor = new Color(.9f, .78f, .58f);
            }
            try
            {
                var rect = new Rect(8, 8, Mathf.Min(760, Screen.width - 16), Mathf.Min(360, Screen.height - 16));
                GUI.Box(rect, GUIContent.none, panel);
                GUILayout.BeginArea(rect, panel);
                GUILayout.Label("MeowDeep / Консоль     " + Role(), header);
                scroll = GUILayout.BeginScrollView(scroll, GUILayout.ExpandHeight(true));
                foreach (var line in history) GUILayout.Label(line, logStyle);
                GUILayout.EndScrollView();
                GUI.SetNextControlName("MeowDeep.Command");
                draft = GUILayout.TextField(draft, 256, commandField);
                if (focusField && Event.current.type == EventType.Repaint)
                { GUI.FocusControl("MeowDeep.Command"); focusField = false; }
                GUILayout.EndArea();
            }
            finally { GUI.depth = oldDepth; }
        }

        public static void Print(string message)
        {
            if (!instance || string.IsNullOrEmpty(message)) return;
            foreach (string raw in message.Split('\n'))
            {
                string line = RadioLink.Clean(raw);
                if (instance.history.Count == 64) instance.history.Dequeue();
                instance.history.Enqueue(line.Length <= 1024 ? line : line.Substring(0, 1024));
            }
            instance.scroll.y = float.MaxValue;
        }

        public static bool Switch(string s)
        {
            if (string.Equals(s, "on", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(s, "off", StringComparison.OrdinalIgnoreCase)) return false;
            throw new ArgumentException("Укажите on или off.");
        }

        string Role() => (Dev ? "dev" : "user") + " / " +
            (Game && Game.State.test ? "тестовая сессия" : "обычная сессия");

        public static string Execute(string command) => instance ? instance.Dispatch(command) : "Консоль ещё не готова.";

        static string[] Words(string command)
        {
            if (string.IsNullOrWhiteSpace(command) || command.Length > 256) return Array.Empty<string>();
            return command.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
        }

        string Dispatch(string command)
        {
            if (!Game || !RadioLink.CanAdvance || Game.State.transitioning || ScreenCinema.BlocksInput || GameScreen.ChatOpen)
                return "Дождитесь окончания перехода или закройте чат.";
            string[] a = Words(command);
            if (a.Length == 0) return "help";
            string group = a[0].ToLowerInvariant();
            string op = a.Length > 1 ? a[1].ToLowerInvariant() : "";
            try
            {
                switch (group)
                {
                    case "help": return Help(a, op);
                    case "status" when a.Length == 1:
                        return $"Фаза {Game.State.phase}, сцена {Game.State.scene}, сложность {Game.State.difficulty}.";
                    case "players" when a.Length == 1:
                        if (Game.State.crew.Length == 0) return "Состав пуст.";
                        return string.Join("\n", Game.State.crew.OrderBy(p => p.index).Select(p =>
                            $"{p.index + 1}/6  {p.id}  {p.name}  {Mathf.Clamp(p.hp, 0, 100)} HP  {(p.hp <= 0 ? "наблюдает" : "в игре")}"));
                    case "net" when a.Length == 1 || a.Length == 2 && op == "stats":
                        string transport = RadioLink.TransportName;
                        string side = Game.IsSolo ? "соло" : Game.IsHost ? "хост" : RadioLink.IsConnected ? "гость" : "меню";
                        return $"{side} / {transport} / {RadioLink.Protocol} / {1f / Mathf.Max(Time.unscaledDeltaTime, .001f):0} FPS / {RadioLink.Ping} мс";
                    case "role": return ChangeRole(a, op);
                    case "voice": return Voice(a, op, command);
                    case "connect": return Connect(a);
                    case "floor": return Floor(a, op);
                    case "noclip": return Noclip(a, op);
                    case "godmode": return Godmode(a, op);
                    case "obj":
                        if (!Dev) return DeveloperOnly;
                        if (!InWorld) return "Команды объектов доступны в 3D-сцене.";
                        return Objects(a, op);
                    case "bounds":
                        if (!Dev) return DeveloperOnly;
                        if (!InWorld) return "Границы объектов доступны в 3D-сцене.";
                        if (a.Length == 1) senses.bounds = !senses.bounds;
                        else if (a.Length != 2) return BoundsHelp;
                        else if (op != "status") senses.bounds = Switch(op);
                        return senses.bounds ? "Границы объектов включены." : "Границы объектов выключены.";
                    case "cam":
                        if (!Dev) return DeveloperOnly;
                        if (!InWorld) return "Камера доступна в 3D-сцене.";
                        return shots.Command(a);
                    case "ai":
                        if (!Dev || !Game.IsHost) return "Слои ИИ доступны хосту с ролью dev.";
                        if (!InWorld || !Hunt) return "Слои ИИ доступны на этаже.";
                        return Ai(a, op);
                    case "damage":
                    case "artifact":
                    case "coins":
                    case "incubator":
                        if (!Dev) return DeveloperOnly;
                        if (Game.State.phase == "Menu" || Game.IsHost) return WorldCommand(Game.LocalId, a, false);
                        RadioLink.SendConsoleCommand(command);
                        return "Запрос отправлен хосту.";
                    default: return "Неизвестная команда. Введите help.";
                }
            }
            catch (Exception e) { return "Команда отклонена: " + e.Message; }
        }

        string Help(string[] a, string op)
        {
            if (a.Length == 1)
            {
                var text = HelpTopics + " / status / players / net [stats] / role / voice";
                if (Game.State.phase == "Menu") text += " / connect";
                if (Dev)
                {
                    if (InWorld) text += " / cam / bounds / obj" + (Game.IsHost ? " / noclip / godmode" : "");
                    if (InWorld && Game.IsHost && Game.TestMode) text += " / floor";
                    if (Hunt) text += " / damage / artifact / coins <n> / incubator" + (Game.IsHost ? " / ai" : "");
                }
                return text;
            }
            if (a.Length == 2)
            {
                if (op == "ai") return "Хост dev на этаже.\n" + AiHelp;
                if (op == "cam") return "Локальный dev в 3D-сцене.\n" + CameraHelp;
                if (op == "artifact") return "Dev на этаже.\n" + ArtifactHelp;
                if (op == "voice") return "Голосовые команды и микрофон.\n" + VoiceHelp;
                if (op == "floor") return "Хост dev в тестовой сессии. Переход между этажами без записи в слот.\n" + FloorHelp;
                if (op == "noclip") return "Полёт хоста dev сквозь препятствия. Прыжок поднимает, присед опускает.\n" + NoclipHelp;
                if (op == "godmode") return "Защита хоста dev от урона. При падении в яму кот возвращается на безопасную точку.\n" + GodmodeHelp;
                if (op == "bounds") return "Показывает границы ближайших коллайдеров. Жёлтые линии обозначают триггеры.\n" + BoundsHelp;
                if (op == "obj") return "Осмотр и поиск объектов. Хост dev может вернуть подвижный реквизит на место.\n" + ObjectsHelp;
                if (op == "planned") return "cam focus - в разработке.";
            }
            return HelpTopics;
        }

        string Floor(string[] words, string op)
        {
            if (!Dev) return DeveloperOnly;
            if (words.Length == 2 && op == "list")
                return string.Join("\n", GameIdentity.Floors.Skip(1).Select((name, index) => $"{index + 1}. {name}"));
            if (!Game.IsHost) return HostOnly;
            if (!InWorld || Game.State.phase is not ("Lobby" or "Dungeon")) return "Переход доступен из лобби или с этажа.";
            if (!Game.TestMode) return "Включите role dev в главном меню и начните тестовую сессию.";
            if (words.Length != 2) return FloorHelp;
            int current = Game.State.floor;
            int target = op switch
            {
                "next" => current + 1,
                "prev" => current - 1,
                "restart" => current,
                _ => int.TryParse(op, out int number) ? number : 0
            };
            if (target is < 1 or > 5) return FloorHelp;
            return Game.JumpToTestFloor(target, op == "restart")
                ? $"Переход на этаж {target}. {GameIdentity.Floors[target]}."
                : "Переход сейчас недоступен.";
        }

        string Noclip(string[] words, string op)
        {
            if (!Dev) return DeveloperOnly;
            if (!Game.IsHost) return HostOnly;
            var local = Game.State.Find(Game.LocalId);
            if (!InWorld || local?.CanAct != true) return "Noclip доступен живому коту в 3D-сцене.";
            if (words.Length == 1) Game.SetNoclip(local, !local.noclip);
            else if (words.Length != 2) return NoclipHelp;
            else if (op != "status") Game.SetNoclip(local, Switch(op));
            return local.noclip ? "Noclip включён." : "Noclip выключен.";
        }

        string Godmode(string[] words, string op)
        {
            if (!Dev) return DeveloperOnly;
            if (!Game.IsHost) return HostOnly;
            var local = Game.State.Find(Game.LocalId);
            if (!InWorld || local == null || local.hp <= 0) return "Godmode доступен живому коту в 3D-сцене.";
            if (words.Length == 1) local.godmode = !local.godmode;
            else if (words.Length != 2) return GodmodeHelp;
            else if (op != "status") local.godmode = Switch(op);
            return local.godmode ? "Godmode включён." : "Godmode выключен.";
        }

        string ChangeRole(string[] a, string op)
        {
            if (a.Length == 1) return Role();
            bool menu = Game.State.phase == "Menu";
            var local = Game.State.Find(Game.LocalId);
            if (a.Length == 2 && (op == "dev" || op == "user"))
            {
                if (!menu && !Game.IsHost)
                {
                    if (op == "dev") return "Права выдаёт хост.";
                    RadioLink.SendConsoleCommand("role user");
                    return "Запрос отправлен хосту.";
                }
                bool enable = op == "dev";
                if (menu) Game.TestMode = enable;
                if (local != null) local.dev = enable;
                if (!enable)
                {
                    if (Game.IsHost) Game.SetNoclip(local, false);
                    if (local != null) local.godmode = false;
                    foreach (var p in Game.State.crew) p.dev = false;
                    foreach (var p in Game.State.absent) p.dev = false;
                    shots.ResetForScene(); senses.Clear();
                }
                return Role();
            }
            if (a.Length == 3 && (op == "grant" || op == "revoke"))
            {
                if (!Dev || !Game.IsHost || Game.IsSolo) return "Выдать или отозвать права может сетевой хост с ролью dev.";
                var target = Game.State.Find(a[2]);
                if (target == null || target == local) return "Укажите ID подключённого гостя.";
                target.dev = op == "grant";
                return target.id + " / " + (target.dev ? "dev" : "user");
            }
            return "role [dev|user|grant <id>|revoke <id>]";
        }

        string Connect(string[] a)
        {
            if (Game.State.phase != "Menu") return "Подключение доступно из меню.";
            if (a.Length == 2 && IPAddress.TryParse(a[1], out var ip) && ip.AddressFamily == AddressFamily.InterNetwork &&
                a[1].Split('.').Length == 4)
            { RadioLink.JoinLan(GameSettings.Data.playerName, ip.ToString()); Close(); return "Подключение к LAN."; }
            return "connect <IPv4>. Для закрытого лобби введите пароль в меню подключения.";
        }

        // The caller supplies the crew ID bound to the admitted network peer.
        public static string OnRemoteCommand(string authenticatedCrewId, string command)
        {
            var c = instance;
            if (!c || !c.Game || !c.Game.IsHost || c.Game.IsSolo || !RadioLink.CanAdvance || c.Game.State.transitioning ||
                authenticatedCrewId == c.Game.LocalId) return "Запрос недоступен.";
            var actor = c.Game.State.Find(authenticatedCrewId);
            if (actor == null) return "Участник не допущен.";
            string[] a = Words(command);
            if (a.Length == 2 && a[0].Equals("role", StringComparison.OrdinalIgnoreCase) && a[1].Equals("user", StringComparison.OrdinalIgnoreCase))
            { actor.dev = false; return "user"; }
            if (!actor.dev || !c.Dev) return DeveloperOnly;
            try { return c.WorldCommand(authenticatedCrewId, a, true); }
            catch (Exception e) { return "Команда отклонена: " + e.Message; }
        }

        string WorldCommand(string id, string[] a, bool remote)
        {
            if (a.Length == 1 && a[0].Equals("incubator", StringComparison.OrdinalIgnoreCase))
            {
                if (!InWorld || !Hunt) return "Инкубатор ставится на этаже.";
                return Game.CheatIncubator(id);
            }
            if (a.Length < 2) return "Укажите действие или цель.";
            string op = a[1].ToLowerInvariant();
            switch (a[0].ToLowerInvariant())
            {
                case "coins" when a.Length == 2:
                    if (!Hunt || !int.TryParse(a[1], out int coins) || coins < 0 || coins > 9999) return "coins <0-9999> на этаже.";
                    return Game.CheatCoins(id, coins);
                case "damage" when a.Length == 2:
                    if (!Hunt || Game.State.Find(a[1]) == null) return "Ожидается ID участника на этаже.";
                    Game.Damage(a[1], 25);
                    return "Урон применён.";
                case "artifact":
                    if (!InWorld || !Hunt) return "Эта команда доступна на этаже.";
                    if (op == "status" && a.Length == 2)
                    {
                        var s = Game.State;
                        string Mask(int value) => Convert.ToString(value, 2).PadLeft(5, '0');
                        return $"F {Mask(s.floor == 5 ? s.delivered & 15 : 0)}, G {Mask(s.sockets)}, " +
                            $"ключ H {(s.items.Any(p => p.id == 6 && p.active) || s.exitOpen ? "создан" : "ожидает")}, C/D {(s.exitOpen ? "принято/открыто" : "ожидает/закрыто")}";
                    }
                    if (op == "unlock" && a.Length == 2 && Game.State.floor == 5)
                        return Game.CompleteRitual()
                            ? "Ритуал алтаря считается пройденным, последний артефакт на центральном пьедестале."
                            : RitualRules.Awake(Game.State) ? "Ритуал уже пройден." : "Сначала поставьте пять артефактов в алтарь.";
                    if (op == "unlock" && a.Length == 2)
                        return PuzzlePedestal.ReleaseAll(WorldMap.Current.gameObject.scene) > 0
                            ? "Головоломка этажа считается решённой, артефакт можно взять."
                            : "На этаже нет запертого пьедестала.";
                    if (a.Length == 3 && (op == "spawn" || op == "take") ||
                        a.Length == 2 && (op == "drop" || op == "clear" || op == "fuse" || op == "exit"))
                        return Game.CheatArtifact(id, op, a.Length == 3 ? a[2] : "");
                    return ArtifactHelp;
                default: return HostOnly;
            }
        }

        static string Voice(string[] a, string op, string command)
        {
            string language = GameSettings.Language;
            switch (op)
            {
                case "status" when a.Length == 2:
                    return VoiceEar.Status + "\nЯзык " + VoiceLexicon.LanguageName(language) +
                        ", микрофон " + (VoiceEar.MicOpen ? "включён" : "выключен") + $", {VoiceEar.Decibels:0} дБ" +
                        $", шум {VoiceRules.NoiseRadius(VoiceEar.NoiseLevel):0.0} м\n" + RadioKey.Hint();
                case "say" when a.Length >= 3:
                    int start = command.IndexOf(a[1], StringComparison.Ordinal) + a[1].Length;
                    string phrase = command.Substring(start).Trim();
                    var heard = VoiceEar.Simulate(phrase);
                    return heard == VoiceCommand.None ? "Не команда: " + phrase
                        : VoiceLexicon.Caption(heard, language) + " (" + VoiceEar.LastPhrase + ")";
                case "lang" when a.Length == 3 && VoiceLexicon.Known(a[2].ToLowerInvariant()):
                    GameSettings.Data.language = a[2].ToLowerInvariant();
                    GameSettings.Save();
                    return "Язык " + VoiceLexicon.LanguageName(GameSettings.Language);
                case "commands" when a.Length == 2:
                    return string.Join("\n", VoiceLexicon.All().Select(c =>
                        VoiceLexicon.Caption(c, language) + ": " + string.Join(", ", VoiceLexicon.Phrases(c, language))));
                default: return VoiceHelp;
            }
        }

        string Ai(string[] a, string op)
        {
            if (a.Length == 2 && op == "status")
                return $"vision={senses.vision} proximity={senses.proximity} noise={senses.noise} / {Game.State.enemyMode}";
            if (a.Length != 3) return AiHelp;
            bool enabled = Switch(a[2]);
            switch (op)
            {
                case "vision": senses.vision = enabled; break;
                case "proximity": senses.proximity = enabled; break;
                case "noise": senses.noise = enabled; break;
                case "all": senses.vision = senses.proximity = senses.noise = enabled; break;
                default: return AiHelp;
            }
            return op + " " + a[2];
        }
    }
}
