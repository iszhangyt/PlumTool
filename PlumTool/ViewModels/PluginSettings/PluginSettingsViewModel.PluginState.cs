/*
 * 主注入插件状态与路径管理（纯本地，无轻量化/版本限制/远程约束耦合）
 */

using CommunityToolkit.Mvvm.Messaging;
using PlumTool.Helpers;
using PlumTool.Messages;

namespace PlumTool.ViewModels;

public partial class PluginSettingsViewModel
{
    private static string GetMainPluginFolderName() => PluginInjectionResolver.MainPluginFolderName;

    private static string GetMainPluginDirectory() =>
        Path.Combine(AppPaths.PluginsDir, PluginInjectionResolver.MainPluginFolderName);

    private static string GetMainPluginEnabledPath() =>
        Path.Combine(GetMainPluginDirectory(), PluginInjectionResolver.MainPluginDllName);

    private static string GetMainPluginDisabledPath()
    {
        var dir = GetMainPluginDirectory();
        var dllDisabled = Path.Combine(dir, PluginInjectionResolver.MainPluginDllName + ".disabled");
        if (File.Exists(dllDisabled)) return dllDisabled;

        return Path.Combine(dir, PluginInjectionResolver.MainPluginDisabledName);
    }

    private bool _isMainPluginEnabled;

    public bool IsMainPluginEnabled
    {
        get => _isMainPluginEnabled;
        set
        {
            if (_isMainPluginEnabled != value)
            {
                ChangeMainPluginState(value);
            }
        }
    }

    public Microsoft.UI.Xaml.Visibility SettingsOverlayVisibility =>
        !_isMainPluginEnabled
            ? Microsoft.UI.Xaml.Visibility.Visible
            : Microsoft.UI.Xaml.Visibility.Collapsed;

    public bool IsSettingsInteractable => (!_deferConfigurationLoading || IsConfigurationReady) && _isMainPluginEnabled;

    public string OverlayWarningText =>
        IsMainPluginDllMissing()
            ? $"未在 Plugins\\{PluginInjectionResolver.MainPluginFolderName} 目录中找到 {PluginInjectionResolver.MainPluginDllName}，请放置主插件文件后再启用。"
            : "主插件当前已禁用，请在右上角功能菜单中开启主插件。";

    private void CheckPluginStates()
    {
        var mainEnabledPath = GetMainPluginEnabledPath();
        var mainDisabledPath = GetMainPluginDisabledPath();

        if (File.Exists(mainEnabledPath) && File.Exists(mainDisabledPath))
        {
            try { File.Delete(mainDisabledPath); } catch { }
        }

        _isMainPluginEnabled = File.Exists(mainEnabledPath);
        OnPropertyChanged(nameof(IsMainPluginEnabled));
        RefreshUIState();
    }

    private void ChangeMainPluginState(bool enable)
    {
        if (enable && IsMainPluginDllMissing())
        {
            OnPropertyChanged(nameof(IsMainPluginEnabled));
            WeakReferenceMessenger.Default.Send(new NotificationMessage(
                "未找到主插件 DLL",
                $"请先将 {PluginInjectionResolver.MainPluginDllName} 放入 Plugins\\{PluginInjectionResolver.MainPluginFolderName} 目录。",
                NotificationType.Error,
                6000));
            return;
        }

        var mainDir = GetMainPluginDirectory();
        var enabledPath = GetMainPluginEnabledPath();
        var disabledPath = GetMainPluginDisabledPath();

        Directory.CreateDirectory(mainDir);

        try
        {
            if (enable && File.Exists(disabledPath))
            {
                File.Move(disabledPath, enabledPath);
            }
            else if (!enable && File.Exists(enabledPath))
            {
                File.Move(enabledPath, disabledPath);
            }

            SetProperty(ref _isMainPluginEnabled, enable, nameof(IsMainPluginEnabled));
            RefreshUIState();
        }
        catch (Exception ex)
        {
            OnPropertyChanged(nameof(IsMainPluginEnabled));

            var lockedFile = FileLockHelper.FindLockedFile(enabledPath, disabledPath);
            if (lockedFile != null)
            {
                WeakReferenceMessenger.Default.Send(new NotificationMessage(
                    FileLockHelper.GetLockedFileTitle(),
                    FileLockHelper.GetLockedFileMessage(lockedFile),
                    NotificationType.Error,
                    8000));
                return;
            }

            WeakReferenceMessenger.Default.Send(new NotificationMessage(
                "切换插件状态失败",
                ex.Message,
                NotificationType.Error,
                6000));
        }
    }

    public void RefreshPluginStates() => CheckPluginStates();

    private void RefreshUIState()
    {
        OnPropertyChanged(nameof(SettingsOverlayVisibility));
        OnPropertyChanged(nameof(IsSettingsInteractable));
        OnPropertyChanged(nameof(OverlayWarningText));
        UpdatePaths();
    }

    private void UpdatePaths()
    {
        var subDir = GetMainPluginFolderName();
        _pluginDir = GetMainPluginDirectory();
        _iniPath = Path.Combine(_pluginDir, "config.ini");

        var mainEnabledPath = GetMainPluginEnabledPath();
        var mainDisabledPath = GetMainPluginDisabledPath();
        _dllPath = File.Exists(mainDisabledPath) ? mainDisabledPath : mainEnabledPath;

        _presetsDir = PluginPresetStorage.GetDirectory(subDir);
        _iniFile = new IniFile(_iniPath);

        if (!Directory.Exists(_presetsDir))
        {
            try
            {
                Directory.CreateDirectory(_presetsDir);
            }
            catch (UnauthorizedAccessException)
            {
                _presetsDir = PluginPresetStorage.GetFallbackDirectory(subDir);
                Directory.CreateDirectory(_presetsDir);
            }
        }
    }

    public bool IsMainPluginDllMissing() =>
        !File.Exists(GetMainPluginEnabledPath()) && !File.Exists(GetMainPluginDisabledPath());

    public bool IsPluginCorrupted()
    {
        if (File.Exists(_dllPath))
        {
            return new FileInfo(_dllPath).Length < 10 * 1024;
        }

        return false;
    }
}
