namespace MeowDeep
{
    // Placeholder lobby shop. To add goods, append a line to Items: new ShopItem("Name", price).
    // Purchases are not wired to a currency yet; the panel lists the goods and their prices.
    public readonly struct ShopItem
    {
        public readonly string name;
        public readonly int price;
        public ShopItem(string name, int price) { this.name = name; this.price = price; }
    }

    public static class ShopCatalog
    {
        public const string Title = "Магазин";
        public const string Currency = "монет";

        public static readonly ShopItem[] Items =
        {
            new ShopItem("Предмет 1", 10),
            new ShopItem("Предмет 2", 25),
            new ShopItem("Предмет 3", 50),
        };

        // No coins are earned yet. Replace this with the crew's wallet when the economy exists.
        public static int Coins => 0;
    }
}
