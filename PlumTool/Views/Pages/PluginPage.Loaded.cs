/*
 * 插件管理页加载与本地核心注入文件检查
 */

using Microsoft.UI.Xaml;
using PlumTool.Helpers;

namespace PlumTool.Views;

public sealed partial class PluginPage
{
    private async void Page_Loaded(object sender, RoutedEventArgs e)
    {
        EntranceStoryboard.Begin();

        if (ViewModel.Plugins.Count == 0)
        {
            ViewModel.LoadPlugins();
        }

        await PrepareLayoutModeAsync();
        CheckCoreInjectionFiles();
    }

    private void CheckCoreInjectionFiles()
    {
        var missing = new List<string>();
        var baseDir = AppContext.BaseDirectory;
        var hasLauncherDll = File.Exists(Path.Combine(baseDir, "Launcher.dll"));
        var hasLauncher2Exe = File.Exists(Path.Combine(baseDir, "Launcher_2.exe"));

        if (!hasLauncherDll && !hasLauncher2Exe)
        {
            missing.Add("程序根目录缺少 Launcher.dll 或 Launcher_2.exe");
        }

        var mainPluginDir = Path.Combine(AppPaths.PluginsDir, PluginInjectionResolver.MainPluginFolderName);
        var hasMainDll = File.Exists(Path.Combine(mainPluginDir, PluginInjectionResolver.MainPluginDllName))
                         || File.Exists(Path.Combine(mainPluginDir, PluginInjectionResolver.MainPluginDisabledName))
                         || File.Exists(Path.Combine(mainPluginDir, PluginInjectionResolver.MainPluginDllName + ".disabled"));

        if (!hasMainDll)
        {
            missing.Add($"Plugins\\{PluginInjectionResolver.MainPluginFolderName} 目录缺少 {PluginInjectionResolver.MainPluginDllName}");
        }

        if (missing.Count > 0)
        {
            CoreFilesMissingBar.Message = string.Join("；", missing) + "。请通过 CI 构建或手动放入对应目录。";
            CoreFilesMissingBar.IsOpen = true;
        }
        else
        {
            CoreFilesMissingBar.IsOpen = false;
        }
    }
}
