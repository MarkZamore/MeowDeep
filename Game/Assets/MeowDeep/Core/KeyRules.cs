namespace MeowDeep
{
    // The two key chests of a floor and the gate they unlock. The first use of a closed chest lifts its lid
    // and shows the key inside; the next use puts the key into a free quick slot of that cat. Keys can be
    // dropped, thrown and handed over like any other item. A cat at the gate puts in every key it carries,
    // and the gate opens once it has enough keys for the difficulty. A lost key returns to its chest.
    public static class KeyRules
    {
        public const int Chests = 2, Both = (1 << Chests) - 1;

        public static string Key(int chest) => LootKinds.Slot(LootKinds.GateKey, chest.ToString());

        public static bool IsKey(string slot, out int chest)
        {
            chest = -1;
            if (!LootKinds.Parse(slot, out var kind, out var tag) || kind != LootKinds.GateKey ||
                !int.TryParse(tag, out int index) || index is < 0 or >= Chests) return false;
            chest = index;
            return true;
        }

        static bool Valid(int chest) => chest is >= 0 and < Chests;

        public static bool LidOpen(WorldState state, int chest) => Valid(chest) && (state.keyChestsOpen & (1 << chest)) != 0;
        public static bool Taken(WorldState state, int chest) => Valid(chest) && (state.keyChests & (1 << chest)) != 0;
        public static int Required(WorldState state) => state.difficulty <= 1 ? 1 : Chests;
        public static bool Unlocked(WorldState state) => Count(state.gateKeys) >= Required(state);
        internal static int Count(int mask) => (mask & 1) + ((mask >> 1) & 1);

        // The key lies in the chest and can be seen: the lid is up, or the chest has no lid to lift.
        public static bool KeyShown(WorldState state, int chest, bool lidded) =>
            Valid(chest) && !Taken(state, chest) && (!lidded || LidOpen(state, chest));

        public static bool OpenLid(WorldState state, int chest)
        {
            if (!Valid(chest) || LidOpen(state, chest)) return false;
            state.keyChestsOpen |= 1 << chest;
            return true;
        }

        // The key goes into the first free quick slot, and into the paws when they are empty.
        public static bool Take(WorldState state, CrewMember actor, int chest, bool lidded)
        {
            if (actor == null || !actor.CanAct || !KeyShown(state, chest, lidded)) return false;
            int slot = Hotbar.FreeSlot(actor);
            if (slot == 0) return false;
            actor.quickSlots[slot - 1] = Key(chest);
            if (actor.held == 0) actor.selectedSlot = slot;
            state.keyChests |= 1 << chest;
            return true;
        }

        // Puts every key the cat carries into the gate and returns how many went in.
        public static int Insert(WorldState state, CrewMember actor)
        {
            if (actor == null || !actor.CanAct) return 0;
            int count = 0;
            for (int slot = 0; slot < Hotbar.Size; slot++)
            {
                if (!IsKey(actor.quickSlots[slot], out int chest)) continue;
                actor.quickSlots[slot] = null;
                if (actor.selectedSlot == slot + 1) actor.selectedSlot = Hotbar.Hands;
                state.gateKeys |= 1 << chest;
                count++;
            }
            if (count > 0 && Unlocked(state)) state.gateOpen = true;
            return count;
        }

        public static int Carried(CrewMember actor)
        {
            int count = 0;
            if (actor != null)
                foreach (var item in actor.quickSlots)
                    if (IsKey(item, out _)) count++;
            return count;
        }

        // A key that fell out of the world goes back into its chest, which stays open.
        public static void Return(WorldState state, int chest)
        {
            if (!Valid(chest)) return;
            state.keyChests &= ~(1 << chest);
            state.keyChestsOpen |= 1 << chest;
        }
    }
}
