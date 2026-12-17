using WSUniversalLib;
using System.Globalization;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var cases = new (int category, int supplier, int count, float price, float discount, int expected)[]
{
    (1, 1, 15, 200, 10, 6217),
    (1, 2, 15, 200, 10, 6242),
    (2, 1, 15, 200, 10, 12163),
    (2, 2, 15, 200, 10, 12212),
    (1, 1, 2, 4990, 3, 22288),
    (1, 1, 1, 99.9f, 0, 230),
    (2, 2, 3, 12.5f, 2.5f, 166),
    (1, 2, 1, 0.01f, 0, 1),
    (1, 1, 1, 300, 100, 0),
    (3, 1, 15, 200, 10, -1),
    (0, 1, 1, 1, 0, -1),
    (1, 3, 1, 1, 0, -1),
    (1, 0, 1, 1, 0, -1),
    (1, 1, 0, 1, 0, -1),
    (1, 1, -1, 1, 0, -1),
    (1, 1, 1, 0, 0, -1),
    (1, 1, 1, -1, 0, -1),
    (1, 1, 1, 50, -0.1f, -1),
    (1, 1, 1, 50, 100.1f, -1),
    (1, 1, 1, float.NaN, 0, -1),
    (1, 1, 1, 1, float.NaN, -1),
    (1, 1, 1, float.PositiveInfinity, 0, -1),
    (1, 1, 1, 1, float.NegativeInfinity, -1),
    (1, 1, int.MaxValue, 1, 0, -1),
    (1, 1, 1, float.MaxValue, 0, -1),
    (1, 1, 1, float.Epsilon, 0, 1)
};

int passed = 0;
Console.WriteLine("category supplier count price discount expected actual result");
foreach (var t in cases)
{
    int actual = Calculation.GetQuantityForOrder(t.category, t.supplier, t.count, t.price, t.discount);
    bool ok = actual == t.expected;
    if (ok) passed++;
    Console.WriteLine($"{t.category} {t.supplier} {t.count} {t.price} {t.discount} {t.expected} {actual} {(ok ? "PASS" : "FAIL")}");
}
Console.WriteLine($"Passed {passed}/{cases.Length}");
return passed == cases.Length ? 0 : 1;
