namespace MeowDeep
{
    // The three quick slots are the whole inventory of the local player. Keys 1-3 select a slot;
    // pressing the selected key again returns to empty hands. An artifact always stays in the hands
    // and cannot be put into a slot. Items are names for now, filled later by the shop.
    public static class Hotbar
    {
        public const int Size = 3;
        public const int Hands = 0;
        static readonly string[] slots = new string[Size];

        public static int Selected { get; private set; } = Hands;

        public static string Item(int slot) => slot is >= 1 and <= Size ? slots[slot - 1] : null;

        public static bool Put(string item)
        {
            for (int i = 0; i < Size; i++)
                if (string.IsNullOrEmpty(slots[i])) { slots[i] = item; return true; }
            return false;
        }

        // Returns false when the hands carry an artifact, which blocks the quick slots.
        public static bool Select(int slot, CrewMember local)
        {
            if (slot is < 1 or > Size || local == null || local.hp <= 0) return false;
            if (local.held != 0) { Selected = Hands; return false; }
            Selected = Selected == slot ? Hands : slot;
            return true;
        }

        // A picked-up artifact takes the hands, so the slot selection falls back to them.
        public static void Sync(CrewMember local)
        {
            if (local != null && local.held != 0) Selected = Hands;
        }

        public static void Clear()
        {
            for (int i = 0; i < Size; i++) slots[i] = null;
            Selected = Hands;
        }
    }
}
