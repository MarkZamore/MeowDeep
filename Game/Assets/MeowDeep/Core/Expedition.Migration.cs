using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MeowDeep
{
    public sealed partial class Expedition
    {
        SlotInfo SaveEntry(SlotInfo slot, RunCheckpoint checkpoint) =>
            transferred ? runDisk.SaveTransferred(slot, checkpoint, runDisk == Disk) : runDisk.Save(slot, checkpoint);

        public RunCheckpoint[] RecoveredRuns()
        {
            try { return Array.FindAll(Disk.Recovered(), entry => !Disk.HasVictory(entry.runId)); }
            catch (Exception error) when (StorageFailure(error))
            {
                StorageMessage(error);
                return Array.Empty<RunCheckpoint>();
            }
        }

        public bool SelectRecovered(int slot, string runId, bool replace)
        {
            if (!Guid.TryParseExact(runId, "N", out _)) return false;
            try
            {
                if (Disk.HasVictory(runId)) return false;
                var source = Disk.Recovery(runId).Read(1);
                return source.status == SlotCondition.Active && source.RunId == runId &&
                    Prepare(slot, source.difficulty, false, replace, source);
            }
            catch (Exception error) when (StorageFailure(error)) { StorageMessage(error); return false; }
        }

        void FinishRecoveryCopy(SlotInfo source, string runId)
        {
            // The selected slot already contains a durable copy. A concurrent replacement is preserved.
            try { Disk.Recovery(runId).Wipe(source); }
            catch (Exception error) when (StorageFailure(error)) { StorageMessage(error); }
        }

        SlotInfo MigrationSlot()
        {
            runDisk = Disk;
            SlotInfo available = null;
            for (int offset = 0; offset < 3; offset++)
            {
                int number = (State.slot - 1 + offset) % 3 + 1;
                var existing = runDisk.Read(number);
                if (existing.RunId == State.runId)
                {
                    State.slot = number;
                    return existing;
                }
                if (available == null && existing.Available) available = existing;
            }
            if (available != null)
            {
                State.slot = available.number;
                return available;
            }
            // A guest can become host with all three personal slots occupied.
            runDisk = Disk.Recovery(State.runId);
            return runDisk.Read(1);
        }

        void RebindRun()
        {
            if (State.slot is < 1 or > 3 || !Guid.TryParseExact(State.runId, "N", out _)) return;
            if (Disk.HasVictory(State.runId)) return;
            transferred = true;
            var slot = MigrationSlot();
            if (State.phase == "Dungeon" && State.entry != null && State.entry.Valid())
                entryOnDisk = SaveEntry(slot, State.entry);
        }

        public bool PromoteHost(WorldState checkpoint, string departedHostId)
        {
            if (!active || IsSolo || IsHost || checkpoint == null || checkpoint.crew == null ||
                !checkpoint.MigrationDataValid() || checkpoint.Find(LocalId) == null || checkpoint.hostEpoch < State.hostEpoch ||
                checkpoint.hostEpoch == int.MaxValue || departedHostId == LocalId) return false;
            int previousSceneEpoch = State.sceneEpoch;
            // Transport retains its immutable copy until the next generation commits a new snapshot.
            State = JsonUtility.FromJson<WorldState>(JsonUtility.ToJson(checkpoint));
            ++State.hostEpoch;
            prepared = default;
            State.runPrepared = false;
            IsHost = true;
            var wallet = ReadLocalWallet(LocalId);
            State.Find(LocalId).ImportCoins(wallet.coins, wallet.revision);
            SaveLocalWallet();
            controls.Clear();
            ClearLocalActions();
            shown.Clear();
            entryOnDisk = null;
            try { RebindRun(); }
            catch (Exception error) when (StorageFailure(error)) { StorageMessage(error); }

            bool loadingTarget = waitingForMap && requestedScene == State.scene;
            bool needLoad = SceneManager.GetActiveScene().name != State.scene || previousSceneEpoch != State.sceneEpoch;
            if (!loadingTarget && needLoad) LoadMap(State.scene, State.finale && State.transitioning);
            else if (!loadingTarget && WorldMap.Current && WorldMap.Current.floor == State.floor)
            {
                if (State.transitioning) FillMap(WorldMap.Current);
                else EncounterDirector.For(WorldMap.Current)?.RestoreHost(State);
            }
            RemoveParticipant(departedHostId);
            RecordLocalVictory();
            BroadcastSoon();
            return true;
        }
    }
}
