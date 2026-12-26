/*
 * 注入设置页：动态监控当前选中插件目录与启停开关
 */

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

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

        var pluginDir = ViewModel.GetCurrentPluginDirectory();
        Directory.CreateDirectory(pluginDir);

        _mainPluginWatcher = new FileSystemWatcher(pluginDir)
        {
            Filter = "*.*",
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.LastWrite,
            EnableRaisingEvents = true
        };

        _mainPluginWatcher.Created += OnMainPluginFileChanged;
        _mainPluginWatcher.Deleted += OnMainPluginFileChanged;
        _mainPluginWatcher.Renamed += OnMainPluginFileChanged;
        _mainPluginWatcher.Changed += OnMainPluginFileChanged;
    }

    private void RestartMainPluginWatcher()
    {
        _mainPluginWatcher?.Dispose();
        _mainPluginWatcher = null;
        StartMainPluginWatcher();
    }

    private void OnMainPluginFileChanged(object sender, FileSystemEventArgs e)
    {
        var ext = Path.GetExtension(e.Name ?? string.Empty);
        if (!ext.Equals(".dll", StringComparison.OrdinalIgnoreCase) &&
            !ext.Equals(".disabled", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        DispatcherQueue.TryEnqueue(() =>
        {
            if (IsLoaded)
            {
                ViewModel.RefreshPluginStates();
            }
        });
    }
}
