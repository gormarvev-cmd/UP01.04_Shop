using ExcelDataReader;

namespace Shop;

static class Checks
{
    public static void Run()
    {
        string folder = Directory.CreateTempSubdirectory("ShopTest").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(folder, "Data"));
            foreach (string file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Data")))
                File.Copy(file, Path.Combine(folder, "Data", Path.GetFileName(file)));
            using (var db = new Database(folder))
            {
                void Check(bool success, string operation)
                {
                    if (!success) throw new Exception(operation);
                    Console.WriteLine("OK " + operation);
                }
                Check(db.Products().Count == 30 && db.Products().Sum(p => p.Number("Stock")) == 672, "Каталог и остатки");
                Check(db.Read("SELECT * FROM ProductSizes").Count == 110 && db.Read("SELECT * FROM OrderProducts").Count == 20, "Связи");
                Check(db.Products()[0].Number("Price") == 499000, "Копейки");
                Check(!db.Login("' OR 1=1 --", "invalid") && !db.Staff, "Отказ во входе");
                using var input = File.OpenRead(Path.Combine(folder, "Data", "Копия Tovar.xls"));
                using var book = ExcelReaderFactory.CreateReader(input);
                while (book.Name != "Users" && book.NextResult()) { }
                var accounts = new Dictionary<int, (string login, string password)>();
                book.Read();
                while (book.Read())
                {
                    if (book.IsDBNull(1)) continue;
                    var credentials = (book.GetString(3), book.GetString(4));
                    Check(db.Login(credentials.Item1, credentials.Item2), "Вход пользователя " + book.GetDouble(0));
                    accounts[(int)book.GetDouble(1)] = credentials;
                }
                db.Logout();
                foreach (var product in db.Products())
                {
                    var sizes = db.SizeRows(product.Number("ID"));
                    Check(sizes.Count == 19 && sizes.Where(r => r["Count"] != "").Sum(r => r.Number("Count")) == product.Number("Stock"), "Размеры " + product["Article"]);
                }
                var address = db.Read("SELECT Address FROM PVZs WHERE ID=1").Single()["Address"];
                var delivery = DateTime.Today.AddDays(1).ToString("yyyy-MM-dd");
                try { db.Checkout(address, delivery, new() { { 1, 1 } }); throw new Exception("Заказ без входа"); }
                catch (UnauthorizedAccessException) { }
                var temporary = new List<string>();
                foreach (int role in new[] { 3, 2, 1 })
                {
                    var account = accounts[role];
                    Check(db.Login(account.login, account.password) && db.Admin == (role == 1) && db.Staff == (role != 3), "Роль " + role);
                    if (!db.Admin)
                    {
                        Check(db.OrderRows(null).Count == 30, "Список товаров для заказа");
                        foreach (int invalid in new[] { 0, 999999 })
                        {
                            try { db.Checkout(address, delivery, invalid == 0 ? new() : new() { { 1, invalid } }); throw new Exception("Неверное количество"); }
                            catch (InvalidDataException) { }
                        }
                        var code = db.Checkout(address, delivery, new() { { 1, 1 }, { 2, 2 } });
                        temporary.Add(code);
                        var created = db.Orders().Single(r => r["Code"] == code);
                        Check(created["UserID"] == db.User!["ID"] && created["StatusName"] == "Новый" &&
                            db.OrderRows(created.Number("ID")).Count(r => r["Count"] != "") == 2, "Оформление заказа " + code);
                        if (role == 3)
                        {
                            Check(db.Orders().All(r => r["UserID"] == db.User["ID"]), "Только свои заказы");
                            try { db.OrderRows(1); throw new Exception("Чужой заказ"); }
                            catch (UnauthorizedAccessException) { }
                        }
                        try { db.Delete(true, 1); throw new Exception("Ошибка прав"); }
                        catch (UnauthorizedAccessException) { }
                    }
                }
                var lines = db.OrderRows(1).Where(r => r["Count"] != "").ToDictionary(r => r.Number("ID"), r => (int)r.Number("Count"));
                var quote = Purchase.Calculate(db.Products(), lines);
                Check(quote.Lines[0].Units == 22288 && quote.Lines[0].Cost == 9680.60m, "Цена в рублях и расчёт WSUniversalLib");
                Console.WriteLine($"Заказ 901: {quote.Cost} руб., {quote.Units} усл. ед.");
                Check(quote.Units == 36986 && quote.Cost == 16038.84m, "Итог закупки");
                foreach (var code in temporary) db.Delete(true, db.Orders().Single(r => r["Code"] == code).Number("ID"));
                Check(db.Orders().Count == 10 && db.Orders().Single(r => r["ID"] == "1")["OrderDate"] == DateTime.FromOADate(45715).ToString("yyyy-MM-dd"), "Заказы и даты");
                try { db.Delete(false, 1); throw new Exception("Ошибка удаления"); }
                catch (InvalidOperationException) { }
                void Product(long? id, int count) => db.SaveProduct(id, "TEST", "Тест", "шт.", 12345, "А", "Б", "В", 17, "Описание", "", new() { { 1, count } });
                Product(null, 5);
                Product(31, 8);
                Check(db.Products().Last().Number("Stock") == 8, "Запись товара");
                void Order(long? id, string end) => db.SaveOrder(id, "TEST", "Новый", 1, "Адрес", "2026-01-01", end, new() { { 31, 2 } });
                Order(null, "2026-02-01");
                var existing = db.Orders().Single(r => r["ID"] == "11");
                Check(!existing.ContainsKey("Photo"), "Заказ без поля Photo");
                db.RemoveUnusedPhoto(existing);
                Order(11, "2026-02-02");
                try { Order(11, "2025-01-01"); throw new Exception("Ошибка даты"); }
                catch (Microsoft.Data.Sqlite.SqliteException e) when (e.SqliteErrorCode == 19) { }
                Check(db.Orders().Single(r => r["ID"] == "11")["DeliverDate"] == "2026-02-02", "Изменение заказа и откат");
                db.Delete(true, 11);
                Check(db.Orders().All(r => r["ID"] != "11") && db.Read("SELECT ID FROM OrderProducts WHERE OrderID=11").Count == 0, "Удаление заказа и позиций");
                db.RemoveUnusedPhoto(existing);
                var photo = $"product_{Guid.NewGuid():N}.png";
                var path = Path.Combine(db.Assets, photo);
                File.WriteAllBytes(path, Array.Empty<byte>());
                db.RemoveUnusedPhoto(new Row { ["Photo"] = photo });
                Check(!File.Exists(path), "Очистка фотографии товара");
                db.Delete(false, 31);
                db.Delete(false, 30);
                Check(db.Read("PRAGMA foreign_key_check").Count == 0 && db.Read("PRAGMA integrity_check")[0]["integrity_check"] == "ok", "Целостность БД");
            }
            using var reopened = new Database(folder);
            if (reopened.Products().Count != 29) throw new Exception("Повторный импорт");
            Console.WriteLine("OK Повторный запуск");
        }
        finally { Directory.Delete(folder, true); }
    }
}
