using System.Threading;
using System.Windows;
using KhmerDateTimeTray.Services;

namespace KhmerDateTimeTray;

public partial class App : Application
{
    private Mutex? _singleInstanceMutex;
    private MainWindow? _flyout;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(true, "KhmerDateTimeTray_SingleInstance_Mutex", out bool isNew);
        if (!isNew)
        {
            Shutdown();
            return;
        }

        _flyout = new MainWindow();
        _flyout.InitializeTrayAndHotkeys(() =>
        {
            _flyout?.ForceClose();
            Shutdown();
        });

        NativeWindowHelper.TrimWorkingSet();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _singleInstanceMutex?.ReleaseMutex();
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }
}
