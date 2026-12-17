using Microsoft.Data.Sqlite;
using ExcelDataReader;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Shop;

sealed class Row : Dictionary<string, string>
{
    public long Number(string column) => long.Parse(this[column], CultureInfo.InvariantCulture);
}

sealed class Database : IDisposable
{
    readonly SqliteConnection connection;
    SqliteTransaction? transaction;
    public string Assets { get; }
    public Row? User { get; private set; }
    public bool Admin => User?["RoleName"] == "Администратор";
    public bool Staff => Admin || User?["RoleName"] == "Менеджер";

    public Database(string directory)
    {
        Assets = Path.Combine(directory, "Assets");
        Directory.CreateDirectory(Assets);
        connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(directory, "shop.db"),
            ForeignKeys = true,
            Pooling = false
        }.ToString());
        connection.Open();
        if (Read("SELECT name FROM sqlite_master WHERE type='table' AND name='Products'").Count == 0)
            Import(Path.Combine(directory, "Data"));
    }

    public void Dispose() => connection.Dispose();

    SqliteCommand Command(string sql, params object[] args)
    {
        var cmd = connection.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandText = sql;
        for (int i = 0; i < args.Length; i++) cmd.Parameters.AddWithValue("@p" + i, args[i]);
        return cmd;
    }

    void Execute(string sql, params object[] args)
    {
        using var cmd = Command(sql, args);
        cmd.ExecuteNonQuery();
    }

    public List<Row> Read(string sql, params object[] args)
    {
        using var cmd = Command(sql, args);
        using var reader = cmd.ExecuteReader();
        var rows = new List<Row>();
        while (reader.Read())
        {
            var row = new Row();
            for (int i = 0; i < reader.FieldCount; i++)
                row.Add(reader.GetName(i), reader.IsDBNull(i) ? "" : reader.GetString(i));
            rows.Add(row);
        }
        return rows;
    }

    void Atomic(Action action)
    {
        using var tx = connection.BeginTransaction();
        transaction = tx;
        try { action(); tx.Commit(); }
        finally { transaction = null; }
    }

    static byte[] Hash(string password, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(password, salt, 100000, HashAlgorithmName.SHA256, 32);

    public bool Login(string login, string password)
    {
        User = null;
        var row = Read("SELECT u.*, RoleName FROM Users u JOIN Roles r ON r.ID=u.RoleID WHERE Login=@p0", login).SingleOrDefault();
        if (row == null) return false;
        var parts = row["Password"].Split('.');
        if (!CryptographicOperations.FixedTimeEquals(Hash(password, Convert.FromHexString(parts[0])), Convert.FromHexString(parts[1]))) return false;
        row.Remove("Password");
        User = row;
        return true;
    }

    public void Logout() => User = null;

    // Read every sheet first. Its position in the workbook need not match FK order.
    void Import(string directory)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        using var file = File.OpenRead(Path.Combine(directory, "Копия Tovar.xls"));
        using var book = ExcelReaderFactory.CreateReader(file);
        var sheets = new Dictionary<string, List<object[]>>();
        do
        {
            var rows = sheets[book.Name] = new();
            while (book.Read())
            {
                object[] values = new object[book.FieldCount];
                book.GetValues(values);
                if (values.Any(v => v != null)) rows.Add(values);
            }
        } while (book.NextResult());

        Atomic(() =>
        {
            Execute(File.ReadAllText(Path.Combine(directory, "schema.sql")));
            foreach (string table in "Roles Users PVZs Statuses Categories Manufacturers Suppliers Types Sizes Products ProductSizes Orders OrderProducts".Split())
            {
                var columns = Read($"PRAGMA table_info({table})");
                if (!sheets.TryGetValue(table, out var rows) || rows.Count < 2 ||
                   !columns.Select(c => c["name"]).SequenceEqual(rows[0].Select(v => v?.ToString()?.Trim())))
                    throw new InvalidDataException($"Проверьте заголовки и данные листа {table}.");
                string parameters = string.Join(",", columns.Select((_, i) => "@p" + i));
                for (int r = 1; r < rows.Count; r++)
                {
                    var values = rows[r];
                    try
                    {
                        for (int i = 0; i < columns.Count; i++)
                        {
                            var v = values[i];
                            var name = columns[i]["name"];
                            string text = Convert.ToString(v, CultureInfo.InvariantCulture) ?? "";
                            if (name != "Photo" && string.IsNullOrWhiteSpace(text)) throw new InvalidDataException(name);
                            if (name == "Password")
                            {
                                var salt = RandomNumberGenerator.GetBytes(16);
                                values[i] = Convert.ToHexString(salt) + "." + Convert.ToHexString(Hash(text, salt));
                            }
                            else if (name is "OrderDate" or "DeliverDate")
                                values[i] = (v is DateTime d ? d : DateTime.FromOADate(Convert.ToDouble(v))).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                            else if (name == "Price") values[i] = decimal.ToInt64(decimal.Round(Convert.ToDecimal(v) * 100, 0, MidpointRounding.AwayFromZero));
                            else if (columns[i]["type"] == "INTEGER") values[i] = long.Parse(text, CultureInfo.InvariantCulture);
                            else if (columns[i]["type"] == "TEXT") values[i] = text;
                        }
                        Execute($"INSERT INTO {table} VALUES ({parameters})", values);
                    }
                    catch (Exception ex) { throw new InvalidDataException($"{table}, строка {r + 1}. {ex.Message}", ex); }
                }
            }
        });
    }

    public List<Row> Products() => Read("""
        SELECT p.*, TypeName, CategoryName, SupplierName, ManufacturerName,
        (SELECT coalesce(sum(StockQuantity),0) FROM ProductSizes WHERE ProductID=p.ID) Stock
        FROM Products p JOIN Types t ON t.ID=p.TypeID JOIN Categories c ON c.ID=p.CategoryID
        JOIN Suppliers s ON s.ID=p.SupplierID JOIN Manufacturers m ON m.ID=p.ManufacturerID
        ORDER BY p.ID
        """);

    public List<Row> Orders() => User != null ? Read("""
        SELECT o.*,StatusName,Address,Postcode,FullName FROM Orders o
        JOIN PVZs p ON p.ID=o.PVZID JOIN Users u ON u.ID=o.UserID JOIN Statuses s ON s.ID=o.StatusID
        WHERE @p0=1 OR o.UserID=@p1 ORDER BY o.ID DESC
        """, Staff ? 1 : 0, User.Number("ID")) : throw new UnauthorizedAccessException();

    public List<Row> SizeRows(long product) => Read("""
        SELECT s.ID,s.Size AS Item,ps.StockQuantity AS Count FROM Sizes s LEFT JOIN ProductSizes ps
        ON s.ID=ps.SizeID AND ps.ProductID=@p0 ORDER BY s.Size
        """, product);

    public List<Row> OrderRows(long? order)
    {
        if (User == null || (order.HasValue && !Staff && !Orders().Any(r => r.Number("ID") == order)))
            throw new UnauthorizedAccessException();
        return Read("""
            SELECT p.ID,p.Article || ' · ' || t.TypeName || ' · ' || m.ManufacturerName AS Item,
            op.Quantity AS Count, (SELECT coalesce(sum(StockQuantity),0) FROM ProductSizes WHERE ProductID=p.ID) AS Stock
            FROM Products p JOIN Types t ON p.TypeID=t.ID JOIN Manufacturers m ON m.ID=p.ManufacturerID
            LEFT JOIN OrderProducts op ON op.ProductID=p.ID AND op.OrderID=@p0 ORDER BY p.ID
            """, order ?? -1);
    }

    public string NextCode() => Read("SELECT coalesce(max(cast(Code AS INTEGER)),0)+1 AS NextCode FROM Orders")[0]["NextCode"];

    public string Checkout(string address, string delivery, Dictionary<long, int> items)
    {
        if (User == null) throw new UnauthorizedAccessException("Войдите для оформления заказа.");
        string today = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (!DateTime.TryParseExact(delivery, "yyyy-MM-dd", CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var date) || date < DateTime.Today)
            throw new InvalidDataException("Проверьте дату выдачи.");
        string code = "";
        Atomic(() =>
        {
            if (Read("SELECT ID FROM PVZs WHERE Address=@p0", address).Count == 0)
                throw new InvalidDataException("Выберите пункт выдачи из списка.");
            foreach (var pair in items)
            {
                var product = Read("SELECT Article,(SELECT coalesce(sum(StockQuantity),0) FROM ProductSizes WHERE ProductID=p.ID) Stock FROM Products p WHERE ID=@p0", pair.Key).SingleOrDefault();
                if (product == null || pair.Value < 1 || pair.Value > product.Number("Stock"))
                    throw new InvalidDataException($"Проверьте количество товара {product?["Article"]}. Доступно {product?["Stock"] ?? "0"}.");
            }
            code = NextCode();
            WriteOrder(null, code, "Новый", User.Number("ID"), address, today, delivery, items);
        });
        return code;
    }

    void RequireAdmin()
    {
        if (!Admin) throw new UnauthorizedAccessException("Нужны права администратора.");
    }

    long Lookup(string table, string column, string value)
    {
        Execute($"INSERT INTO {table}({column}) VALUES(@p0) ON CONFLICT({column}) DO NOTHING", value);
        return Read($"SELECT ID FROM {table} WHERE {column}=@p0", value).Single().Number("ID");
    }

    public void SaveProduct(long? id, string article, string name, string unit, long price, string supplier,
        string maker, string category, int discount, string description, string photo, Dictionary<long, int> sizes)
    {
        RequireAdmin();
        Atomic(() =>
        {
            long key = id ?? Read("SELECT coalesce(max(ID),0)+1 ID FROM Products").Single().Number("ID");
            Execute("""
                INSERT INTO Products VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6,@p7,@p8,@p9,@p10)
                ON CONFLICT(ID) DO UPDATE SET Article=excluded.Article,TypeID=excluded.TypeID,
                MeasurementUnit=excluded.MeasurementUnit,Price=excluded.Price,SupplierID=excluded.SupplierID,
                ManufacturerID=excluded.ManufacturerID,CategoryID=excluded.CategoryID,Discount=excluded.Discount,
                Description=excluded.Description,Photo=excluded.Photo
                """, key, article, Lookup("Types", "TypeName", name), unit, price, Lookup("Suppliers", "SupplierName", supplier),
                 Lookup("Manufacturers", "ManufacturerName", maker), Lookup("Categories", "CategoryName", category), discount, description, photo);
            Execute("DELETE FROM ProductSizes WHERE ProductID=@p0", key);
            foreach (var pair in sizes)
                Execute("INSERT INTO ProductSizes(ProductID,SizeID,StockQuantity) VALUES(@p0,@p1,@p2)", key, pair.Key, pair.Value);
        });
    }

    public void SaveOrder(long? id, string code, string status, long user, string address, string start, string end, Dictionary<long, int> items)
    {
        RequireAdmin();
        Atomic(() => WriteOrder(id, code, status, user, address, start, end, items));
    }

    void WriteOrder(long? id, string code, string status, long user, string address, string start, string end, Dictionary<long, int> items)
    {
        if (items.Count == 0 && id == null) throw new InvalidDataException("Укажите количество хотя бы для одного товара.");
        var places = Read("SELECT ID FROM PVZs WHERE Address=@p0", address);
        if (places.Count == 0)
        {
            Execute("INSERT INTO PVZs(Postcode,Address) VALUES('',@p0)", address);
            places = Read("SELECT ID FROM PVZs WHERE Address=@p0", address);
        }
        long key = id ?? Read("SELECT coalesce(max(ID),0)+1 ID FROM Orders").Single().Number("ID");
        Execute("""
                INSERT INTO Orders VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6)
                ON CONFLICT(ID) DO UPDATE SET OrderDate=excluded.OrderDate,DeliverDate=excluded.DeliverDate,
                PVZID=excluded.PVZID,UserID=excluded.UserID,Code=excluded.Code,StatusID=excluded.StatusID
                """, key, start, end, places[0].Number("ID"), user, code, Lookup("Statuses", "StatusName", status));
        Execute("DELETE FROM OrderProducts WHERE OrderID=@p0", key);
        foreach (var pair in items)
            Execute("INSERT INTO OrderProducts(OrderID,ProductID,Quantity) VALUES(@p0,@p1,@p2)", key, pair.Key, pair.Value);
    }

    public void RemoveUnusedPhoto(Row? product)
    {
        if (product == null || !product.TryGetValue("Photo", out var old)) return;
        RequireAdmin();
        if (System.Text.RegularExpressions.Regex.IsMatch(old, @"^product_[a-f0-9]{32}\.png$") &&
            Read("SELECT ID FROM Products WHERE Photo=@p0", old).Count == 0)
            File.Delete(Path.Combine(Assets, old));
    }

    public void Delete(bool order, long id)
    {
        RequireAdmin();
        if (!order && Read("SELECT ID FROM OrderProducts WHERE ProductID=@p0", id).Count > 0)
            throw new InvalidOperationException("Товар входит в заказ. Сначала удалите его из состава заказа.");
        Execute(order ? "DELETE FROM Orders WHERE ID=@p0" : "DELETE FROM Products WHERE ID=@p0", id);
    }
}
