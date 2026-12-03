using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MeowDeep
{
    public sealed partial class Expedition
    {
        static string CheckpointId(SlotInfo slot) => string.IsNullOrEmpty(slot.checkpoint.runId)
            ? slot.revision.Substring(0, 32).ToLowerInvariant() : slot.checkpoint.runId;

        public RunCheckpoint[] RecoveredRuns()
        {
            try { return Disk.Recovered(); }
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
                var source = Disk.Recovery(runId).Read(1);
                if (source.status != SlotCondition.Active || source.checkpoint.runId != runId ||
                    !SelectSlot(slot, 1, false, replace)) return false;
                chosen.resume = true;
                chosen.difficulty = source.difficulty;
                chosen.recovered = source;
                State.resumeSelected = true;
                State.runId = runId;
                State.difficulty = source.difficulty;
                State.entry = source.checkpoint;
                return true;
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
                if (existing.status == SlotCondition.Active && CheckpointId(existing) == State.runId &&
                    State.entry != null && existing.floor <= State.entry.floor)
                {
                    State.slot = number;
                    return existing;
                }
                if (available == null && existing.status == SlotCondition.Empty) available = existing;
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
            var slot = MigrationSlot();
            if (State.phase == "Lobby")
                chosen = new LaunchChoice { viewed = slot, resume = State.resumeSelected, difficulty = State.difficulty };
            else if (State.phase == "Dungeon" && State.entry != null && State.entry.Valid())
                entryOnDisk = runDisk.Save(slot, State.entry);
        }

        public bool PromoteHost(WorldState checkpoint, string departedHostId)
        {
            if (!active || IsSolo || IsHost || checkpoint == null || checkpoint.crew == null ||
                checkpoint.Find(LocalId) == null || checkpoint.hostEpoch < State.hostEpoch ||
                checkpoint.hostEpoch == int.MaxValue || departedHostId == LocalId) return false;
            int previousSceneEpoch = State.sceneEpoch;
            // Transport retains its immutable copy until the next generation commits a new snapshot.
            State = JsonUtility.FromJson<WorldState>(JsonUtility.ToJson(checkpoint));
            ++State.hostEpoch;
            IsHost = true;
            controls.Clear();
            shown.Clear();
            chosen = null;
            entryOnDisk = null;
            try { RebindRun(); }
            catch (Exception error) when (StorageFailure(error)) { StorageMessage(error); }

            bool loadingTarget = waitingForMap && requestedScene == State.scene;
            bool needLoad = SceneManager.GetActiveScene().name != State.scene || previousSceneEpoch != State.sceneEpoch;
            if (!loadingTarget && needLoad) LoadMap(State.scene, State.finale && State.transitioning);
            else if (!loadingTarget && WorldMap.Current && WorldMap.Current.floor == State.floor)
            {
                if (State.transitioning) FillMap(WorldMap.Current);
                else if (WatcherBrain.Current) WatcherBrain.Current.Restore(State);
            }
            Depart(departedHostId);
            RecordLocalVictory();
            BroadcastSoon();
            return true;
        }
    }
}
