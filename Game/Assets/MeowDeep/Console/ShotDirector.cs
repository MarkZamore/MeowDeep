using System;
using System.Globalization;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MeowDeep
{
    public sealed class ShotDirector : MonoBehaviour
    {
        enum Motion { Gameplay, Still, Free, Flight, Follow, Orbit }
        Motion mode;
        Camera lens;
        CameraRoute route;
        ShotMark[] flight;
        string subject, view;
        float elapsed, orbitArc, orbitYaw, duration, initialFov;
        FootageRecorder recorder;
        public bool Active => mode != Motion.Gameplay;
        public bool HideHud { get; private set; }

        void Awake() => recorder = gameObject.AddComponent<FootageRecorder>();

        public void ResetForScene()
        {
            if (recorder && recorder.Recording) DirectorConsole.Print(recorder.Finish());
            Release();
            route = null;
        }

        void Release()
        {
            if (ownsFov && lens) lens.fieldOfView = initialFov;
            ownsFov = false;
            mode = Motion.Gameplay;
            HideHud = false;
            ActorStage.DirectorActive = false;
        }

        void PrepareCamera()
        {
            lens = ActorStage.PlayerCamera;
            if (!lens) throw new InvalidOperationException("Игровая камера ещё не готова.");
            if (route == null) route = new CameraRoute { layout = CameraRoute.Fingerprint(WorldMap.Current) };
            if (!ownsFov) initialFov = lens.fieldOfView;
        }

        bool ownsFov;
        void Acquire()
        {
            if (Active) return;
            ownsFov = true;
            mode = Motion.Still;
            ActorStage.DirectorActive = true;
        }

        public static float Number(string value)
        {
            if (!float.TryParse(value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ||
                !CameraRoute.Finite(number)) throw new ArgumentException("Ожидается конечное число.");
            return number;
        }

        static float Seconds(string value)
        {
            float s = Number(value);
            if (s <= 0) throw new ArgumentException("Время должно быть положительным.");
            return s;
        }

        public string Command(string[] a)
        {
            if (a.Length == 2 && a[1].Equals("exit", StringComparison.OrdinalIgnoreCase))
            { Release(); return "Игровая камера."; }
            if (a.Length >= 2 && a[1].Equals("record", StringComparison.OrdinalIgnoreCase))
            {
                if (a.Length != 3) return "cam record <имя|status|save|stop>";
                switch (a[2].ToLowerInvariant())
                {
                    case "status": return recorder.Status;
                    case "stop": case "save": return recorder.Finish();
                    default: return recorder.StartTake(a[2]);
                }
            }
            if (a.Length < 2) return DirectorConsole.CameraHelp;
            PrepareCamera();
            switch (a[1].ToLowerInvariant())
            {
                case "free" when a.Length == 2: Acquire(); mode = Motion.Free; return "Свободная камера.";
                case "stop" when a.Length == 2: Acquire(); mode = Motion.Still; return "Кадр зафиксирован.";
                case "hud" when a.Length == 3:
                    HideHud = !DirectorConsole.Switch(a[2]);
                    return HideHud ? "HUD скрыт." : "HUD виден.";
                case "fov" when a.Length == 3:
                    lens.fieldOfView = Mathf.Clamp(Number(a[2]), 10, 140);
                    ownsFov = true;
                    return "Угол обзора " + lens.fieldOfView;
                case "mark" when a.Length == 3:
                    if (!CameraRoute.ValidName(a[2])) return CameraRoute.NameHelp;
                    var old = route.Find(a[2]);
                    if (old == null && route.marks.Count == CameraRoute.Limit) return "Все 128 меток заняты.";
                    if (old != null) route.marks.Remove(old);
                    route.marks.Add(new ShotMark(a[2], lens));
                    return "Метка сохранена.";
                case "unmark" when a.Length == 3:
                    if (!route.marks.Remove(route.Find(a[2]))) return "Метка не найдена.";
                    if (route.lastPath.Any(n => n.Equals(a[2], StringComparison.OrdinalIgnoreCase))) route.lastPath = Array.Empty<string>();
                    return "Метка удалена.";
                case "list" when a.Length == 2:
                    return "Метки: " + string.Join(", ", route.marks.Select(m => m.name)) + "\nМаршрут: " + string.Join(" > ", route.lastPath);
                case "go" when a.Length == 3:
                    var mark = route.Find(a[2]);
                    if (mark == null) return "Метка не найдена.";
                    if (!Move(mark.position, mark.rotation, mark.fov)) return Blocked;
                    Acquire();
                    mode = Motion.Still;
                    return mark.name;
                case "fly" when a.Length == 5:
                    return Fly(new[] { a[2], a[3] }, Seconds(a[4]));
                case "path" when a.Length == 4:
                    var path = a[2].Split(',');
                    if (path.Length < 3) return "cam path A,B,C <сек>";
                    return Fly(path, Seconds(a[3]));
                case "replay" when a.Length == 2:
                    return Fly(route.lastPath, route.seconds);
                case "follow" when a.Length == 4:
                    string angle = a[3].ToLowerInvariant();
                    if (angle != "front" && angle != "side" && angle != "behind") return "cam follow <id> <behind|side|front>";
                    GetSubject(a[2]); Acquire(); subject = a[2]; view = angle; mode = Motion.Follow; return "Сопровождение.";
                case "orbit" when a.Length == 5:
                    var target = GetSubject(a[2]);
                    orbitArc = Number(a[3]); duration = Seconds(a[4]); elapsed = 0;
                    Vector3 offset = lens.transform.position - target.position;
                    orbitYaw = Mathf.Atan2(offset.x, offset.z) * Mathf.Rad2Deg;
                    Acquire(); subject = a[2]; mode = Motion.Orbit; return "Орбита.";
                case "save" when a.Length == 3: route.Save(a[2]); return "Маршрут сохранён.";
                case "load" when a.Length == 3:
                    route = CameraRoute.Load(a[2], CameraRoute.Fingerprint(WorldMap.Current));
                    if (Active) mode = Motion.Still;
                    return "Маршрут загружен.";
                default: return DirectorConsole.CameraHelp;
            }
        }

        CrewMember GetSubject(string id) => Expedition.I.State.Find(id) ?? throw new ArgumentException("Участник не найден.");
        const string Blocked = "Камера остановлена перед препятствием.";
        static bool Solid(Collider c) => c && !c.GetComponentInParent<ActorView>();

        static bool Clear(Vector3 a, Vector3 b)
        {
            const float radius = .07f;
            Vector3 delta = b - a;
            if (delta.sqrMagnitude > .000001f)
                foreach (var hit in Physics.SphereCastAll(a, radius, delta.normalized, delta.magnitude, ~0, QueryTriggerInteraction.Ignore))
                    if (Solid(hit.collider)) return false;
            foreach (var c in Physics.OverlapSphere(b, radius, ~0, QueryTriggerInteraction.Ignore))
                if (Solid(c)) return false;
            return true;
        }

        bool Move(Vector3 position, Quaternion rotation, float fov)
        {
            if (!Clear(lens.transform.position, position)) return false;
            lens.transform.SetPositionAndRotation(position, rotation);
            lens.fieldOfView = fov;
            return true;
        }

        string Fly(string[] names, float seconds)
        {
            if (names == null || names.Length < 2 || names.Length > CameraRoute.Limit) return "Маршрут должен содержать от 2 до 128 меток.";
            var stops = names.Select(route.Find).ToArray();
            if (Array.Exists(stops, s => s == null)) return "Одна из меток отсутствует.";
            var previous = lens.transform.position;
            for (int i = 0; i < stops.Length - 1; i++)
            {
                int samples = Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(stops[i].position, stops[i + 1].position) / .15f), 8, 256);
                for (int j = 0; j <= samples; j++)
                {
                    CameraRoute.Sample(stops, (i + (float)j / samples) / (stops.Length - 1), out var p, out _, out _);
                    if (!Clear(previous, p)) return Blocked;
                    previous = p;
                }
            }
            Acquire();
            flight = stops; duration = seconds; elapsed = 0; route.lastPath = names; route.seconds = seconds;
            Move(stops[0].position, stops[0].rotation, stops[0].fov);
            mode = Motion.Flight;
            return "Пролёт запущен.";
        }

        void LateUpdate()
        {
            if (!Active || !lens || DirectorConsole.IsOpen || DirectorConsole.ConsumedFrame || GameScreen.OverlayOpen) return;
            float dt = Time.unscaledDeltaTime;
            if (mode == Motion.Free)
            {
                var keys = Keyboard.current;
                if (keys == null) return;
                var mouse = Mouse.current?.delta.ReadValue() ?? Vector2.zero;
                var angles = lens.transform.eulerAngles;
                var rotation = Quaternion.Euler(Mathf.Clamp(Mathf.DeltaAngle(0, angles.x) - mouse.y * .12f, -89, 89), angles.y + mouse.x * .12f, 0);
                var move = new Vector3((keys.dKey.isPressed ? 1 : 0) - (keys.aKey.isPressed ? 1 : 0),
                    (keys.spaceKey.isPressed ? 1 : 0) - (keys.ctrlKey.isPressed ? 1 : 0),
                    (keys.wKey.isPressed ? 1 : 0) - (keys.sKey.isPressed ? 1 : 0));
                var displacement = (rotation * new Vector3(move.x, 0, move.z) + Vector3.up * move.y).normalized * (keys.shiftKey.isPressed ? 10 : 3.5f) * dt;
                lens.transform.rotation = rotation;
                Move(lens.transform.position + displacement, rotation, lens.fieldOfView);
            }
            else if (mode == Motion.Flight)
            {
                elapsed += dt;
                CameraRoute.Sample(flight, elapsed / duration, out var p, out var r, out var f);
                if (!Move(p, r, f)) { mode = Motion.Still; DirectorConsole.Print(Blocked); }
                else if (elapsed >= duration) mode = Motion.Still;
            }
            else if (mode == Motion.Follow || mode == Motion.Orbit)
            {
                var target = Expedition.I.State.Find(subject);
                if (target == null) { mode = Motion.Still; DirectorConsole.Print("Цель покинула игру."); return; }
                var center = target.position + Vector3.up * .9f;
                elapsed += dt;
                float yaw = mode == Motion.Orbit ? orbitYaw + orbitArc * Mathf.Clamp01(elapsed / duration) :
                    target.yaw + (view == "side" ? 90 : view == "behind" ? 180 : 0);
                var destination = center + Quaternion.Euler(0, yaw, 0) * Vector3.forward * 2.2f + Vector3.up * .45f;
                var ray = destination - center;
                foreach (var hit in Physics.SphereCastAll(center, .08f, ray.normalized, ray.magnitude, ~0, QueryTriggerInteraction.Ignore))
                    if (Solid(hit.collider) && hit.distance < Vector3.Distance(center, destination))
                        destination = center + ray.normalized * Mathf.Max(.05f, hit.distance - .02f);
                if (!Move(destination, Quaternion.LookRotation(center - destination), lens.fieldOfView))
                { mode = Motion.Still; DirectorConsole.Print(Blocked); }
                else if (mode == Motion.Orbit && elapsed >= duration) mode = Motion.Still;
            }
        }
    }
}
