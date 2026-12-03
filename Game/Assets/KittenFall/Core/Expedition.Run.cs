using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace MeowDeep
{
    public sealed partial class Expedition
    {
        sealed class LaunchChoice
        {
            public SlotInfo viewed;
            public int difficulty;
            public bool resume;
        }

        RunStore disk;
        bool storeTest, labFromMenu;
        SlotInfo entryOnDisk;
        LaunchChoice chosen;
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

        public int Unlocked
        {
            get
            {
                try { return Disk.Unlocked; }
                catch (Exception error) when (StorageFailure(error)) { StorageMessage(error); return 1; }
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
            disk = null;
            entryOnDisk = null;
            shown.Clear();
            chosen = null;
            labFromMenu = false;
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

        public bool SelectSlot(int slot, int difficulty, bool resume, bool replace)
        {
            if (!IsHost || State.phase != "Lobby" || State.transitioning || slot is < 1 or > 3) return false;
            try
            {
                var viewed = Slot(slot);
                var current = Disk.Read(slot);
                if (!current.SameVersion(viewed))
                {
                    shown[slot] = current;
                    chosen = null;
                    State.slot = 0;
                    Message = "Слот изменился. Проверьте его и выберите заново.";
                    return false;
                }
                if (resume && current.status != SlotCondition.Active)
                {
                    Message = "Этот забег нельзя продолжить.";
                    return false;
                }
                if (!resume && current.status != SlotCondition.Empty && !replace)
                {
                    Message = "Подтвердите замену сохранения.";
                    return false;
                }
                int selected = resume ? current.difficulty : difficulty;
                if (selected < 1 || (!resume && selected > Disk.Unlocked))
                {
                    Message = "Эта сложность ещё закрыта.";
                    return false;
                }
                chosen = new LaunchChoice { viewed = current, resume = resume, difficulty = selected };
                State.slot = slot;
                State.difficulty = selected;
            }
            catch (Exception error) when (StorageFailure(error)) { StorageMessage(error); return false; }
            // The run starts at once with everyone who is in the lobby at this moment.
            return BeginRun();
        }

        bool BeginRun()
        {
            var launch = chosen;
            if (launch == null) return false;
            try
            {
                SlotInfo current = Disk.Read(launch.viewed.number);
                if (!launch.viewed.SameVersion(current))
                    throw new IOException("Слот изменился. Выберите его заново.");
                var entry = launch.resume ? current.checkpoint :
                    RunCheckpoint.AtEntry(1, launch.difficulty, 0, State.crew);
                if (launch.resume && Array.TrueForAll(State.crew, actor => entry.HealthFor(actor.id) == 0))
                {
                    Message = "У подключённых участников нет живого персонажа в этой контрольной точке.";
                    chosen = null;
                    State.slot = 0;
                    return false;
                }
                entryOnDisk = launch.resume ? current : Disk.Save(current, entry);
                State.slot = current.number;
                State.difficulty = entry.difficulty;
                State.delivered = entry.delivered;
                foreach (var actor in State.crew) actor.hp = entry.HealthFor(actor.id);
                chosen = null;
                Message = "";
                MoveTo("Floor" + entry.floor);
                return true;
            }
            catch (Exception error) when (StorageFailure(error))
            {
                StorageMessage(error);
                shown.Clear();
                entryOnDisk = null;
                chosen = null;
                State.slot = 0;
                return false;
            }
        }

        internal static bool AllLivingAtExit(CrewMember[] crew, Vector3 exit)
        {
            bool any = false;
            foreach (var actor in crew)
            {
                if (actor.hp == 0) continue;
                any = true;
                var offset = actor.position - exit;
                if (!actor.CanAct || !actor.grounded || Mathf.Abs(offset.x) > 1.35f || Mathf.Abs(offset.z) > 1.35f ||
                    Mathf.Abs(offset.y) > .30f)
                    return false;
            }
            return any;
        }

        void CheckExit()
        {
            if (!State.exitOpen || State.transitioning || WorldMap.Current == null ||
                !AllLivingAtExit(State.crew, WorldMap.Current.exit)) return;
            try
            {
                if (State.floor == 5)
                {
                    if (entryOnDisk != null) Disk.Complete(entryOnDisk);
                    State.victory++;
                    BackToLobby(true);
                    return;
                }
                int nextFloor = State.floor + 1;
                var entry = RunCheckpoint.AtEntry(nextFloor, State.difficulty, State.delivered, State.crew);
                foreach (var survivor in entry.health) if (survivor.hp == 0) survivor.hp = 100;
                if (entryOnDisk != null) entryOnDisk = Disk.Save(entryOnDisk, entry);
                foreach (var actor in State.crew) actor.hp = entry.HealthFor(actor.id);
                MoveTo("Floor" + nextFloor);
            }
            catch (Exception error) when (StorageFailure(error))
            {
                // The slot may belong to a different process now. Return with its contents intact.
                BackToLobby();
                StorageMessage(error);
            }
        }

        bool NoSurvivors() => Array.TrueForAll(State.crew, member => member.hp == 0);

        readonly Dictionary<string, double> protection = new Dictionary<string, double>();
        double defeatAt;

        public void Damage(string id, int amount) => Damage(id, amount, Vector3.zero, 0f);

        public void Damage(string id, int amount, Vector3 hitDirection, float force)
        {
            if (!IsHost || State.transitioning || amount <= 0 || !Finite(force) ||
                !Finite(hitDirection.x) || !Finite(hitDirection.y) || !Finite(hitDirection.z) ||
                (State.phase != "Dungeon" && State.phase != "Lab")) return;
            var actor = State.Find(id);
            if (actor == null || actor.hp == 0) return;
            double now = Time.timeAsDouble;
            if (amount == 25)
            {
                if (protection.TryGetValue(id, out double until) && now < until) return;
                protection[id] = now + ActorTuning.HitProtection;
            }
            bool wasControllable = actor.CanAct;
            var horizontal = ActorTuning.Horizontal(hitDirection).normalized;
            force = Mathf.Clamp(force, 0f, ActorTuning.MaxKnockbackForce);
            bool impact = force > 0f && horizontal.sqrMagnitude > .01f;
            float lift = Mathf.Min(force * ActorTuning.KnockbackLiftPerForce, ActorTuning.MaxKnockbackLift);
            actor.hitDirection = horizontal;
            actor.hurt = .55f;
            actor.hp = Math.Max(0, actor.hp - amount);
            BroadcastSoon();
            if (actor.hp > 0)
            {
                if (!wasControllable || !impact) return;
                actor.reaction = force >= ActorTuning.KnockdownThreshold ? CrewReaction.Fall : CrewReaction.Hit;
                actor.reactionTime = 0;
                actor.reactionDirection = horizontal;
                actor.fallForward = Vector3.Dot(Quaternion.Euler(0, actor.yaw, 0) * Vector3.forward, horizontal) > 0;
                actor.knockback = horizontal * Mathf.Min(force * ActorTuning.KnockbackPerForce, ActorTuning.MaxKnockbackSpeed);
                actor.velocity.y = Mathf.Max(actor.velocity.y, lift);
                actor.emoteTime = 0;
                controls.Remove(id);
                return;
            }
            Drop(id);
            controls.Remove(id);
            if (impact) actor.velocity.y = Mathf.Max(actor.velocity.y, lift);
            ActorStage.Body(actor)?.StartDeath(actor, horizontal);
            if (NoSurvivors()) BeginDefeat();
            else if (State.phase == "Dungeon") CheckExit();
        }

        void BeginDefeat()
        {
            if (defeatAt <= 0) defeatAt = Time.timeAsDouble + ActorTuning.DefeatDelay;
        }

        void FinishDefeat()
        {
            if (State.phase == "Lab") { ResetLab(); return; }
            try { if (entryOnDisk != null) Disk.Wipe(entryOnDisk); }
            catch (Exception error) when (StorageFailure(error)) { StorageMessage(error); }
            BackToLobby();
        }

        void BackToLobby(bool finale = false)
        {
            foreach (var actor in State.crew) actor.hp = 100;
            State.slot = State.delivered = 0;
            State.difficulty = 1;
            entryOnDisk = null;
            chosen = null;
            shown.Clear();
            MoveTo("Lobby", finale);
        }

        public void EnterLab()
        {
            if (State.phase == "Menu")
            {
                if (!TestMode) return;
                RadioLink.Stop();
                StartHost(GameSettings.Data.installationId, GameSettings.Data.playerName, true);
                labFromMenu = true;
            }
            else if (!(IsHost && State.phase == "Lobby" && TestMode && !State.transitioning)) return;
            State.delivered = 15;
            foreach (var member in State.crew) member.hp = 100;
            MoveTo("Lab");
        }

        public void ResetLab()
        {
            if (!IsHost || State.phase != "Lab" || State.transitioning || WorldMap.Current == null) return;
            State.delivered = 15;
            State.sockets = 0;
            State.exitOpen = false;
            foreach (var member in State.crew) { member.hp = 100; member.held = 0; }
            controls.Clear();
            protection.Clear();
            carryTimers.Clear();
            MoveTo("Lab");
        }

        public void ExitLab()
        {
            if (!IsHost || State.phase != "Lab") return;
            if (labFromMenu || directPreview) Leave();
            else BackToLobby();
        }
    }
}
