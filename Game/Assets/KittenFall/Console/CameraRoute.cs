using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace MeowDeep
{
    [Serializable]
    public sealed class ShotMark
    {
        public string name;
        public Vector3 position;
        public Quaternion rotation;
        public float fov;

        public ShotMark() {}
        public ShotMark(string name, Camera camera)
        {
            this.name = name;
            position = camera.transform.position;
            rotation = camera.transform.rotation;
            fov = camera.fieldOfView;
        }

        public bool Valid => CameraRoute.ValidName(name) && CameraRoute.Finite(position) &&
            CameraRoute.Finite(fov) && fov >= 10 && fov <= 140 &&
            Mathf.Abs(Quaternion.Dot(rotation, rotation) - 1f) < .01f;
    }

    [Serializable]
    public sealed class CameraRoute
    {
        public const int Limit = 128;
        public const string NameHelp = "Имя должно содержать от 1 до 40 букв, цифр, дефисов или подчёркиваний.";
        public string layout;
        public List<ShotMark> marks = new List<ShotMark>();
        public string[] lastPath = Array.Empty<string>();
        public float seconds = 1;

        public static bool ValidName(string value) => !string.IsNullOrEmpty(value) && value.Length <= 40 &&
            value.All(c => char.IsLetterOrDigit(c) || c == '-' || c == '_');

        public static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
        public static bool Finite(Vector3 v) => Finite(v.x) && Finite(v.y) && Finite(v.z);

        public ShotMark Find(string name) => marks.Find(m => string.Equals(name, m.name, StringComparison.OrdinalIgnoreCase));

        public static string Fingerprint(WorldMap world)
        {
            var data = new StringBuilder(world.gameObject.scene.name);
            void Vector(Vector3 v)
            {
                data.Append('|').Append(v.x.ToString("R", CultureInfo.InvariantCulture)).Append(',')
                    .Append(v.y.ToString("R", CultureInfo.InvariantCulture)).Append(',')
                    .Append(v.z.ToString("R", CultureInfo.InvariantCulture));
            }
            foreach (var list in new[] { world.spawns, world.parts, world.sockets, world.patrol })
            {
                data.Append('/');
                foreach (var p in list) Vector(p);
            }
            Vector(world.cube); Vector(world.enemy); Vector(world.key); Vector(world.exit); Vector(world.handIn);
            using var hash = SHA256.Create();
            return world.gameObject.scene.name + "/" + BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(data.ToString())));
        }

        public bool IsValid(string expected) =>
            layout == expected && marks != null && marks.Count <= Limit && marks.All(m => m != null && m.Valid) &&
            marks.Select(m => m.name).Distinct(StringComparer.OrdinalIgnoreCase).Count() == marks.Count &&
            lastPath != null && lastPath.Length <= Limit && lastPath.Length != 1 && lastPath.All(n => Find(n) != null) &&
            Finite(seconds) && seconds > 0;

        static string Filename(string name)
        {
            if (!ValidName(name)) throw new ArgumentException(NameHelp);
            string folder = Path.Combine(GameSettings.UserData, "footage", "cameras");
            Directory.CreateDirectory(folder);
            return Path.Combine(folder, "route-" + name + ".json");
        }

        public void Save(string name)
        {
            string target = Filename(name), stage = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(stage, JsonUtility.ToJson(this, true), new UTF8Encoding(false));
                if (File.Exists(target)) File.Replace(stage, target, null);
                else File.Move(stage, target);
            }
            finally { if (File.Exists(stage)) File.Delete(stage); }
        }

        public static CameraRoute Load(string name, string expected)
        {
            string file = Filename(name);
            if (new FileInfo(file).Length > 131072) throw new InvalidDataException("Слишком большой файл маршрута.");
            var route = JsonUtility.FromJson<CameraRoute>(File.ReadAllText(file));
            if (route == null || !route.IsValid(expected))
                throw new InvalidDataException("Раскладка сцены или данные меток не совпадают.");
            return route;
        }

        public static void Sample(ShotMark[] stops, float progress, out Vector3 position, out Quaternion rotation, out float fov)
        {
            float step = Mathf.Clamp01(progress) * (stops.Length - 1);
            int i = Mathf.Min(Mathf.FloorToInt(step), stops.Length - 2);
            float t = step - i;
            var a = stops[i];
            var b = stops[i + 1];
            if (stops.Length == 2) position = Vector3.Lerp(a.position, b.position, t);
            else
            {
                var before = stops[Mathf.Max(0, i - 1)].position;
                var after = stops[Mathf.Min(stops.Length - 1, i + 2)].position;
                Vector3 v0 = (b.position - before) * .5f, v1 = (after - a.position) * .5f;
                float tt = t * t, ttt = tt * t;
                position = (2 * ttt - 3 * tt + 1) * a.position + (ttt - 2 * tt + t) * v0
                    + (3 * tt - 2 * ttt) * b.position + (ttt - tt) * v1;
            }
            rotation = Quaternion.Slerp(a.rotation, b.rotation, t);
            fov = Mathf.Lerp(a.fov, b.fov, t);
        }
    }
}
