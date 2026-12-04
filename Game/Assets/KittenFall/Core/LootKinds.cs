using System;
using System.Globalization;
using UnityEngine;

namespace MeowDeep
{
    // Describes an item that is not an artifact. To add a new one, append a line to All and put a
    // visual prefab named after `visual` in a Resources/MeowDeep folder. Such items fall, can be dropped
    // with the drop key, thrown with the throw key, and stored in a quick slot as "<kind>:<tag>".
    public readonly struct LootKind
    {
        public readonly string id, caption, visual;
        public readonly float mass, radius;
        public readonly bool box; // The loose body is a cube with edges of 2 * radius instead of a ball.
        public readonly Vector3 size; // When set, the loose body is a box of this size in the visual's axes.
        public readonly float heldPitch; // Tilts the item towards the eyes while it is held in the paws, degrees.
        public readonly float heldYaw; // Turns the item round its up axis in the paws before the tilt, degrees.

        public LootKind(string id, string caption, string visual, float mass, float radius, bool box = false,
            Vector3 size = default, float heldPitch = 0f, float heldYaw = 0f)
        {
            this.id = id;
            this.caption = caption;
            this.visual = visual;
            this.mass = mass;
            this.radius = radius;
            this.box = box || size != Vector3.zero;
            this.size = size != Vector3.zero ? size : Vector3.one * (2f * radius);
            this.heldPitch = heldPitch;
            this.heldYaw = heldYaw;
        }
    }

    public static class LootKinds
    {
        public const string Soul = "soul";
        public const string TestCube = "cube";
        public const string GateKey = "key";
        public const string Lantern = "lantern", Potion = "healing-potion", Club = "stun-club";
        public const int MaxLoose = 32;
        internal const float ItemScale = 1.5f;
        public const int LanternSeconds = 180, ClubHits = 5;
        internal const int LanternUnitsPerSecond = 100;
        const string LanternPrefix = Lantern + ":";

        public static readonly LootKind[] All =
        {
            new LootKind(Soul, "Душа", "Soul", .3f, .13f),
            new LootKind(TestCube, "Тестовый куб", "TestCube", 1f, .12f, true),
            new LootKind(GateKey, "Ключ от решётки", "GateKey", .25f, .06f, size: new Vector3(.25f, .024f, .085f),
                heldPitch: -20f, heldYaw: -100f), // The bit (+x) points ahead, a little towards the crosshair.
            new LootKind(Lantern, "Ручной фонарь", "ShopItems/Lantern", .6f, .14f, size: new Vector3(.19f, .35f, .18f)),
            new LootKind(Potion, "Зелье лечения", "ShopItems/HealingPotion", .25f, .12f, size: new Vector3(.17f, .27f, .14f)),
            new LootKind(Club, "Дубинка", "ShopItems/StunClub", .8f, .20f, size: new Vector3(.12f, .43f, .11f), heldPitch: -12f),
        };

        public static bool Known(string kind) => Array.Exists(All, entry => entry.id == kind);

        // The test cube lies in the lobby to try picking up, dropping and throwing. It never leaves the lobby.
        public static bool LobbyOnly(string slot) => Parse(slot, out var kind, out _) && kind == TestCube;

        // A gate key opens only the gate of the floor where it was found.
        public static bool FloorOnly(string slot) => LobbyOnly(slot) || KeyRules.IsKey(slot, out _);

        public static LootKind Find(string kind)
        {
            foreach (var entry in All) if (entry.id == kind) return entry;
            return All[0];
        }

        public static string Slot(string kind, string tag) => kind + ":" + (tag ?? "");

        // Durable items use their existing tag in both quick slots and loose loot.
        // Empty tags on new items and older saves represent full durability.
        internal static int Remaining(ReadOnlySpan<char> tag, int maximum) => tag.IsEmpty ? maximum :
            int.TryParse(tag, NumberStyles.None, CultureInfo.InvariantCulture, out int value)
                ? Mathf.Clamp(value, 0, maximum) : 0;

        internal static string DurabilityTag(int remaining) => remaining.ToString(CultureInfo.InvariantCulture);

        internal static bool TryLantern(string slot, out int remaining)
        {
            remaining = 0;
            if (slot == null || !slot.StartsWith(LanternPrefix, StringComparison.Ordinal)) return false;
            remaining = Remaining(slot.AsSpan(LanternPrefix.Length), LanternSeconds * LanternUnitsPerSecond);
            return true;
        }

        internal static bool TryDurability(string slot, out int remaining, out int maximum)
        {
            maximum = remaining = 0;
            if (TryLantern(slot, out remaining))
            {
                maximum = LanternSeconds * LanternUnitsPerSecond;
                return true;
            }
            const string clubPrefix = Club + ":";
            if (slot == null || !slot.StartsWith(clubPrefix, StringComparison.Ordinal)) return false;
            maximum = ClubHits;
            remaining = Remaining(slot.AsSpan(clubPrefix.Length), maximum);
            return true;
        }

        internal static void WearInPaws(CrewMember actor, string kind, int remaining)
        {
            actor.quickSlots[actor.selectedSlot - 1] = remaining > 0 ? Slot(kind, DurabilityTag(remaining)) : null;
            if (remaining <= 0) actor.selectedSlot = Hotbar.Hands;
        }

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

        // The stretching paws work only while the paws hold nothing: an item waits in its quick slot meanwhile.
        public static bool PawsEmpty(CrewMember actor) => actor != null && actor.held == 0 && InPaws(actor) == null;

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
