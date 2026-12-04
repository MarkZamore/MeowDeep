using System;
using System.Collections.Generic;

namespace MeowDeep
{
    public static class EncounterRules
    {
        static readonly EnemyKind[][] pools =
        {
            Array.Empty<EnemyKind>(),
            new[] { EnemyKind.Possessed },
            new[] { EnemyKind.Blind, EnemyKind.Mimic },
            new[] { EnemyKind.Blind, EnemyKind.Mimic, EnemyKind.Possessed },
            new[] { EnemyKind.Blind, EnemyKind.Mimic, EnemyKind.Possessed, EnemyKind.Golem },
            new[] { EnemyKind.Blind, EnemyKind.Mimic, EnemyKind.Possessed, EnemyKind.Golem, EnemyKind.RatKing }
        };

        internal static int Limit(int floor, bool finalArtifactTaken) => floor switch
        {
            1 => 1,
            2 or 3 => 2,
            4 => 3,
            5 => finalArtifactTaken ? 4 : 3,
            _ => 0
        };

        // Tests of the descent itself set this so random enemies cannot end a scripted walk.
        // Enemy behaviour has its own tests.
        internal static bool TestDisabled;

        // Reserve the roster before looking for safe spawn points. A failed placement
        // keeps its type and seat through retries, late joins and host migration.
        public static void Fill(WorldState world, int chestCount) => Fill(world, chestCount, null);

        internal static void Fill(WorldState world, int chestCount, IReadOnlyList<int> safeChests)
        {
            if (TestDisabled)
            {
                world.watchers = Array.Empty<WatcherState>();
                world.mimicChestIndex = -1;
                return;
            }
            var roster = world.watchers ?? Array.Empty<WatcherState>();
            int limit = Limit(world.floor, world.finalArtifactTaken);
            if (roster.Length >= limit) return;
            if (roster.Length == 0) world.mimicChestIndex = -1;
            // String.GetHashCode may change across Player processes. Checkpoint resumes
            // must select the same types even after another process opens the run.
            int seed = world.floor * 31 + roster.Length;
            foreach (char c in world.runId ?? "") seed = unchecked(seed * 31 + c);
            var random = new Random(seed);
            var candidates = new List<EnemyKind>(pools[world.floor]);
            foreach (var slot in roster) candidates.Remove(slot.kind);
            if (BarracksFinale.Armed(world)) candidates.Remove(EnemyKind.RatKing);
            chestCount = safeChests?.Count ?? Math.Min(32, chestCount);
            if (chestCount == 0) candidates.Remove(EnemyKind.Mimic);
            var slots = new List<WatcherState>(roster);
            while (slots.Count < limit)
            {
                // All real and disguised chests are visible from the start of the floor.
                if (world.floor == 5 && slots.Count == 3) candidates.Remove(EnemyKind.Mimic);
                if (candidates.Count == 0) break;
                int choice = random.Next(candidates.Count);
                var kind = candidates[choice];
                candidates.RemoveAt(choice);
                if (kind == EnemyKind.Mimic)
                {
                    int chest = random.Next(chestCount);
                    world.mimicChestIndex = safeChests == null ? chest : safeChests[chest];
                }
                slots.Add(new WatcherState { id = slots.Count + 1, kind = kind, disguised = kind == EnemyKind.Mimic });
            }
            world.watchers = slots.ToArray();
        }

        internal static bool Valid(WorldState world)
        {
            if (world.finalArtifactTaken && world.floor != 5 || world.mimicChestIndex < -1 || world.mimicChestIndex >= 32)
                return false;
            var slots = world.watchers;
            // Old checkpoints only stored the primary watcher and its presentation.
            if (slots == null || slots.Length == 0) return true;
            if (slots.Length > Limit(world.floor, world.finalArtifactTaken)) return false;
            int kinds = 0;
            for (int i = 0; i < slots.Length; ++i)
            {
                var slot = slots[i];
                if (slot == null || !slot.Valid() || slot.id != i + 1 || Array.IndexOf(pools[world.floor], slot.kind) < 0)
                    return false;
                int bit = 1 << (int)slot.kind;
                if ((kinds & bit) != 0 || slot.disguised && slot.kind != EnemyKind.Mimic) return false;
                int rats = slot.ratPositions?.Length ?? 0;
                if (rats != (slot.deployed && slot.kind == EnemyKind.RatKing ? 3 : 0)) return false;
                kinds |= bit;
            }
            return ((kinds & (1 << (int)EnemyKind.Mimic)) != 0) == (world.mimicChestIndex >= 0);
        }
    }
}
