using System.Globalization;
using Microsoft.Win32;
using static Shop.App;
namespace Shop;

sealed class Editor : Window
{
    readonly bool order, editable;
    readonly Row? row;
    readonly long? id;
    readonly StackPanel fields = new(), quantities = new();
    readonly Dictionary<long, TextBox> counts = new();
    readonly Dictionary<string, Control> inputs = new();
    readonly Image preview = new() { Height = 102 };
    BitmapSource? newPhoto;
    List<Row> users = new();
    public bool Buy { get; private set; }
    public string Code { get; private set; } = "";

    public Editor(bool isOrder, Row? record, long? selected)
    {
        order = isOrder; row = record; id = row?.Number("ID");
        editable = Db.Admin || (order && row == null && Db.User != null);
        Title = (order ? "Заказ" : "Товар") + (id.HasValue ? "  ·  ID " + id : "  ·  Добавление");
        FontFamily = new FontFamily("Times New Roman"); FontSize = 17;
        Width = Math.Min(1020, SystemParameters.WorkArea.Width - 18); Height = Math.Min(760, SystemParameters.WorkArea.Height - 20);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var root = new DockPanel { Margin = new Thickness(15) };
        var buttons = new WrapPanel();
        DockPanel.SetDock(buttons, Dock.Bottom); root.Children.Add(buttons);
        var columns = new Grid();
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46, GridUnitType.Star) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(54, GridUnitType.Star) });
        root.Children.Add(columns); Content = root;
        foreach (var part in new[] { fields, quantities })
        {
            var scroll = new ScrollViewer { Content = part, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(8) };
            Grid.SetColumn(scroll, part == fields ? 0 : 1); columns.Children.Add(scroll);
        }
        if (order) OrderFields(selected); else ProductFields();
        if (editable) Button(buttons, "Сохранить", Save);
        if (!order && row != null && row.Number("Stock") > 0)
            Button(buttons, "Заказать", () => { if (Discard()) { Buy = true; DialogResult = false; } });
        if (order && Db.Staff) Button(buttons, "Рассчитать закупку", Calculate);
        Button(buttons, "Назад", Close, Brushes.WhiteSmoke);
        if (row != null && Db.Admin) Button(buttons, order ? "Удалить заказ" : "Удалить товар", Remove, Brushes.MistyRose);
        Closing += (_, e) => { if (!done && editable && !Discard()) e.Cancel = true; };
    }

    bool done;
    bool Discard()
    {
        if (editable && MessageBox.Show(this, "Закрыть без сохранения изменений?", Title, MessageBoxButton.YesNo) != MessageBoxResult.Yes) return false;
        done = true; return true;
    }

    void Button(Panel parent, string title, Action click, Brush? background = null)
    {
        var b = new Button { Content = title };
        if (background != null) b.Background = background;
        b.Click += (_, _) =>
        {
            try { click(); }
            catch (Microsoft.Data.Sqlite.SqliteException ex) when (ex.SqliteExtendedErrorCode == 2067)
            { MessageBox.Show(this, "Артикул или номер уже используется. Укажите другой."); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Проверьте данные"); }
        };
        parent.Children.Add(b);
    }

    static TextBlock Text(string text, int size = 17) => new() { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 5, 3, 3) };
    string Old(string key, string fallback = "") => row?.GetValueOrDefault(key, fallback) ?? fallback;

    void Field(string key, string label, Control input, bool enabled = true)
    {
        inputs[key] = input;
        fields.Children.Add(Text(label));
        input.IsEnabled = editable && enabled;
        fields.Children.Add(input);
    }

    void Choice(string key, string label, IEnumerable<string> options, string value, bool free, bool enabled = true)
    {
        var box = new ComboBox { IsEditable = free, ItemsSource = options.Distinct().ToList() };
        if (value.Length == 0) box.SelectedIndex = 0;
        else if (free) box.Text = value; else box.SelectedItem = value;
        Field(key, label, box, enabled);
    }

    string Get(string key)
    {
        string value = inputs[key] switch
        {
            TextBox box => box.Text.Trim(),
            ComboBox combo => combo.Text.Trim(),
            DatePicker date => date.SelectedDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "",
            _ => ""
        };
        if (value.Length > 0) return value;
        inputs[key].Focus(); throw new InvalidDataException("Заполните выделенное поле.");
    }

    void CountRows(List<Row> rows, long? selected = null)
    {
        quantities.Children.Add(Text(order ? "Состав заказа" : "Остатки по размерам", 23));
        if (editable) quantities.Children.Add(Text(order ? "Укажите количество справа. Пустое поле или 0 исключает позицию." : "Оставьте поле пустым, если размер отсутствует."));
        foreach (var item in rows.OrderByDescending(x => x.Number("ID") == selected))
        {
            long key = item.Number("ID");
            if (!editable && item["Count"] == "") continue;
            var line = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
            var box = new TextBox { Width = 76, Text = key == selected ? "1" : item["Count"], IsReadOnly = !editable };
            DockPanel.SetDock(box, Dock.Right); line.Children.Add(box);
            line.Children.Add(Text(item["Item"] + (order && editable ? "  ·  остаток " + item["Stock"] : "")));
            quantities.Children.Add(line); counts.Add(key, box);
        }
    }

    Dictionary<long, int> ReadCounts()
    {
        var result = new Dictionary<long, int>();
        foreach (var (key, box) in counts)
        {
            if (string.IsNullOrWhiteSpace(box.Text)) continue;
            if (!int.TryParse(box.Text, out var n) || n < 0)
            { box.Focus(); throw new InvalidDataException("Количество должно быть целым числом от 0."); }
            if (!order || n > 0) result[key] = n;
        }
        return result;
    }

    void ProductFields()
    {
        preview.Source = Photo(Old("Photo")); fields.Children.Add(preview);
        if (editable) Button(fields, "Выбрать фото до 300 × 200", () =>
        {
            var dlg = new OpenFileDialog { Filter = "Изображения|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.ppm;*.pgm" };
            if (dlg.ShowDialog(this) != true) return;
            var image = Pictures.Load(dlg.FileName);
            if (image.PixelWidth > 300 || image.PixelHeight > 200) throw new InvalidDataException("Максимум 300 × 200 пикселей.");
            preview.Source = newPhoto = image;
        });
        Field("Article", "Артикул", new TextBox { Text = Old("Article") });
        void Ref(string name, string label, string table) => Choice(name, label, Db.Read($"SELECT {name} FROM {table}").Select(r => r[name]), Old(name), true);
        Ref("TypeName", "Наименование", "Types"); Ref("CategoryName", "Категория", "Categories");
        Ref("SupplierName", "Поставщик", "Suppliers"); Ref("ManufacturerName", "Производитель", "Manufacturers");
        Field("MeasurementUnit", "Единица измерения", new TextBox { Text = Old("MeasurementUnit", "шт.") });
        Field("Price", "Цена, ₽", new TextBox { Text = row == null ? "" : (row.Number("Price") / 100m).ToString("F2") });
        Field("Discount", "Скидка, %", new TextBox { Text = Old("Discount", "0") });
        Field("Description", "Описание", new TextBox { Text = Old("Description"), TextWrapping = TextWrapping.Wrap, MinHeight = 58, AcceptsReturn = true });
        CountRows(Db.SizeRows(id ?? -1));
    }

    void OrderFields(long? selected)
    {
        Field("Code", "Номер заказа", new TextBox { Text = Old("Code", Db.NextCode()) }, Db.Admin);
        Choice("StatusName", "Статус", Db.Read("SELECT StatusName FROM Statuses").Select(r => r["StatusName"])
            .Concat(new[] { "Новый", "В обработке", "Готов к выдаче", "Завершен", "Отменён" }), Old("StatusName", "Новый"), false, Db.Admin);
        users = Db.Admin ? Db.Read("SELECT ID,FullName FROM Users ORDER BY ID") : new() { Db.User! };
        if (Db.Admin)
        {
            var user = new ComboBox
            {
                ItemsSource = users.Select(u => u["ID"] + " · " + u["FullName"]).ToList(),
                SelectedIndex = users.FindIndex(u => u["ID"] == Old("UserID", Db.User!["ID"]))
            };
            Field("User", "Пользователь", user);
        }
        else fields.Children.Add(Text(Old("FullName", Db.User!["FullName"]), 20));
        Choice("Address", "Пункт выдачи", Db.Read("SELECT Address FROM PVZs").Select(r => r["Address"]), Old("Address"), Db.Admin);
        void Date(string key, string label, bool enabled) => Field(key, label, new DatePicker
        {
            SelectedDate = row == null ? DateTime.Today : DateTime.ParseExact(Old(key), "yyyy-MM-dd", CultureInfo.InvariantCulture),
            Language = System.Windows.Markup.XmlLanguage.GetLanguage("ru-RU")
        }, enabled);
        Date("OrderDate", "Дата заказа", Db.Admin); Date("DeliverDate", "Дата выдачи", true);
        CountRows(Db.OrderRows(id), selected);
        if (Db.Staff) fields.Children.Add(Text("Расчёт закупки использует количества из формы и текущие цены каталога. Сохранять заказ для расчёта не требуется."));
    }

    void Calculate()
    {
        if (!Db.Staff) return;
        var result = Purchase.Calculate(Db.Products(), ReadCounts());
        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(Text($"Заказ № {Get("Code")}  ·  Закупка", 24));
        foreach (var item in result.Lines)
            panel.Children.Add(Text($"{item.Article}   ×   {item.Count}     |     {item.Cost:N2} ₽     |     " +
                (item.Units < 0 ? "расчёт недоступен" : $"{item.Units:N0} усл. ед.")));
        panel.Children.Add(Text($"Стоимость товаров   {result.Cost:N2} ₽", 21));
        panel.Children.Add(Text(result.Units.HasValue ? $"Объём закупки   {result.Units:N0} усл. ед." :
            "Общий объём не рассчитан. Проверьте цену, категорию и поставщика. Библиотека поддерживает категории и поставщиков 1 и 2.", 20));
        new Window
        {
            Title = "Расчёт закупки",
            Owner = this,
            Width = 590,
            Height = 440,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new ScrollViewer { Content = panel },
            FontFamily = FontFamily
        }.ShowDialog();
    }

    void Save()
    {
        if (order)
        {
            string start = Get("OrderDate"), end = Get("DeliverDate");
            if (string.CompareOrdinal(start, end) > 0) throw new InvalidDataException("Выдача не может быть раньше даты заказа.");
            var items = ReadCounts();
            if (Db.Admin)
            {
                Code = Get("Code");
                Db.SaveOrder(id, Code, Get("StatusName"), users[((ComboBox)inputs["User"]).SelectedIndex].Number("ID"), Get("Address"), start, end, items);
            }
            else Code = Db.Checkout(Get("Address"), end, items);
        }
        else
        {
            var input = Get("Price").Replace(',', '.');
            if (!System.Text.RegularExpressions.Regex.IsMatch(input, @"^[0-9]+(\.[0-9]{1,2})?$") ||
                !decimal.TryParse(input, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount) || amount > long.MaxValue / 100m)
                throw new InvalidDataException("Укажите цену от 0 с точностью до копеек.");
            if (!int.TryParse(Get("Discount"), out int discount) || discount < 0 || discount > 100)
                throw new InvalidDataException("Скидка должна быть целым числом от 0 до 100.");
            string name = newPhoto == null ? Old("Photo") : $"product_{Guid.NewGuid():N}.png";
            string path = Path.Combine(Db.Assets, name);
            try
            {
                if (newPhoto != null)
                {
                    var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(newPhoto));
                    using var output = File.Create(path); png.Save(output);
                }
                Db.SaveProduct(id, Get("Article"), Get("TypeName"), Get("MeasurementUnit"), (long)(amount * 100),
                    Get("SupplierName"), Get("ManufacturerName"), Get("CategoryName"), discount, Get("Description"), name, ReadCounts());
            }
            catch { if (newPhoto != null) File.Delete(path); throw; }
        }
        Finish();
    }

    void Remove()
    {
        if (id == null || MessageBox.Show(this, order ? "Удалить заказ и его позиции?" : "Удалить товар?", Title, MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        Db.Delete(order, id.Value); Finish();
    }

    void Finish()
    {
        if (!order)
            try { Db.RemoveUnusedPhoto(row); }
            catch (Exception ex) { MessageBox.Show(this, "Изменения записаны. Ошибка удаления фото. " + ex.Message); }
        done = true; DialogResult = true;
    }
}
