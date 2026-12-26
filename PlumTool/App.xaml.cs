/*
 * PlumTool 应用入口类
 */

using Microsoft.Extensions.Hosting;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;
using PlumTool.Helpers;

namespace PlumTool;

public partial class App : Application
{
    public IHost Host { get; } = null!;

    public static WindowEx MainWindow { get; private set; } = null!;

    public static UIElement? AppTitlebar { get; set; }

    private static Microsoft.UI.Dispatching.DispatcherQueue _mainDispatcherQueue = null!;

    public static T GetService<T>() where T : class
    {
        if ((Current as App)!.Host.Services.GetService(typeof(T)) is not T service)
        {
            throw new ArgumentException($"{typeof(T)} 尚未在 App.Services.cs 中注册。");
        }

        return service;
    }

    public App()
    {
        AppPaths.EnsureDirectories();

        AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
        UnhandledException += App_UnhandledException;
        TaskScheduler.UnobservedTaskException += TaskScheduler_UnobservedTaskException;

        InitializeComponent();

        var appInstance = AppInstance.GetCurrent();
        appInstance.Activated += App_Activated!;

        try
        {
            Host = CreateHost();
        }
        catch (Exception ex)
        {
            LogException(ex, "App Constructor");
            ShowCrashDialog("核心初始化", ex);
            Environment.Exit(-1);
        }
    }

    private void App_Activated(object sender, AppActivationArguments e)
    {
        _mainDispatcherQueue?.TryEnqueue(() => WindowManagerHelper.BringWindowToForeground(MainWindow));
    }
}
