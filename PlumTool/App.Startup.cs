/*
 * PlumTool 启动编排（无首次协议阻塞、无任何远程校验，启动直达主界面）
 */

using Microsoft.UI.Xaml;
using PlumTool.Contracts.Services;
using PlumTool.Helpers;

namespace PlumTool;

public partial class App
{
    protected async override void OnLaunched(LaunchActivatedEventArgs args)
    {
        try
        {
            base.OnLaunched(args);
            DebugLog.Info("App.Startup", "PlumTool 启动开始");

            _mainDispatcherQueue = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();

            GetService<ILocalSettingsService>().StartBackgroundLoad();
            await InitializeDefaultThemeAsync();

            MainWindow = new MainWindow();
            if (MainWindow is MainWindow mainWindow)
            {
                await mainWindow.InitializeWindowSizeAsync();
            }

            var activationService = GetService<IActivationService>();
            await activationService.ActivateAsync(args);

            DebugLog.Info("App.Startup", "PlumTool 主窗口激活完成");
        }
        catch (Exception ex)
        {
            DebugLog.Info("App.Startup", $"启动失败: {ex.Message}");
            LogException(ex, "OnLaunched");
            ShowCrashDialog("应用启动", ex);
            Environment.Exit(-1);
        }
    }

    private static async Task InitializeDefaultThemeAsync()
    {
        try
        {
            var localSettings = GetService<ILocalSettingsService>();
            var isThemeInitialized = await localSettings.ReadSettingAsync("IsThemeInitialized");

            if (isThemeInitialized == null)
            {
                var themeService = GetService<IThemeSelectorService>();
                await themeService.SetThemeAsync(ElementTheme.Dark);
                await localSettings.SaveSettingAsync("IsThemeInitialized", true);
            }
        }
        catch (Exception ex)
        {
            DebugLog.Info("App.Startup", $"初始化默认主题失败: {ex.Message}");
        }
    }
}
