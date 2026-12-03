using System;

namespace MeowDeep
{
    // Describes an item that is not an artifact. To add a new one, append a line to All and put a
    // visual prefab named after `visual` in a Resources/MeowDeep folder. Such items fall, can be dropped
    // with the drop key, thrown with the interact key, and stored in a quick slot as "<kind>:<tag>".
    public readonly struct LootKind
    {
        public readonly string id, caption, visual;
        public readonly float mass, radius;

        public LootKind(string id, string caption, string visual, float mass, float radius)
        {
            this.id = id;
            this.caption = caption;
            this.visual = visual;
            this.mass = mass;
            this.radius = radius;
        }
    }

    public static class LootKinds
    {
        public const string Soul = "soul";
        public const int MaxLoose = 32;

        public static readonly LootKind[] All =
        {
            new LootKind(Soul, "Душа", "Soul", .3f, .13f),
        };

        public static bool Known(string kind) => Array.Exists(All, entry => entry.id == kind);

        public static LootKind Find(string kind)
        {
            foreach (var entry in All) if (entry.id == kind) return entry;
            return All[0];
        }

        public static string Slot(string kind, string tag) => kind + ":" + (tag ?? "");

        public static bool Parse(string slot, out string kind, out string tag)
        {
            kind = tag = "";
            if (string.IsNullOrEmpty(slot)) return false;
            int split = slot.IndexOf(':');
            if (split <= 0) return false;
            kind = slot.Substring(0, split);
            tag = slot.Substring(split + 1);
            return Known(kind);
        }

        public static string SoulOf(string crewId) => Slot(Soul, crewId);

        public static bool IsSoul(string slot, out string crewId)
        {
            bool soul = Parse(slot, out var kind, out crewId) && kind == Soul && crewId.Length > 0;
            if (!soul) crewId = "";
            return soul;
        }

        // The quick slot item the cat holds in its paws, if any. Artifacts are carried separately.
        public static string InPaws(CrewMember actor)
        {
            if (actor == null || actor.held != 0 || actor.selectedSlot is < 1 or > Hotbar.Size) return null;
            string item = actor.quickSlots[actor.selectedSlot - 1];
            return Parse(item, out _, out _) ? item : null;
        }

        public static string Label(string slot)
        {
            if (!Parse(slot, out var kind, out var tag)) return slot;
            var entry = Find(kind);
            if (kind != Soul) return entry.caption;
            var game = Expedition.I;
            var owner = game ? game.State.Find(tag) ?? Array.Find(game.State.absent, member => member.id == tag) : null;
            return entry.caption + " " + (owner != null ? owner.name : "кота");
        }
    }
}
