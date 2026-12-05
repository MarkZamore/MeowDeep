using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace MeowDeep
{
    public sealed partial class Expedition
    {
        RunStore disk, runDisk;
        string creditedVictory;
        double nextAwardRetry;
        bool storeTest, transferred;
        SlotInfo entryOnDisk;
        // This choice belongs to the current host's disk. It is never included in a network snapshot.
        (SlotInfo slot, int difficulty, bool resume, bool replace, SlotInfo recovery) prepared;
        public bool HasPreparedRun => IsHost ? prepared.slot != null : State.runPrepared;
        readonly Dictionary<int, SlotInfo> shown = new Dictionary<int, SlotInfo>();

        RunStore Disk
        {
            get
            {
                if (disk == null || storeTest != State.test)
                {
                    storeTest = State.test;
                    string root = RunStore.UserData;
#if UNITY_EDITOR
                    if (storeTest && !string.IsNullOrEmpty(RunStore.TestUserDataOverride))
                        root = RunStore.TestUserDataOverride;
#endif
                    disk = new RunStore(root, storeTest);
                }
                return disk;
            }
        }

        RunStore.Wallet activeWallet;

        internal RunStore.Wallet ReadLocalWallet(string id)
        {
            if (activeWallet != null) return activeWallet;
            try { return activeWallet = Disk.ReadWallet(id, RadioLink.LegacyInstallationId); }
            catch (Exception error) when (StorageFailure(error) || error is ArgumentException)
            {
                StorageMessage(error);
                return activeWallet = new RunStore.Wallet();
            }
        }

        internal void SaveLocalWallet(CrewMember actor = null)
        {
            actor ??= State.Find(LocalId);
            if (actor == null || actor.id != LocalId || actor != State.Find(LocalId)) return;
            var wallet = ReadLocalWallet(actor.id);
            if (actor.coinRevision <= wallet.revision) return;
            try
            {
                Disk.SaveWallet(actor.coins, actor.coinRevision);
                wallet.coins = actor.coins;
                wallet.revision = actor.coinRevision;
            }
            catch (Exception error) when (StorageFailure(error) || error is ArgumentException) { StorageMessage(error); }
        }

        public int Unlocked
        {
            get
            {
                try { return Disk.Unlocked; }
                catch (Exception error) when (StorageFailure(error)) { StorageMessage(error); return 1; }
            }
        }

        public int Victories
        {
            get
            {
                try { return Disk.Victories; }
                catch (Exception error) when (StorageFailure(error)) { StorageMessage(error); return 0; }
            }
        }

        void RecordLocalVictory()
        {
            if (string.IsNullOrEmpty(State.lastWinId) || State.lastWinId == creditedVictory ||
                Array.IndexOf(State.winners, LocalId) < 0 || Time.unscaledTimeAsDouble < nextAwardRetry) return;
            try
            {
                Disk.RecordVictory(State.lastWinId, State.lastWinDifficulty);
                creditedVictory = State.lastWinId;
            }
            catch (Exception error) when (StorageFailure(error))
            {
                nextAwardRetry = Time.unscaledTimeAsDouble + 5;
                StorageMessage(error);
            }
        }

        static bool StorageFailure(Exception error) =>
            error is IOException || error is UnauthorizedAccessException || error is System.Security.SecurityException;

        void StorageMessage(Exception error)
        {
            Message = "Не удалось записать или прочитать забег. " + error.Message;
            Debug.LogWarning("[MeowDeep] " + Message);
        }

        void ForgetRun()
        {
            prepared = default;
            disk = runDisk = null;
            activeWallet = null;
            transferred = false;
            creditedVictory = null;
            nextAwardRetry = 0;
            entryOnDisk = null;
            shown.Clear();
        }

        public SlotInfo Slot(int number)
        {
            if (number is < 1 or > 3) throw new ArgumentOutOfRangeException(nameof(number));
            if (!shown.TryGetValue(number, out var result))
            {
                try { result = Disk.Read(number); }
                catch (Exception error) when (StorageFailure(error))
                {
                    StorageMessage(error);
                    result = new SlotInfo(number, SlotCondition.Corrupt, "unavailable");
                }
                shown[number] = result;
            }
            return result;
        }

        public bool SelectSlot(int slot, int difficulty, bool resume, bool replace) =>
            Prepare(slot, difficulty, resume, replace, null);

        bool Prepare(int slot, int difficulty, bool resume, bool replace, SlotInfo recovery)
        {
            if (slot is < 1 or > 3 || !CanConfigureRun) return false;
            return ApplySelection(Slot(slot), difficulty, resume, replace, recovery, false);
        }

        bool CanConfigureRun => IsHost && RadioLink.CanAdvance && State.phase == "Lobby" && !State.transitioning;

        public bool Depart()
        {
            if (!CanConfigureRun) return false;
            var choice = prepared;
            if (choice.slot == null)
            {
                try
                {
                    var first = Disk.Read(1);
                    if (first.Available && Disk.Read(2).Available && Disk.Read(3).Available)
                        return ApplySelection(first, 1, false, false, null, true);
                }
                catch (Exception error) when (StorageFailure(error))
                {
                    StorageMessage(error);
                    return false;
                }
                Message = "Сначала выберите забег у верстака.";
                return false;
            }
            prepared = default;
            State.runPrepared = false;
            BroadcastSoon();
            return ApplySelection(choice.slot, choice.difficulty, choice.resume, choice.replace, choice.recovery, true);
        }

        bool ApplySelection(SlotInfo viewed, int difficulty, bool resume, bool replace, SlotInfo recovery, bool depart)
        {
            try
            {
                int slot = viewed.number;
                var current = Disk.Read(slot);
                if (!current.SameVersion(viewed))
                {
                    shown[slot] = current;
                    Message = "Слот изменился. Проверьте его и выберите заново.";
                    return false;
                }
                if (resume && current.status != SlotCondition.Active)
                {
                    Message = "Этот забег нельзя продолжить.";
                    return false;
                }
                if (!resume && !current.Available && !replace)
                {
                    Message = "Подтвердите замену сохранения.";
                    return false;
                }

                if (recovery != null && !recovery.SameVersion(Disk.Recovery(recovery.RunId).Read(1)))
                {
                    Message = "Переданный забег изменился. Выберите его заново.";
                    return false;
                }
                var source = recovery ?? (resume ? current : null);
                RunCheckpoint entry;
                if (source == null)
                {
                    if (difficulty < 1 || difficulty > Disk.Unlocked)
                    {
                        Message = "Эта сложность ещё закрыта.";
                        return false;
                    }
                    entry = RunCheckpoint.AtEntry(1, difficulty, 0, State.crew);
                }
                else
                {
                    entry = JsonUtility.FromJson<RunCheckpoint>(JsonUtility.ToJson(source.checkpoint));
                    entry.runId = source.RunId;
                    BindLocalCheckpointIdentity(entry);
                    if (Array.TrueForAll(State.crew, actor => entry.HealthFor(actor.id) == 0))
                    {
                        Message = "У подключённых участников нет живого персонажа в этой контрольной точке.";
                        return false;
                    }
                }
                if (!depart)
                {
                    prepared = (current, difficulty, resume, replace, recovery);
                    State.runPrepared = true;
                    BroadcastSoon();
                    Message = "Слот " + slot + " выбран. Откройте дверь «Спуск».";
                    return true;
                }
                entryOnDisk = Disk.Save(current, entry);
                runDisk = Disk;
                transferred = false;
                if (recovery != null) FinishRecoveryCopy(recovery, entry.runId);
                State.slot = slot;
                State.runId = entry.runId;
                State.entry = entry;
                State.chestGearFound = entry.chestGearFound;
                State.difficulty = entry.difficulty;
                State.delivered = entry.delivered;
                State.tally = entry.tally?.Copy() ?? new RunTally();
                foreach (var actor in State.crew)
                {
                    entry.Restore(actor, restoreCoins: false);
                    actor.participated = true;
                }
                var absent = new List<CrewMember>();
                foreach (var previous in entry.health)
                {
                    if (State.Find(previous.id) != null) continue;
                    var member = new CrewMember { id = previous.id, participated = true };
                    previous.Restore(member, restoreCoins: false);
                    absent.Add(member);
                }
                State.absent = absent.ToArray();
                Message = "";
                MoveTo("Floor" + entry.floor);
                return true;
            }
            catch (Exception error) when (StorageFailure(error))
            {
                shown.Clear();
                StorageMessage(error);
                return false;
            }
        }

        // State.elevatorVisitors lists the living cats that stand on the lift's wooden deck right now.
        void MarkElevatorVisitors(WorldMap map)
        {
            State.elevatorVisitors ??= Array.Empty<string>();
            int aboard = 0;
            bool changed = false;
            foreach (var actor in State.crew)
            {
                bool inside = actor.hp > 0 && map.StandingOnLift(actor);
                if (inside) aboard++;
                if (inside != Array.IndexOf(State.elevatorVisitors, actor.id) >= 0) changed = true;
            }
            if (!changed && aboard == State.elevatorVisitors.Length) return;
            var riders = new string[aboard];
            aboard = 0;
            foreach (var actor in State.crew)
                if (actor.hp > 0 && map.StandingOnLift(actor)) riders[aboard++] = actor.id;
            State.elevatorVisitors = riders;
            BroadcastSoon();
        }

        // The lift leaves only with the whole living squad inside at once.
        internal static bool AllLivingVisited(CrewMember[] crew, string[] visitors)
        {
            bool living = false;
            foreach (var actor in crew)
            {
                if (actor.hp <= 0) continue;
                living = true;
                if (Array.IndexOf(visitors, actor.id) < 0) return false;
            }
            return living;
        }

        void BindLocalCheckpointIdentity(RunCheckpoint entry)
        {
            string legacyId = RadioLink.LegacyInstallationId;
            if (LocalId == legacyId || Array.Exists(entry.health, actor => actor.id == LocalId)) return;
            var own = Array.Find(entry.health, actor => actor.id == legacyId);
            if (own != null) own.id = LocalId;
        }

        void CheckExit()
        {
            var map = WorldMap.Current;
            if (!RadioLink.CanAdvance || State.transitioning || waitingForMap || !map || map.floor != State.floor ||
                State.floor is < 1 or > 5) return;
            if (State.floor < 5)
            {
                MarkElevatorVisitors(map);
                if (!State.exitOpen || !AllLivingVisited(State.crew, State.elevatorVisitors)) return;
            }
            else if (!State.exitOpen) return;
            try
            {
                if (State.floor == 5)
                {
                    var winners = Array.ConvertAll(Array.FindAll(State.crew, actor => actor.participated), actor => actor.id);
                    if (entryOnDisk != null)
                        runDisk.Complete(entryOnDisk, Array.IndexOf(winners, LocalId) >= 0, Disk);
                    State.winners = winners;
                    State.lastWinId = State.runId;
                    State.lastWinDifficulty = State.difficulty;
                    RecordLocalVictory();
                    State.victory++;
                    ReportRun(true);
                    BackToLobby(true);
                    return;
                }
                int nextFloor = State.floor + 1;
                var members = new List<CrewMember>(State.crew);
                members.AddRange(State.absent);
                var entry = RunCheckpoint.AtEntry(nextFloor, State.difficulty, State.delivered, members.ToArray(), State.runId);
                entry.chestGearFound = State.chestGearFound;
                entry.tally = State.tally.Copy();
                entry.soloIncubatorEntry = State.entry?.soloIncubatorEntry;
                foreach (var survivor in entry.health) if (survivor.hp == 0) survivor.hp = 100;
                if (entryOnDisk != null) entryOnDisk = SaveEntry(entryOnDisk, entry);
                State.entry = entry;
                foreach (var actor in members)
                {
                    actor.hp = entry.HealthFor(actor.id);
                    actor.participated = true;
                }
                MoveTo("Floor" + nextFloor);
            }
            catch (Exception error) when (StorageFailure(error))
            {
                // The slot may belong to a different process now. Return with its contents intact.
                BackToLobby();
                StorageMessage(error);
            }
        }

        // A cat waiting at a paid incubator is still in the run.
        bool NoSurvivors() => Array.TrueForAll(State.crew, member => member.hp == 0 && member.rebirthIn <= 0);

        internal void FallIntoPit(CrewMember actor, Vector3 safeFeet)
        {
            if (!IsHost || !RadioLink.CanAdvance || State.transitioning || actor.hp <= 0) return;
            if (actor.DamageImmune)
            {
                var view = ActorStage.Body(actor);
                view?.Arms?.Release(actor);
                actor.ResetReaction();
                actor.position = safeFeet;
                actor.velocity = Vector3.zero;
                actor.grounded = true;
                view?.Place(safeFeet);
                controls.Remove(actor.id);
                BroadcastSoon();
                return;
            }
            var carried = actor.held > 0 ? Item(actor.held) : null;
            int lastLoot = State.nextLoot;
            DropHeldItem(actor, Vector3.zero);
            SpillLoot(actor, Vector3.zero);
            if (carried != null) ReturnFromPit(carried, safeFeet);
            foreach (var item in State.loot)
                if (item.id > lastLoot) ReturnFromPit(item, safeFeet);
            RemoveSouls(actor.id);
            actor.hp = 0;
            State.tally.falls++;
            ScheduleRebirth(actor);
            controls.Remove(actor.id);
            ActorStage.Body(actor)?.StartDeath(actor, Vector3.zero);
            if (NoSurvivors()) BeginDefeat();
            else CheckExit();
            BroadcastSoon();
        }

        internal void ReturnFromPit(PhysicalItem item, Vector3 feet)
        {
            item.position = feet + Vector3.up * .45f;
            item.velocity = item.spin = Vector3.zero;
            item.toss++;
            BroadcastSoon();
        }

        public void Damage(string id, int amount) => Damage(id, amount, Vector3.zero, 0f);

        // An enemy's strike. A cat that was just bitten, lies knocked down or got up within GetUpGrace is spared.
        public void Bite(string id, int amount, Vector3 hitDirection, float force)
        {
            var actor = State.Find(id);
            if (!IsHost || actor == null || actor.hp == 0 || actor.biteProtection > 0 || !actor.CanAct) return;
            actor.biteProtection = ActorTuning.HitProtection;
            Damage(id, amount, hitDirection, force);
        }

        public void Damage(string id, int amount, Vector3 hitDirection, float force)
        {
            if (!IsHost || !RadioLink.CanAdvance || State.transitioning || FloorCutscene.Playing(State) ||
                amount <= 0 || !Finite(force) ||
                !Finite(hitDirection.x) || !Finite(hitDirection.y) || !Finite(hitDirection.z) ||
                State.phase != "Dungeon") return;
            var actor = State.Find(id);
            if (actor == null || actor.hp == 0 || actor.DamageImmune) return;
            bool wasControllable = actor.CanAct;
            var horizontal = ActorTuning.Horizontal(hitDirection).normalized;
            force = Mathf.Clamp(force, 0f, ActorTuning.MaxKnockbackForce);
            bool impact = force > 0f && horizontal.sqrMagnitude > .01f;
            // A strong blow throws the cat along an arc; a weak one only staggers it on its feet.
            var launch = impact ? ActorTuning.Launch(horizontal, force) : Vector3.zero;
            float lift = Mathf.Min(force * ActorTuning.KnockbackLiftPerForce, ActorTuning.MaxKnockbackLift);
            actor.hitDirection = horizontal;
            actor.hurt = .55f;
            actor.hp = Math.Max(0, actor.hp - amount);
            BroadcastSoon();
            if (actor.hp > 0)
            {
                if (!impact) return;
                if (launch != Vector3.zero)
                {
                    var view = ActorStage.Body(actor);
                    if (!view) return;
                    if (actor.held != 0) DropHeldItem(actor, launch * .45f);
                    actor.reactionDirection = horizontal;
                    actor.fallForward = Vector3.Dot(Quaternion.Euler(0, actor.yaw, 0) * Vector3.forward, horizontal) > 0;
                    actor.emoteTime = 0;
                    view.Launch(actor, launch);
                    controls.Remove(id);
                    return;
                }
                if (!wasControllable) return;
                actor.reaction = CrewReaction.Hit;
                actor.reactionTime = 0;
                actor.reactionDirection = horizontal;
                actor.fallForward = Vector3.Dot(Quaternion.Euler(0, actor.yaw, 0) * Vector3.forward, horizontal) > 0;
                actor.knockback = horizontal * Mathf.Min(force * ActorTuning.KnockbackPerForce, ActorTuning.MaxKnockbackSpeed);
                actor.velocity.y = Mathf.Max(actor.velocity.y, lift);
                actor.emoteTime = 0;
                controls.Remove(id);
                return;
            }
            DropHeldItem(actor, launch * .45f);
            controls.Remove(id);
            if (impact && launch == Vector3.zero) actor.velocity.y = Mathf.Max(actor.velocity.y, lift);
            ActorStage.Body(actor)?.StartDeath(actor, launch);
            State.tally.falls++;
            Fallen(actor, launch);
            if (NoSurvivors()) BeginDefeat();
            else if (State.phase == "Dungeon") CheckExit();
        }

        void BeginDefeat()
        {
            if (State.defeatRemaining < 0) State.defeatRemaining = IsSolo ? 0f : ActorTuning.DefeatDelay;
        }

        public bool CanRestartFloor => IsHost && RadioLink.CanAdvance && State.phase == "Dungeon" &&
            !State.transitioning && !waitingForMap && State.entry?.floor == State.floor;

        public bool RestartFloor()
        {
            if (!CanRestartFloor) return false;
            RestoreFloorEntry(State.entry);
            return true;
        }

        void RestoreFloorEntry(RunCheckpoint entry)
        {
            State.entry = entry;
            State.delivered = entry.delivered;
            State.chestGearFound = entry.chestGearFound;
            foreach (var actor in State.crew)
            {
                if (!Array.Exists(entry.health, saved => saved.id == actor.id))
                {
                    actor.hp = 0;
                    actor.participated = false;
                    continue;
                }
                entry.Restore(actor, restoreCoins: false);
                actor.participated = true;
            }
            foreach (var member in State.absent) entry.Restore(member, restoreCoins: false);
            Message = "";
            MoveTo("Floor" + entry.floor);
        }

        void FinishDefeat()
        {
            var bookmark = ReadIncubatorEntry();
            if (IsSolo && bookmark != null && bookmark.floor < State.floor)
            {
                try
                {
                    bookmark.incubatorActive = true;
                    bookmark.soloIncubatorEntry = JsonUtility.ToJson(bookmark);
                    if (entryOnDisk != null) entryOnDisk = SaveEntry(entryOnDisk, bookmark);
                    RestoreFloorEntry(bookmark);
                    return;
                }
                catch (Exception error) when (StorageFailure(error)) { StorageMessage(error); }
            }
            try { if (entryOnDisk != null) runDisk.LoseAtFloor(entryOnDisk, State.floor); }
            catch (Exception error) when (StorageFailure(error)) { StorageMessage(error); }
            ReportRun(false);
            BackToLobby();
        }

        // Closes the tally of the run into the report every cat opens in the lobby.
        void ReportRun(bool won)
        {
            State.report = new RunReport
            {
                number = (State.report?.number ?? 0) + 1, won = won, difficulty = State.difficulty, floor = State.floor,
                tally = State.tally?.Copy() ?? new RunTally()
            };
            State.tally = new RunTally();
        }

        void BackToLobby(bool finale = false)
        {
            prepared = default;
            State.runPrepared = false;
            foreach (var actor in State.crew) { actor.hp = 100; actor.participated = false; }
            State.absent = Array.Empty<CrewMember>();
            State.runId = "";
            State.entry = null;
            State.chestGearFound = false;
            State.slot = State.delivered = 0;
            State.difficulty = 1;
            entryOnDisk = null;
            shown.Clear();
            MoveTo("Lobby", finale);
        }

    }
}
