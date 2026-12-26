/*
 * 注入设置页：主插件文件监控与启停开关（纯本地模式，已移除在线下载与远程约束）
 */

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PlumTool.Helpers;

namespace PlumTool.Views;

public sealed partial class PluginSettingsPage
{
    private FileSystemWatcher? _mainPluginWatcher;

    private void OnInjectionToggled(object sender, RoutedEventArgs e)
    {
        if (sender is ToggleSwitch toggleSwitch && toggleSwitch.IsOn != MainVM.UseInjection)
        {
            MainVM.UseInjection = toggleSwitch.IsOn;
        }
    }

    private void OnMainPluginToggled(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleSwitch toggleSwitch) return;
        if (toggleSwitch.IsOn == ViewModel.IsMainPluginEnabled) return;

        ViewModel.IsMainPluginEnabled = toggleSwitch.IsOn;
    }

    private void StartMainPluginWatcher()
    {
        if (_mainPluginWatcher != null) return;

        var mainPluginDir = Path.Combine(AppPaths.PluginsDir, PluginInjectionResolver.MainPluginFolderName);
        Directory.CreateDirectory(mainPluginDir);

        _mainPluginWatcher = new FileSystemWatcher(mainPluginDir)
        {
            Filter = "FufuLauncher.UnlockerIsland.*",
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.LastWrite,
            EnableRaisingEvents = true
        };

        _mainPluginWatcher.Created += OnMainPluginFileChanged;
        _mainPluginWatcher.Deleted += OnMainPluginFileChanged;
        _mainPluginWatcher.Renamed += OnMainPluginFileChanged;
        _mainPluginWatcher.Changed += OnMainPluginFileChanged;
    }

    private void OnMainPluginFileChanged(object sender, FileSystemEventArgs e)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            if (IsLoaded)
            {
                ViewModel.RefreshPluginStates();
            }
        });
    }
}
