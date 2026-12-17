using static Shop.App;
namespace Shop;
public partial class MainWindow : Window
{
    bool orders, loading, pending;
    long? selected;
    List<Row> data = new();

    public MainWindow()
    {
        InitializeComponent();
        Logo.Source = Photo("logo.png");
        Icon = Photo("icon.png");
        Sort.SelectedIndex = 0;
        Login.Focus();
    }

    void Authenticate(object sender, RoutedEventArgs e)
    {
        if (!Db.Login(Login.Text.Trim(), Password.Password))
        { Error.Text = "Проверьте логин и пароль."; Password.Clear(); return; }
        Enter();
    }

    void GuestClick(object sender, RoutedEventArgs e)
    {
        Db.Logout(); pending = false; selected = null; Enter();
    }

    void Enter()
    {
        SignIn.Visibility = Visibility.Collapsed;
        Workspace.Visibility = Visibility.Visible;
        Identity.Text = Db.User == null ? "Гость" : Db.User["FullName"] + "   ·   " + Db.User["RoleName"];
        Switch.Visibility = Db.User == null ? Visibility.Collapsed : Visibility.Visible;
        Login.Clear(); Password.Clear(); Error.Text = "";
        orders = false; Reload();
        if (pending)
        {
            pending = false;
            var id = selected; selected = null;
            Edit(true, null, id);
        }
    }

    void Logout(object sender, RoutedEventArgs e)
    {
        Db.Logout();
        loading = true; Search.Clear(); Supplier.ItemsSource = null; Sort.SelectedIndex = 0;
        Cards.Children.Clear(); data.Clear(); loading = false;
        Workspace.Visibility = Visibility.Collapsed;
        SignIn.Visibility = Visibility.Visible;
        Guest.Content = "Войти как гость";
        Login.Focus();
    }

    void Toggle(object sender, RoutedEventArgs e) { orders = !orders; Reload(); }
    void Refresh(object sender, RoutedEventArgs e) => Reload();
    void CreateProduct(object sender, RoutedEventArgs e) => Edit(false, null);
    void CreateOrder(object sender, RoutedEventArgs e) => NewOrder(null);

    void NewOrder(long? product)
    {
        if (Db.User != null) { Edit(true, null, product); return; }
        pending = true; selected = product;
        Logout(this, new RoutedEventArgs());
        Error.Text = "Для оформления войдите в свой аккаунт.";
        Guest.Content = "Вернуться в каталог";
    }

    void Edit(bool isOrder, Row? row, long? product = null)
    {
        try
        {
            var editor = new Editor(isOrder, row, product) { Owner = this };
            bool? saved = editor.ShowDialog();
            if (editor.Buy) { NewOrder(row!.Number("ID")); return; }
            if (saved != true) return;
            orders = isOrder; Reload();
            if (isOrder && row == null) MessageBox.Show(this, "Заказ № " + editor.Code + " сохранён.", "Заказы");
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Ошибка формы"); }
    }

    void Reload()
    {
        loading = true;
        data = orders ? Db.Orders() : Db.Products();
        TitleLabel.Text = orders ? (Db.Staff ? "Заказы" : "Мои заказы") : "Каталог";
        Switch.Content = orders ? "К товарам" : Db.Staff ? "Заказы" : "Мои заказы";
        Filters.Visibility = Db.Staff && !orders ? Visibility.Visible : Visibility.Collapsed;
        Add.Visibility = Db.Admin && !orders ? Visibility.Visible : Visibility.Collapsed;
        if (!orders)
        {
            string? old = Supplier.SelectedItem as string;
            var names = data.Select(p => p["SupplierName"]).Distinct().Order().Prepend("Все поставщики").ToList();
            Supplier.ItemsSource = names; Supplier.SelectedIndex = Math.Max(0, names.IndexOf(old ?? ""));
        }
        loading = false; Draw();
    }

    void Filter(object sender, RoutedEventArgs e) { if (IsLoaded && !loading && Workspace.IsVisible) Draw(); }
    static TextBlock Line(string text, double size = 17) => new() { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4) };
    void Draw()
    {
        IEnumerable<Row> result = data;
        if (!orders && Db.Staff)
        {
            var terms = Search.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            result = result.Where(r => terms.All(t => r.Values.Any(v => v.Contains(t, StringComparison.OrdinalIgnoreCase))));
            if (Supplier.SelectedIndex > 0) result = result.Where(r => r["SupplierName"] == (string)Supplier.SelectedItem);
            if (Sort.SelectedIndex == 1) result = result.OrderBy(r => r.Number("Stock"));
            if (Sort.SelectedIndex == 2) result = result.OrderByDescending(r => r.Number("Stock"));
        }
        Cards.Children.Clear();
        foreach (var r in result)
        {
            var panel = new DockPanel();
            var card = new Button
            {
                Content = panel,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                FontWeight = FontWeights.Normal,
                Background = Brushes.White,
                Margin = new Thickness(0, 0, 0, 10),
                Padding = new Thickness(14)
            };
            card.Click += (_, _) => Edit(orders, r);
            var text = new StackPanel();
            if (orders)
            {
                text.Children.Add(Line($"Заказ № {r["Code"]}     ·     {r["StatusName"]}", 22));
                text.Children.Add(Line(r["FullName"] + "     ·     " + r["Postcode"] + " " + r["Address"]));
                text.Children.Add(Line($"Дата заказа   {r["OrderDate"]}       Дата выдачи   {r["DeliverDate"]}"));
            }
            else
            {
                long d = r.Number("Discount");
                if (r.Number("Stock") == 0) card.Background = Brushes.LightBlue;
                else if (d > 15) { card.Background = Brushes.SeaGreen; card.Foreground = Brushes.White; }
                panel.Children.Add(new Image { Source = Photo(r["Photo"]), Width = 116, Height = 96, Margin = new Thickness(0, 0, 18, 0) });
                var prices = new StackPanel { Width = 160, VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(prices, Dock.Right); panel.Children.Add(prices);
                decimal price = r.Number("Price") / 100m;
                if (d > 0)
                {
                    prices.Children.Add(Line($"−{d} %", 20));
                    var old = Line($"{price:N2} ₽"); old.TextDecorations = TextDecorations.Strikethrough;
                    old.Foreground = Brushes.Red; old.Background = Brushes.White; prices.Children.Add(old);
                }
                var current = Line($"{Math.Round(price * (100 - d) / 100, 2, MidpointRounding.AwayFromZero):N2} ₽", 22);
                current.Foreground = Brushes.Black; prices.Children.Add(current);
                text.Children.Add(Line($"{r["TypeName"]}  ·  {r["CategoryName"]}  ·  {r["Article"]}", 21));
                text.Children.Add(Line(r["Description"]));
                text.Children.Add(Line($"Производитель: {r["ManufacturerName"]}    Поставщик: {r["SupplierName"]}"));
                text.Children.Add(Line($"Остаток: {r["Stock"]} {r["MeasurementUnit"]}"));
            }
            panel.Children.Add(text); Cards.Children.Add(card);
        }
        Counter.Text = $"Показано {Cards.Children.Count} из {data.Count}    ·    Нажмите на карточку для просмотра";
        Scroll.ScrollToTop();
    }
}
