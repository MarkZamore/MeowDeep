using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using UnityEngine;

namespace MeowDeep
{
    public enum SlotCondition { Empty, Active, Finished, Corrupt }

    [Serializable]
    public sealed class EntryHealth
    {
        public string id;
        public int hp;
    }

    [Serializable]
    public sealed class RunCheckpoint
    {
        public int version, floor, difficulty, delivered;
        public string savedUtc;
        public bool finished;
        public EntryHealth[] health;

        public int HealthFor(string id)
        {
            var member = Array.Find(health, value => value.id == id);
            return member == null ? 100 : member.hp;
        }

        public static RunCheckpoint AtEntry(int floor, int difficulty, int delivered, CrewMember[] crew)
        {
            return new RunCheckpoint
            {
                version = 1, floor = floor, difficulty = difficulty, delivered = delivered,
                savedUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
                health = Array.ConvertAll(crew, member => new EntryHealth { id = member.id, hp = member.hp })
            };
        }

        internal bool Valid()
        {
            if (version != 1 || floor < 1 || floor > 5 || difficulty < 1 || difficulty == int.MaxValue ||
                delivered != (1 << (floor - 1)) - 1 || (finished && floor != 5) ||
                health == null || health.Length == 0 || health.Length > 6 ||
                !DateTimeOffset.TryParseExact(savedUtc, "o", CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind, out _))
                return false;
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var member in health)
                if (member == null || string.IsNullOrWhiteSpace(member.id) || !ids.Add(member.id) ||
                    member.hp < 0 || member.hp > 100)
                    return false;
            return true;
        }
    }

    public sealed class SlotInfo
    {
        public int number { get; }
        public SlotCondition status { get; }
        public int floor => checkpoint?.floor ?? 0;
        public int difficulty => checkpoint?.difficulty ?? 0;
        public string savedUtc => checkpoint?.savedUtc ?? "";
        internal readonly string revision;
        internal readonly RunCheckpoint checkpoint;

        internal SlotInfo(int number, SlotCondition status, string revision, RunCheckpoint checkpoint = null)
        {
            this.number = number;
            this.status = status;
            this.revision = revision;
            this.checkpoint = checkpoint;
        }

        public bool SameVersion(SlotInfo other) =>
            other != null && number == other.number && revision == other.revision;
    }

    // The digest belongs to the actual bytes, including damaged data a player agreed to replace.
    public sealed class RunStore
    {
        [Serializable] private sealed class Progress { public int version, unlocked; }

        readonly string directory;
        readonly string mutexName;
        public static string UserData => GameSettings.UserData;
#if UNITY_EDITOR
        public static string TestUserDataOverride { get; set; }
#endif

        public RunStore(string userData, bool test)
        {
            directory = Path.GetFullPath(Path.Combine(userData, test ? "test-runs" : "runs"));
            mutexName = "MeowDeep.Runs." + Digest(Encoding.UTF8.GetBytes(directory.ToUpperInvariant()));
        }

        static string Digest(byte[] bytes)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
        }

        string SlotPath(int number)
        {
            if (number < 1 || number > 3) throw new ArgumentOutOfRangeException(nameof(number));
            return Path.Combine(directory, "slot-" + number + ".json");
        }

        public SlotInfo Read(int number)
        {
            byte[] bytes;
            try
            {
                using (var stream = new FileStream(SlotPath(number), FileMode.Open, FileAccess.Read,
                           FileShare.Read | FileShare.Delete))
                using (var buffer = new MemoryStream())
                {
                    if (stream.Length > 65536)
                    {
                        using (var sha = SHA256.Create())
                        {
                            var oversized = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
                            return new SlotInfo(number, SlotCondition.Corrupt, oversized);
                        }
                    }
                    stream.CopyTo(buffer);
                    bytes = buffer.ToArray();
                }
            }
            catch (FileNotFoundException) { return new SlotInfo(number, SlotCondition.Empty, "empty"); }
            catch (DirectoryNotFoundException) { return new SlotInfo(number, SlotCondition.Empty, "empty"); }

            string revision = Digest(bytes);
            RunCheckpoint result = null;
            try { result = JsonUtility.FromJson<RunCheckpoint>(Encoding.UTF8.GetString(bytes)); }
            catch (ArgumentException) { }
            if (result == null || !result.Valid()) return new SlotInfo(number, SlotCondition.Corrupt, revision);
            return new SlotInfo(number, result.finished ? SlotCondition.Finished : SlotCondition.Active, revision, result);
        }

        public int Unlocked
        {
            get
            {
                string path = Path.Combine(directory, "progress.json");
                if (!File.Exists(path)) return 1;
                Progress progress;
                try { progress = JsonUtility.FromJson<Progress>(File.ReadAllText(path)); }
                catch (ArgumentException) { return 1; }
                return progress != null && progress.version == 1 ? Math.Max(progress.unlocked, 1) : 1;
            }
        }

        static void AtomicWrite(string path, string value)
        {
            var pending = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                var data = Encoding.UTF8.GetBytes(value);
                using (var output = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    output.Write(data, 0, data.Length);
                    output.Flush(true);
                }
                if (File.Exists(path)) File.Replace(pending, path, null);
                else File.Move(pending, path);
            }
            finally { if (File.Exists(pending)) File.Delete(pending); }
        }

        SlotInfo Change(SlotInfo expected, Action change)
        {
            if (expected == null) throw new ArgumentNullException(nameof(expected));
            using (var gate = new Mutex(false, mutexName))
            {
                bool acquired;
                try { acquired = gate.WaitOne(2000); }
                catch (AbandonedMutexException) { acquired = true; }
                if (!acquired) throw new IOException("Хранилище занято. Повторите действие.");
                try
                {
                    if (!expected.SameVersion(Read(expected.number)))
                        throw new IOException("Слот изменился. Выберите его заново.");
                    Directory.CreateDirectory(directory);
                    change();
                    return Read(expected.number);
                }
                finally { gate.ReleaseMutex(); }
            }
        }

        public SlotInfo Save(SlotInfo expected, RunCheckpoint entry)
        {
            if (entry == null || !entry.Valid() || entry.finished) throw new ArgumentException("Некорректная контрольная точка.");
            return Change(expected, () => AtomicWrite(SlotPath(expected.number), JsonUtility.ToJson(entry, true)));
        }

        public SlotInfo Complete(SlotInfo expected)
        {
            if (expected.status == SlotCondition.Finished) return expected;
            if (expected.status != SlotCondition.Active || expected.floor != 5)
                throw new InvalidOperationException("Для победы пройдите пятый этаж.");
            return Change(expected, () =>
            {
                var entry = expected.checkpoint;
                var progress = new Progress { version = 1, unlocked = Math.Max(Unlocked, entry.difficulty + 1) };
                // If interrupted after writing progress, replaying the victory computes the same maximum.
                AtomicWrite(Path.Combine(directory, "progress.json"), JsonUtility.ToJson(progress, true));
                var completed = JsonUtility.FromJson<RunCheckpoint>(JsonUtility.ToJson(entry));
                completed.finished = true;
                completed.savedUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
                AtomicWrite(SlotPath(expected.number), JsonUtility.ToJson(completed, true));
            });
        }

        public void Wipe(SlotInfo expected) => Change(expected, () => File.Delete(SlotPath(expected.number)));
    }
}
