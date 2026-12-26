/*
 * PlumTool 依赖注入容器注册
 */

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PlumTool.Contracts.Services;
using PlumTool.Helpers;
using PlumTool.Services;
using PlumTool.Services.Background;
using PlumTool.ViewModels;
using PlumTool.Views;

namespace PlumTool;

public partial class App
{
    private static IHost CreateHost()
    {
        return Microsoft.Extensions.Hosting.Host.CreateDefaultBuilder()
            .UseContentRoot(AppContext.BaseDirectory)
            .ConfigureHostConfiguration(config =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["hostBuilder:reloadConfigOnChange"] = "false"
                });
            })
            .ConfigureServices((_, services) =>
            {
                // 核心基础设施
                services.AddSingleton<ILocalSettingsService, LocalSettingsService>();
                services.AddSingleton<IThemeSelectorService, ThemeSelectorService>();
                services.AddSingleton<IActivationService, ActivationService>();
                services.AddSingleton<IFilePickerService, FilePickerService>();
                services.AddSingleton<IAppUpdateService, AppUpdateService>();

                // 壁纸与背景渲染（直连官方静态壁纸 + 本地静态图片）
                services.AddSingleton<IHoyoverseBackgroundService, HoyoverseBackgroundService>();
                services.AddSingleton<IBackgroundRenderer, BackgroundRenderer>();

                // 核心启动、注入与桌面快捷方式服务
                services.AddSingleton<ILauncherService, LauncherService>();
                services.AddSingleton<IGameConfigService, GameConfigService>();
                services.AddSingleton<IGameLauncherService, GameLauncherService>();
                services.AddSingleton<IDesktopShortcutService, DesktopShortcutService>();

                // 4 个主页面及对应 ViewModel
                services.AddSingleton<MainViewModel>();
                services.AddTransient<MainPage>();

                services.AddSingleton<LaunchConfigurationViewModel>();
                services.AddTransient<PluginSettingsPage>();

                services.AddTransient<PluginViewModel>();
                services.AddTransient<PluginPage>();

                services.AddSingleton<SettingsViewModel>();
                services.AddTransient<SettingsPage>();

                services.AddLogging(builder =>
                {
                    builder.ClearProviders();
                    builder.AddDebug();
                    builder.SetMinimumLevel(LogLevel.Information);
                });
            })
            .Build();
    }
}
