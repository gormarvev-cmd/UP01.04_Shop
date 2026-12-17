using WSUniversalLib;

namespace Shop;

record PurchaseLine(string Article, int Count, decimal Cost, int Units);
record Purchase(List<PurchaseLine> Lines)
{
    public decimal Cost => Lines.Sum(x => x.Cost);
    public long? Units => Lines.Any(x => x.Units < 0) ? null : Lines.Sum(x => (long)x.Units);

    public static Purchase Calculate(IEnumerable<Row> products, Dictionary<long, int> counts)
    {
        if (counts.Count == 0) throw new InvalidDataException("Укажите количество хотя бы у одного товара.");
        var result = new List<PurchaseLine>();
        foreach (var p in products)
        {
            if (!counts.TryGetValue(p.Number("ID"), out int count)) continue;
            if (count < 1) throw new InvalidDataException("Количество должно быть положительным.");
            decimal rubles = p.Number("Price") / 100m;
            int units = Calculation.GetQuantityForOrder(
                checked((int)p.Number("CategoryID")), checked((int)p.Number("SupplierID")),
                count, (float)rubles, p.Number("Discount"));
            decimal price = Math.Round(rubles * (100 - p.Number("Discount")) / 100m, 2, MidpointRounding.AwayFromZero);
            result.Add(new(p["Article"], count, price * count, units));
        }
        if (result.Count != counts.Count) throw new InvalidDataException("Обновите список товаров.");
        return new Purchase(result);
    }
}
