namespace MeowDeep
{
    public enum ShopResult { None, Purchased, TooFar, NotEnoughCoins, InventoryFull }

    public readonly struct ShopItem
    {
        public readonly string kind, description;
        public readonly int price;
        public string Name => LootKinds.Find(kind).caption;

        public ShopItem(string kind, string description, int price)
        {
            this.kind = kind;
            this.description = description;
            this.price = price;
        }
    }

    public static class ShopCatalog
    {
        public const string Title = "Магазин";
        public const string Currency = "монет";

        public static readonly ShopItem[] Items =
        {
            // A full clear earns about 17 coins, about 13 before the last shop closes.
            new ShopItem(LootKinds.Lantern, $"Светит в лапах и на земле до {LootKinds.LanternSeconds / 60} мин", 3),
            new ShopItem(LootKinds.Potion, "Восстанавливает до 40 HP", 2),
            new ShopItem(LootKinds.Club, $"Оглушает врага на 2,5 с · {LootKinds.ClubHits} попаданий", 4),
        };

        internal static bool ValidOrder(int order) => order > 0 && order <= Items.Length;

        internal static string FormatPrice(int price)
        {
            var unit = price % 100 is >= 11 and <= 14 ? Currency : (price % 10) switch
            {
                1 => "монета",
                2 or 3 or 4 => "монеты",
                _ => Currency
            };
            return $"{price} {unit}";
        }

        internal static ShopResult Buy(CrewMember actor, ShopItem item)
        {
            if (actor.coins < item.price) return ShopResult.NotEnoughCoins;
            if (!Hotbar.Put(actor, LootKinds.Slot(item.kind, ""))) return ShopResult.InventoryFull;
            actor.SetCoins(actor.coins - item.price);
            return ShopResult.Purchased;
        }

        public static int Coins => Expedition.I ? Expedition.I.State.Find(Expedition.I.LocalId)?.coins ?? 0 : 0;
    }
}
