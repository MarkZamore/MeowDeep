namespace MeowDeep
{
    public static class Hotbar
    {
        public const int Size = 3, Hands = 0, MaxItemLength = 160;
        static CrewMember preview = new CrewMember();
        static CrewMember Local => Expedition.I ? Expedition.I.State.Find(Expedition.I.LocalId) : preview;

        public static int Selected => Local?.selectedSlot ?? Hands;
        public static string Item(int slot) => slot is >= 1 and <= Size ? Local?.quickSlots[slot - 1] : null;

        public static bool Put(string item) => Put(Local, item);

        public static bool Put(CrewMember actor, string item)
        {
            if (actor == null || string.IsNullOrWhiteSpace(item) || item.Length > MaxItemLength ||
                Expedition.I && (!Expedition.I.IsHost || !RadioLink.CanAdvance ||
                Expedition.I.State.Find(actor.id) != actor)) return false;
            for (int i = 0; i < Size; i++)
            {
                if (!string.IsNullOrEmpty(actor.quickSlots[i])) continue;
                actor.quickSlots[i] = item;
                return true;
            }
            return false;
        }

        public static bool Select(int slot, CrewMember local)
        {
            if (Expedition.I) return Local == local && Expedition.I.ChooseQuickSlot(slot);
            if (local != null) preview = local;
            return Toggle(local, slot);
        }

        internal static int ScrollFrom(int slot, int direction)
        {
            if (slot == Hands) return direction > 0 ? 1 : Size;
            return (slot - 1 + (direction > 0 ? 1 : Size - 1)) % Size + 1;
        }

        internal static bool Toggle(CrewMember actor, int slot)
        {
            if (slot is < 1 or > Size || actor == null || !actor.CanAct) return false;
            if (actor.held != 0) { actor.selectedSlot = Hands; return false; }
            actor.selectedSlot = actor.selectedSlot == slot ? Hands : slot;
            return true;
        }

        public static void Sync(CrewMember local)
        {
            if (!Expedition.I && local != null) preview = local;
            if (local != null && local.held != 0) local.selectedSlot = Hands;
        }

        public static void Clear() => preview = new CrewMember();

        public static int FreeSlot(CrewMember actor)
        {
            if (actor == null) return 0;
            for (int i = 0; i < Size; i++)
                if (string.IsNullOrEmpty(actor.quickSlots[i])) return i + 1;
            return 0;
        }

        internal static bool Valid(string[] slots, int selection, int coins)
        {
            if (slots == null || slots.Length != Size || selection < Hands || selection > Size || coins < 0) return false;
            return System.Array.TrueForAll(slots, item => item == null || item.Length <= MaxItemLength);
        }
    }
}
