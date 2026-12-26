/*
 * PlumTool 启动编排（无首次协议阻塞、无任何远程校验，启动直达主界面，后台按需静默检查 GitHub 新版）
 */

using CommunityToolkit.Mvvm.Messaging;
using Microsoft.UI.Xaml;
using PlumTool.Contracts.Services;
using PlumTool.Helpers;
using PlumTool.Messages;
using PlumTool.Services;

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

            StartSilentUpdateCheck();
        }
        catch (Exception ex)
        {
            DebugLog.Info("App.Startup", $"启动失败: {ex.Message}");
            LogException(ex, "OnLaunched");
            ShowCrashDialog("应用启动", ex);
            Environment.Exit(-1);
        }
    }

    private static void StartSilentUpdateCheck()
    {
        _ = Task.Run(async () =>
        {
            try
            {
                // 延迟片刻待主窗口与壁纸加载完成，绝不阻塞冷启动体验
                await Task.Delay(TimeSpan.FromSeconds(2)).ConfigureAwait(false);

                var updateService = GetService<IAppUpdateService>();
                var autoCheck = await updateService.GetAutoCheckOnStartupAsync().ConfigureAwait(false);
                if (!autoCheck)
                {
                    return;
                }

                var result = await updateService.CheckForUpdateAsync().ConfigureAwait(false);
                if (result.Success && result.HasUpdate)
                {
                    DebugLog.Info("App.Startup", $"后台静默检查发现新版本: {result.LatestTag}");
                    WeakReferenceMessenger.Default.Send(new NotificationMessage(
                        $"发现新版本 {result.LatestTag}",
                        "可前往左侧「设置」页面一键在线无损更新，所有插件与配置将自动保留。",
                        NotificationType.Information,
                        8000));
                }
            }
            catch (Exception ex)
            {
                DebugLog.Info("App.Startup", $"后台静默检查更新异常（已忽略）: {ex.Message}");
            }
        });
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
