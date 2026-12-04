using System.Threading;
using System.Security.Principal;
using System.Windows;

namespace MODAC2.ServerTool;

public partial class App : Application
{
    private Mutex? _instance;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        using var identity = WindowsIdentity.GetCurrent();
        _instance = new Mutex(true, @"Global\MODAC2.ServerTool." + identity.User!.Value, out var firstInstance);
        if (!firstInstance)
        {
            MessageBox.Show("MOD-AC2Server Tool is already open for this Windows user.", "MOD-AC2Server Tool");
            Shutdown();
            return;
        }

        MainWindow = new MainWindow();
        MainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _instance?.Dispose();
        base.OnExit(e);
    }
}
