/*
 * 多插件目标发现、状态与路径管理（支持在注入设置页直接切换编辑任意已安装插件）
 */

using CommunityToolkit.Mvvm.Messaging;
using PlumTool.Helpers;
using PlumTool.Messages;

namespace PlumTool.ViewModels;

public partial class PluginSettingsViewModel
{
    public void RefreshAvailablePlugins(string? preferredFolderName = null)
    {
        var previousFolder = preferredFolderName ?? SelectedPlugin?.FolderName;
        var discovered = ScanAvailablePluginTargets();

        _isRefreshingTargets = true;
        try
        {
            AvailablePlugins.Clear();
            foreach (var item in discovered)
            {
                AvailablePlugins.Add(item);
            }

            PluginTargetItem? target = null;
            if (!string.IsNullOrWhiteSpace(previousFolder))
            {
                target = AvailablePlugins.FirstOrDefault(p =>
                    p.FolderName.Equals(previousFolder, StringComparison.OrdinalIgnoreCase));
            }

            target ??= AvailablePlugins.FirstOrDefault();
            SelectedPlugin = target;
            SelectedPluginIndex = target != null ? AvailablePlugins.IndexOf(target) : 0;
        }
        finally
        {
            _isRefreshingTargets = false;
        }
    }

    private static List<PluginTargetItem> ScanAvailablePluginTargets()
    {
        var list = new List<PluginTargetItem>();
        var pluginsRoot = AppPaths.PluginsDir;
        Directory.CreateDirectory(pluginsRoot);

        // 优先确保主插件目录排在第一位
        var mainDir = Path.Combine(pluginsRoot, PluginInjectionResolver.MainPluginFolderName);
        list.Add(BuildPluginTarget(mainDir, isMainPlugin: true));

        try
        {
            foreach (var dir in Directory.GetDirectories(pluginsRoot).OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase))
            {
                var folderName = Path.GetFileName(dir);
                if (folderName.Equals(PluginInjectionResolver.MainPluginFolderName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var hasIni = File.Exists(Path.Combine(dir, "config.ini")) ||
                             Directory.EnumerateFiles(dir, "*.ini", SearchOption.TopDirectoryOnly).Any();
                if (!hasIni) continue;

                list.Add(BuildPluginTarget(dir, isMainPlugin: false));
            }
        }
        catch (Exception ex)
        {
            DebugLog.Info("PluginSettingsViewModel", $"扫描 Plugins 目录失败: {ex.Message}");
        }

        return list;
    }

    private static PluginTargetItem BuildPluginTarget(string dirPath, bool isMainPlugin)
    {
        var folderName = Path.GetFileName(Path.TrimEndingDirectorySeparator(dirPath));
        var iniPath = Path.Combine(dirPath, "config.ini");
        if (!File.Exists(iniPath) && Directory.Exists(dirPath))
        {
            iniPath = Directory.EnumerateFiles(dirPath, "*.ini", SearchOption.TopDirectoryOnly).FirstOrDefault()
                      ?? iniPath;
        }

        var displayName = isMainPlugin ? "主注入插件 (FuFuPlugin)" : folderName;
        var dllFileName = isMainPlugin ? PluginInjectionResolver.MainPluginDllName : string.Empty;

        if (File.Exists(iniPath))
        {
            try
            {
                var data = new IniFile(iniPath).ReadAll();
                if (data.TryGetValue("General", out var general))
                {
                    if (general.TryGetValue("Name", out var iniName) && !string.IsNullOrWhiteSpace(iniName))
                    {
                        displayName = isMainPlugin ? $"{iniName.Trim()} (主插件)" : iniName.Trim();
                    }

                    if (general.TryGetValue("File", out var fileVal) && !string.IsNullOrWhiteSpace(fileVal))
                    {
                        dllFileName = Path.GetFileName(fileVal.Trim());
                    }
                }
            }
            catch
            {
            }
        }

        if (string.IsNullOrWhiteSpace(dllFileName) && Directory.Exists(dirPath))
        {
            var existingDll = Directory.EnumerateFiles(dirPath, "*.dll", SearchOption.TopDirectoryOnly).FirstOrDefault();
            if (!string.IsNullOrEmpty(existingDll))
            {
                dllFileName = Path.GetFileName(existingDll);
            }
            else
            {
                var existingDisabled = Directory.EnumerateFiles(dirPath, "*.dll.disabled", SearchOption.TopDirectoryOnly).FirstOrDefault()
                                       ?? Directory.EnumerateFiles(dirPath, "*.disabled", SearchOption.TopDirectoryOnly).FirstOrDefault();
                if (!string.IsNullOrEmpty(existingDisabled))
                {
                    var name = Path.GetFileName(existingDisabled);
                    dllFileName = name.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase)
                        ? name[..^".disabled".Length]
                        : name;
                    if (!dllFileName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                    {
                        dllFileName += ".dll";
                    }
                }
            }
        }

        return new PluginTargetItem(folderName, displayName, dirPath, iniPath, dllFileName, isMainPlugin);
    }

    private string GetCurrentPluginFolderName() =>
        SelectedPlugin?.FolderName ?? PluginInjectionResolver.MainPluginFolderName;

    private string GetMainPluginFolderName() => GetCurrentPluginFolderName();

    public string GetCurrentPluginDirectory() =>
        SelectedPlugin?.DirectoryPath ?? Path.Combine(AppPaths.PluginsDir, PluginInjectionResolver.MainPluginFolderName);

    private string GetCurrentPluginEnabledPath()
    {
        var dir = GetCurrentPluginDirectory();
        var dllName = SelectedPlugin?.DllFileName;
        if (!string.IsNullOrWhiteSpace(dllName))
        {
            return Path.Combine(dir, dllName);
        }

        if (Directory.Exists(dir))
        {
            var found = Directory.EnumerateFiles(dir, "*.dll", SearchOption.TopDirectoryOnly).FirstOrDefault();
            if (!string.IsNullOrEmpty(found)) return found;
        }

        return Path.Combine(dir, PluginInjectionResolver.MainPluginDllName);
    }

    private string GetCurrentPluginDisabledPath()
    {
        var dir = GetCurrentPluginDirectory();
        var enabledPath = GetCurrentPluginEnabledPath();
        var dllDisabled = enabledPath + ".disabled";
        if (File.Exists(dllDisabled)) return dllDisabled;

        if (SelectedPlugin == null || SelectedPlugin.IsMainPlugin)
        {
            var legacyDisabled = Path.Combine(dir, PluginInjectionResolver.MainPluginDisabledName);
            if (File.Exists(legacyDisabled)) return legacyDisabled;
        }

        if (Directory.Exists(dir))
        {
            var anyDisabled = Directory.EnumerateFiles(dir, "*.disabled", SearchOption.TopDirectoryOnly).FirstOrDefault();
            if (!string.IsNullOrEmpty(anyDisabled)) return anyDisabled;
        }

        return dllDisabled;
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

    public string OverlayWarningText
    {
        get
        {
            var folder = GetCurrentPluginFolderName();
            var dllName = Path.GetFileName(GetCurrentPluginEnabledPath());
            return IsMainPluginDllMissing()
                ? $"未在 Plugins\\{folder} 目录中找到 {dllName}，请放置插件文件后再启用。"
                : $"当前插件（{SelectedPluginComboLabel}）已禁用，请在右上角功能菜单中开启。";
        }
    }

    private void CheckPluginStates()
    {
        var enabledPath = GetCurrentPluginEnabledPath();
        var disabledPath = GetCurrentPluginDisabledPath();

        if (File.Exists(enabledPath) && File.Exists(disabledPath))
        {
            try { File.Delete(disabledPath); } catch { }
        }

        _isMainPluginEnabled = File.Exists(enabledPath);
        OnPropertyChanged(nameof(IsMainPluginEnabled));
        RefreshUIState();
    }

    private void ChangeMainPluginState(bool enable)
    {
        if (enable && IsMainPluginDllMissing())
        {
            OnPropertyChanged(nameof(IsMainPluginEnabled));
            WeakReferenceMessenger.Default.Send(new NotificationMessage(
                "未找到插件 DLL",
                $"请先将 {Path.GetFileName(GetCurrentPluginEnabledPath())} 放入 Plugins\\{GetCurrentPluginFolderName()} 目录。",
                NotificationType.Error,
                6000));
            return;
        }

        var dir = GetCurrentPluginDirectory();
        var enabledPath = GetCurrentPluginEnabledPath();
        var disabledPath = GetCurrentPluginDisabledPath();

        Directory.CreateDirectory(dir);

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
        var subDir = GetCurrentPluginFolderName();
        _pluginDir = GetCurrentPluginDirectory();
        _iniPath = SelectedPlugin?.IniPath ?? Path.Combine(_pluginDir, "config.ini");

        var enabledPath = GetCurrentPluginEnabledPath();
        var disabledPath = GetCurrentPluginDisabledPath();
        _dllPath = File.Exists(disabledPath) ? disabledPath : enabledPath;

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
        !File.Exists(GetCurrentPluginEnabledPath()) && !File.Exists(GetCurrentPluginDisabledPath());

    public bool IsPluginCorrupted()
    {
        if (File.Exists(_dllPath))
        {
            return new FileInfo(_dllPath).Length < 10 * 1024;
        }

        return false;
    }
}
