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
        public int hp, selectedSlot, coins, coatSelection;
        public string[] quickSlots;

        public void Restore(CrewMember member, bool restoreCoins = true)
        {
            member.hp = hp;
            if (coatSelection > 0) member.color = coatSelection - 1;
            member.quickSlots = quickSlots != null && quickSlots.Length == Hotbar.Size
                ? (string[])quickSlots.Clone() : new string[Hotbar.Size];
            member.selectedSlot = selectedSlot;
            if (restoreCoins) member.coins = coins;
        }
    }

    [Serializable]
    public sealed class RunCheckpoint
    {
        public int version, floor, difficulty, delivered;
        public string savedUtc, runId, soloIncubatorEntry;
        public bool finished, chestGearFound, incubatorActive;
        public EntryHealth[] health;
        public RunTally tally; // Empty in checkpoints saved before the tally existed.

        public int HealthFor(string id)
        {
            var member = Array.Find(health, value => value.id == id);
            return member == null ? 100 : member.hp;
        }

        public void Restore(CrewMember member, bool restoreCoins = true)
        {
            var saved = Array.Find(health, entry => entry.id == member.id);
            if (saved == null) member.hp = 100;
            else saved.Restore(member, restoreCoins);
        }

        public static RunCheckpoint AtEntry(int floor, int difficulty, int delivered, CrewMember[] crew, string runId = null)
        {
            return new RunCheckpoint
            {
                version = 2, floor = floor, difficulty = difficulty, delivered = delivered,
                runId = runId ?? Guid.NewGuid().ToString("N"),
                savedUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
                health = Array.ConvertAll(crew, member => new EntryHealth
                {
                    id = member.id, hp = member.hp, coatSelection = member.color + 1, selectedSlot = member.selectedSlot, coins = member.coins,
                    quickSlots = (string[])member.quickSlots.Clone()
                })
            };
        }

        internal bool Valid()
        {
            if ((version != 1 && version != 2) || (!string.IsNullOrEmpty(runId) && !Guid.TryParseExact(runId, "N", out _)) ||
                floor < 1 || floor > 5 || difficulty < 1 || difficulty == int.MaxValue ||
                delivered != (1 << (floor - 1)) - 1 || (finished && floor != 5) ||
                health == null || health.Length == 0 || health.Length > 256 || tally != null && !tally.Valid() ||
                !DateTimeOffset.TryParseExact(savedUtc, "o", CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind, out _))
                return false;
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var member in health)
                if (member == null || string.IsNullOrWhiteSpace(member.id) || !ids.Add(member.id) ||
                    member.coatSelection is < 0 or > CrewMember.CoatCount || member.hp < 0 || member.hp > 100 ||
                    (version == 2 || member.quickSlots?.Length > 0 || member.selectedSlot != 0 || member.coins != 0) &&
                    !Hotbar.Valid(member.quickSlots, member.selectedSlot, member.coins))
                    return false;
            return true;
        }
    }

    public sealed class SlotInfo
    {
        public int number { get; }
        public SlotCondition status { get; }
        public bool Available => status is SlotCondition.Empty or SlotCondition.Finished;
        public int floor => checkpoint?.floor ?? 0;
        public int difficulty => checkpoint?.difficulty ?? 0;
        public string savedUtc => checkpoint?.savedUtc ?? "";
        internal string RunId => checkpoint == null ? null : string.IsNullOrEmpty(checkpoint.runId)
            ? revision.Substring(0, 32).ToLowerInvariant() : checkpoint.runId;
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
        [Serializable] private sealed class Progress
        {
            public int version = 1, unlocked = 1;
            public string[] wins = Array.Empty<string>();
        }

        readonly string directory;
        readonly string mutexName;
        public static string UserData => RadioLink.ProfileUserData;
#if UNITY_EDITOR
        public static string TestUserDataOverride { get; set; }
#endif

        public RunStore(string userData, bool test) : this(Path.Combine(userData, test ? "test-runs" : "runs")) {}

        RunStore(string root)
        {
            directory = Path.GetFullPath(root);
            mutexName = "MeowDeep.Runs." + Digest(Encoding.UTF8.GetBytes(directory.ToUpperInvariant()));
        }

        internal RunStore Recovery(string runId)
        {
            if (!Guid.TryParseExact(runId, "N", out _)) throw new ArgumentException("Некорректный идентификатор забега.");
            return new RunStore(Path.Combine(directory, "recovered", runId));
        }

        internal RunCheckpoint[] Recovered()
        {
            string root = Path.Combine(directory, "recovered");
            if (!Directory.Exists(root)) return Array.Empty<RunCheckpoint>();
            var available = new List<RunCheckpoint>();
            foreach (var folder in Directory.EnumerateDirectories(root))
            {
                string id = Path.GetFileName(folder);
                if (!Guid.TryParseExact(id, "N", out _)) continue;
                var slot = Recovery(id).Read(1);
                if (slot.status == SlotCondition.Active && slot.checkpoint.runId == id) available.Add(slot.checkpoint);
            }
            available.Sort((a, b) => string.CompareOrdinal(b.savedUtc, a.savedUtc));
            return available.ToArray();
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

        Progress ReadProgress()
        {
            string path = Path.Combine(directory, "progress.json");
            if (!File.Exists(path)) return new Progress();
            Progress progress;
            try { progress = JsonUtility.FromJson<Progress>(File.ReadAllText(path)); }
            catch (ArgumentException error) { throw new IOException("Повреждён личный прогресс.", error); }
            if (progress == null || progress.version != 1 || progress.unlocked < 1)
                throw new IOException("Неизвестный формат личного прогресса.");
            progress.wins ??= Array.Empty<string>();
            return progress;
        }

        [Serializable] internal sealed class Wallet
        {
            public int coins;
            public long revision;
        }

        string WalletPath => Path.Combine(directory, "wallet.json");

        Wallet ReadStoredWallet()
        {
            if (!File.Exists(WalletPath)) return null;
            var wallet = JsonUtility.FromJson<Wallet>(File.ReadAllText(WalletPath));
            if (wallet == null || wallet.coins < 0 || wallet.revision < 0)
                throw new IOException("Некорректный баланс профиля.");
            return wallet;
        }

        internal Wallet ReadWallet(string id, string legacyId) => Locked(() =>
        {
            var stored = ReadStoredWallet();
            if (stored != null) return stored;
            var wallet = new Wallet { revision = 1 };
            string mostRecent = "";
            for (int slot = 1; slot <= 3; slot++)
            {
                var entry = Read(slot).checkpoint;
                if (entry == null || string.CompareOrdinal(entry.savedUtc, mostRecent) <= 0) continue;
                var member = Array.Find(entry.health, saved => saved.id == id || saved.id == legacyId);
                if (member == null) continue;
                wallet.coins = member.coins;
                mostRecent = entry.savedUtc;
            }
            AtomicWrite(WalletPath, JsonUtility.ToJson(wallet, true));
            return wallet;
        });

        internal void SaveWallet(int coins, long revision) => Locked(() =>
        {
            var current = ReadStoredWallet();
            if (current == null || revision > current.revision)
                AtomicWrite(WalletPath, JsonUtility.ToJson(new Wallet { coins = coins, revision = revision }, true));
            return true;
        });

        public int Unlocked => ReadProgress().unlocked;
        public int Victories => ReadProgress().wins.Length;
        internal bool HasVictory(string runId) => Array.IndexOf(ReadProgress().wins, runId) >= 0;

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

        T Locked<T>(Func<T> change)
        {
            using (var gate = new Mutex(false, mutexName))
            {
                bool acquired;
                try { acquired = gate.WaitOne(2000); }
                catch (AbandonedMutexException) { acquired = true; }
                if (!acquired) throw new IOException("Хранилище занято. Повторите действие.");
                try
                {
                    Directory.CreateDirectory(directory);
                    return change();
                }
                finally { gate.ReleaseMutex(); }
            }
        }

        SlotInfo Change(SlotInfo expected, Action change)
        {
            if (expected == null) throw new ArgumentNullException(nameof(expected));
            return Locked(() =>
            {
                if (!expected.SameVersion(Read(expected.number)))
                    throw new IOException("Слот изменился. Выберите его заново.");
                change();
                return Read(expected.number);
            });
        }

        void AddVictory(string runId, int difficulty)
        {
            if (!Guid.TryParseExact(runId, "N", out _) || difficulty < 1 || difficulty == int.MaxValue)
                throw new ArgumentException("Некорректная победа.");
            var progress = ReadProgress();
            if (Array.IndexOf(progress.wins, runId) >= 0) return;
            Array.Resize(ref progress.wins, progress.wins.Length + 1);
            progress.wins[progress.wins.Length - 1] = runId;
            progress.unlocked = Math.Max(progress.unlocked, difficulty + 1);
            AtomicWrite(Path.Combine(directory, "progress.json"), JsonUtility.ToJson(progress, true));
        }

        public void RecordVictory(string runId, int difficulty) =>
            Locked(() => { AddVictory(runId, difficulty); return true; });

        public SlotInfo Save(SlotInfo expected, RunCheckpoint entry)
        {
            if (entry == null || !entry.Valid() || entry.finished) throw new ArgumentException("Некорректная контрольная точка.");
            return Change(expected, () => AtomicWrite(SlotPath(expected.number), JsonUtility.ToJson(entry, true)));
        }

        internal SlotInfo SaveTransferred(SlotInfo expected, RunCheckpoint entry, bool reuseFinished = false)
        {
            if (expected.RunId != entry.runId)
            {
                if (expected.status == SlotCondition.Empty || reuseFinished && expected.Available) return Save(expected, entry);
                throw new IOException("Файл для переданного забега уже занят.");
            }
            if (expected.status == SlotCondition.Active && expected.floor <= entry.floor)
                return Save(expected, entry);
            // The successor can have a newer disk entry than the last snapshot committed by the network.
            var current = Read(expected.number);
            if (!expected.SameVersion(current)) throw new IOException("Слот изменился.");
            return current;
        }

        internal void LoseAtFloor(SlotInfo entry, int floor)
        {
            if (entry.status == SlotCondition.Active && entry.floor <= floor) Wipe(entry);
        }

        public SlotInfo Complete(SlotInfo expected, bool award = true, RunStore personalProgress = null)
        {
            if (expected.status == SlotCondition.Finished) return expected;
            if (expected.status != SlotCondition.Active || expected.floor != 5)
                throw new InvalidOperationException("Для победы пройдите пятый этаж.");
            return Change(expected, () =>
            {
                var entry = expected.checkpoint;
                if (award)
                {
                    string runId = string.IsNullOrEmpty(entry.runId)
                        ? expected.revision.Substring(0, 32).ToLowerInvariant() : entry.runId;
                    if (personalProgress == null || personalProgress == this) AddVictory(runId, entry.difficulty);
                    else personalProgress.RecordVictory(runId, entry.difficulty);
                }
                var completed = JsonUtility.FromJson<RunCheckpoint>(JsonUtility.ToJson(entry));
                completed.finished = true;
                completed.savedUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
                AtomicWrite(SlotPath(expected.number), JsonUtility.ToJson(completed, true));
            });
        }

        public void Wipe(SlotInfo expected) => Change(expected, () => File.Delete(SlotPath(expected.number)));
    }
}
