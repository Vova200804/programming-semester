using System.Globalization;
using System.Windows;
using System.Windows.Forms.Integration;

namespace Semester;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ru-RU");
        CultureInfo.CurrentUICulture = CultureInfo.CurrentCulture;
        System.Windows.Forms.Application.EnableVisualStyles();
        System.Windows.Forms.Application.SetCompatibleTextRenderingDefault(false);
        WindowsFormsHost.EnableWindowsFormsInterop();
        base.OnStartup(e);
    }
}
