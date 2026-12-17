global using System.IO;
global using System.Windows;
global using System.Windows.Controls;
global using System.Windows.Media;
global using System.Windows.Media.Imaging;
using System.Globalization;
namespace Shop;
public partial class App : Application
{
    internal static Database Db { get; private set; } = null!;
    protected override void OnStartup(StartupEventArgs e)
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ru-RU");
        try { Db = new Database(AppContext.BaseDirectory); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Ошибка открытия базы"); Shutdown(1); return; }
        base.OnStartup(e);
    }
    protected override void OnExit(ExitEventArgs e) { Db?.Dispose(); base.OnExit(e); }

    internal static BitmapSource Photo(string name)
    {
        try { return Pictures.Load(Path.Combine(Db.Assets, Path.GetFileName(name))); }
        catch { return Pictures.Load(Path.Combine(Db.Assets, "picture.png")); }
    }
}
