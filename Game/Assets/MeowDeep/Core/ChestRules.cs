using System;

namespace MeowDeep
{
    public enum ChestGear { None, Lantern, Potion, Club }

    public static class ChestRules
    {
        public const int PerFloor = 4;
        internal const float KeyGateDistance = 8f;
        const int GearChance = 10; // Percent of real chests. Coins fill the other reward slots.

        static Random Roll(WorldState state, int salt)
        {
            int seed = state.floor * 397 ^ salt;
            foreach (char c in state.runId ?? "") seed = unchecked(seed * 31 + c);
            return new Random(seed);
        }

        internal static void Layout(WorldState state, WorldMap map)
        {
            var gate = FloorDoor.KeyGate(map);
            int candidates = 0;
            for (int i = 0; i < map.chests.Length; i++)
                if (map.chests[i] && (!gate || ActorTuning.Horizontal(map.chests[i].transform.position -
                    gate.transform.position).sqrMagnitude >= KeyGateDistance * KeyGateDistance))
                    candidates |= 1 << i;
            Layout(state, map.chests.Length, candidates);
        }

        internal static void Layout(WorldState state, int count, int candidates = (1 << PerFloor) - 1)
        {
            count = Math.Clamp(count, 0, PerFloor);
            state.chestGear = new ChestGear[count];
            state.keyChestMask = 0;
            if (count == 0) return;
            var choices = new int[count];
            int eligible = 0;
            for (int index = 0; index < count; index++)
                if (index != state.mimicChestIndex && (candidates & (1 << index)) != 0) choices[eligible++] = index;
            var random = Roll(state, 24679);
            for (int i = 0; i < Math.Min(KeyRules.Required(state), eligible); i++)
            {
                int pick = random.Next(i, eligible);
                (choices[i], choices[pick]) = (choices[pick], choices[i]);
                state.keyChestMask |= 1 << choices[i];
            }
        }

        public static int KeyAt(WorldState state, int index)
        {
            if (index is < 0 or >= PerFloor) return -1;
            int bit = 1 << index;
            if ((state.keyChestMask & bit) == 0) return -1;
            return (state.keyChestMask & (bit - 1)) == 0 ? 0 : 1;
        }

        public static bool Opened(WorldState state, int index) => (uint)index < PerFloor &&
            (state.openedChests & (1 << index)) != 0;

        public static string LootKind(ChestGear gear) => gear switch
        {
            ChestGear.Lantern => LootKinds.Lantern,
            ChestGear.Potion => LootKinds.Potion,
            ChestGear.Club => LootKinds.Club,
            _ => null
        };

        public static string AvailableGear(WorldState state, int index) => index >= 0 && index < state.chestGear.Length &&
            (state.claimedChestGear & (1 << index)) == 0 ? LootKind(state.chestGear[index]) : null;

        internal static bool Open(WorldState state, CrewMember actor, int index, Func<string, bool> wakeMimic)
        {
            if (index < 0 || index >= state.chestGear.Length || actor?.CanAct != true || Opened(state, index)) return false;
            if (index == state.mimicChestIndex)
            {
                if (wakeMimic?.Invoke(actor.id) != true) return false;
            }
            else
            {
                int key = KeyAt(state, index);
                if (key >= 0) KeyRules.OpenLid(state, key);
                var random = Roll(state, 93851 + index);
                // Required key chests can pay the guarantee, even when the crew skips every optional chest.
                if ((!state.chestGearFound && state.floor >= 4) || random.Next(100) < GearChance)
                {
                    state.chestGear[index] = (ChestGear)random.Next((int)ChestGear.Lantern, (int)ChestGear.Club + 1);
                    state.chestGearFound = true;
                }
                else if (actor.coins < int.MaxValue) actor.SetCoins(actor.coins + 1);
            }
            state.openedChests |= 1 << index;
            return true;
        }

        internal static bool ClaimGear(WorldState state, CrewMember actor, int index)
        {
            string kind = AvailableGear(state, index);
            int slot = Hotbar.FreeSlot(actor);
            if (kind == null || slot == 0 || !actor.CanAct || !Hotbar.Put(actor, LootKinds.Slot(kind, ""))) return false;
            state.claimedChestGear |= 1 << index;
            if (actor.held == 0) actor.selectedSlot = slot;
            return true;
        }

        internal static bool Valid(WorldState state) => state.chestGear != null && state.chestGear.Length <= PerFloor &&
            Array.TrueForAll(state.chestGear, gear => (uint)gear <= (uint)ChestGear.Club) &&
            (state.keyChestMask & ~((1 << state.chestGear.Length) - 1)) == 0 &&
            (state.mimicChestIndex < 0 || (state.keyChestMask & (1 << state.mimicChestIndex)) == 0) &&
            (state.claimedChestGear & ~state.openedChests) == 0;
    }
}
