/*
 * 精简设置页 ViewModel（游戏路径、注入方式、主题、官方/本地静态壁纸与目录入口）
 */

using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.UI.Xaml;
using PlumTool.Contracts.Services;
using PlumTool.Helpers;
using PlumTool.Messages;
using PlumTool.Services;
using PlumTool.Services.Background;
using Windows.Storage.Pickers;

namespace PlumTool.ViewModels;

public partial class SettingsViewModel : ObservableObject
{
    private readonly ILocalSettingsService _localSettings;
    private readonly IGameConfigService _gameConfigService;
    private readonly IGameLauncherService _gameLauncherService;
    private readonly IThemeSelectorService _themeSelectorService;
    private readonly IBackgroundRenderer _backgroundRenderer;

    private bool _isLoading = true;

    [ObservableProperty] private string _gamePath = string.Empty;
    [ObservableProperty] private string _gameInfoSummary = "未配置游戏目录";
    [ObservableProperty] private int _injectionModuleIndex;
    [ObservableProperty] private bool _isConflictCheckEnabled = true;
    [ObservableProperty] private bool _isConflictMainDllOnly = true;

    [ObservableProperty] private int _themeIndex;
    [ObservableProperty] private int _backgroundSourceIndex;
    [ObservableProperty] private string _customBackgroundPath = string.Empty;
    [ObservableProperty] private bool _isCustomBackgroundSelected;

    public string AppVersionText => $"PlumTool v{AppVersionHelper.NumericVersion}";
    public string DataDirectoryPath => AppPaths.RootDir;
    public string PluginsDirectoryPath => AppPaths.PluginsDir;

    public SettingsViewModel(
        ILocalSettingsService localSettings,
        IGameConfigService gameConfigService,
        IGameLauncherService gameLauncherService,
        IThemeSelectorService themeSelectorService,
        IBackgroundRenderer backgroundRenderer)
    {
        _localSettings = localSettings;
        _gameConfigService = gameConfigService;
        _gameLauncherService = gameLauncherService;
        _themeSelectorService = themeSelectorService;
        _backgroundRenderer = backgroundRenderer;
    }

    public async Task LoadAsync()
    {
        _isLoading = true;
        try
        {
            GamePath = await _gameConfigService.GetSavedGamePathAsync() ?? string.Empty;
            await RefreshGameInfoAsync();

            var module = await _gameLauncherService.GetInjectionModuleAsync();
            InjectionModuleIndex = string.Equals(module, "EXE", StringComparison.OrdinalIgnoreCase) ? 1 : 0;

            var conflictEnabled = await _localSettings.ReadSettingAsync(PluginConflictSettings.CheckEnabledKey);
            IsConflictCheckEnabled = conflictEnabled == null || Convert.ToBoolean(conflictEnabled);

            var mainOnly = await _localSettings.ReadSettingAsync(PluginConflictSettings.MainDllOnlyKey);
            IsConflictMainDllOnly = mainOnly == null || Convert.ToBoolean(mainOnly);

            ThemeIndex = _themeSelectorService.Theme switch
            {
                ElementTheme.Light => 1,
                ElementTheme.Dark => 2,
                _ => 0
            };

            var bgSource = (await _localSettings.ReadSettingAsync(LocalSettingsService.BackgroundSourceKey))?.ToString() ?? "Official";
            var bgServer = (await _localSettings.ReadSettingAsync(LocalSettingsService.BackgroundServerKey))?.ToString() ?? "CN";
            CustomBackgroundPath = (await _localSettings.ReadSettingAsync(LocalSettingsService.CustomBackgroundPathKey))?.ToString() ?? string.Empty;

            BackgroundSourceIndex = string.Equals(bgSource, "Custom", StringComparison.OrdinalIgnoreCase)
                ? 2
                : string.Equals(bgServer, "OS", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            IsCustomBackgroundSelected = BackgroundSourceIndex == 2;
        }
        finally
        {
            _isLoading = false;
        }
    }

    private async Task RefreshGameInfoAsync()
    {
        if (string.IsNullOrWhiteSpace(GamePath) || !Directory.Exists(GamePath))
        {
            GameInfoSummary = "未配置有效游戏目录";
            return;
        }

        var cfg = await _gameConfigService.LoadGameConfigAsync(GamePath);
        GameInfoSummary = cfg != null
            ? $"检测到：{cfg.ServerType} · 版本 {cfg.Version}"
            : "目录存在，但未读取到完整游戏信息";
    }

    partial void OnInjectionModuleIndexChanged(int value)
    {
        if (_isLoading) return;
        _ = _gameLauncherService.SetInjectionModuleAsync(value == 1 ? "EXE" : "DLL");
    }

    partial void OnIsConflictCheckEnabledChanged(bool value)
    {
        if (_isLoading) return;
        _ = _localSettings.SaveSettingAsync(PluginConflictSettings.CheckEnabledKey, value);
    }

    partial void OnIsConflictMainDllOnlyChanged(bool value)
    {
        if (_isLoading) return;
        _ = _localSettings.SaveSettingAsync(PluginConflictSettings.MainDllOnlyKey, value);
    }

    partial void OnThemeIndexChanged(int value)
    {
        if (_isLoading) return;
        var theme = value switch
        {
            1 => ElementTheme.Light,
            2 => ElementTheme.Dark,
            _ => ElementTheme.Default
        };
        _ = _themeSelectorService.SetThemeAsync(theme);
    }

    partial void OnBackgroundSourceIndexChanged(int value)
    {
        IsCustomBackgroundSelected = value == 2;
        if (_isLoading) return;
        _ = ApplyBackgroundSourceAsync(value);
    }

    private async Task ApplyBackgroundSourceAsync(int index)
    {
        if (index == 2)
        {
            await _localSettings.SaveSettingAsync(LocalSettingsService.BackgroundSourceKey, "Custom");
        }
        else
        {
            await _localSettings.SaveSettingAsync(LocalSettingsService.BackgroundSourceKey, "Official");
            await _localSettings.SaveSettingAsync(LocalSettingsService.BackgroundServerKey, index == 1 ? "OS" : "CN");
        }

        WeakReferenceMessenger.Default.Send(new BackgroundRefreshMessage());
    }

    [RelayCommand]
    private async Task AutoDetectGamePathAsync()
    {
        var detected = await GamePathFinder.FindGamePathAsync();
        if (string.IsNullOrWhiteSpace(detected))
        {
            WeakReferenceMessenger.Default.Send(new NotificationMessage(
                "未找到游戏目录",
                "未能在注册表或常见默认路径中自动识别游戏，请手动选择游戏安装目录。",
                NotificationType.Warning,
                5000));
            return;
        }

        GamePath = detected;
        await _gameConfigService.SaveGamePathAsync(detected);
        await RefreshGameInfoAsync();
        WeakReferenceMessenger.Default.Send(new GamePathChangedMessage(detected));
        WeakReferenceMessenger.Default.Send(new NotificationMessage(
            "自动识别成功",
            $"已识别游戏目录：{detected}",
            NotificationType.Success,
            4000));
    }

    [RelayCommand]
    private async Task BrowseGamePathAsync()
    {
        var folder = await FilePickerService.PickFolderAsync(null, PickerLocationId.ComputerFolder);
        if (string.IsNullOrWhiteSpace(folder)) return;

        GamePath = folder;
        await _gameConfigService.SaveGamePathAsync(folder);
        await RefreshGameInfoAsync();
        WeakReferenceMessenger.Default.Send(new GamePathChangedMessage(folder));
        WeakReferenceMessenger.Default.Send(new NotificationMessage(
            "游戏路径已保存",
            folder,
            NotificationType.Success,
            3500));
    }

    [RelayCommand]
    private async Task BrowseCustomBackgroundAsync()
    {
        var file = await FilePickerService.PickOpenFileAsync(
            null,
            new[] { ("静态图片文件", new[] { ".png", ".jpg", ".jpeg", ".bmp", ".webp" }) },
            PickerLocationId.PicturesLibrary);

        if (string.IsNullOrWhiteSpace(file)) return;

        CustomBackgroundPath = file;
        await _localSettings.SaveSettingAsync(LocalSettingsService.CustomBackgroundPathKey, file);
        await _localSettings.SaveSettingAsync(LocalSettingsService.BackgroundSourceKey, "Custom");
        BackgroundSourceIndex = 2;
        WeakReferenceMessenger.Default.Send(new BackgroundRefreshMessage());
    }

    [RelayCommand]
    private void RefreshWallpaper()
    {
        _backgroundRenderer.ClearImageCaches();
        WeakReferenceMessenger.Default.Send(new BackgroundRefreshMessage());
        WeakReferenceMessenger.Default.Send(new NotificationMessage(
            "壁纸已刷新",
            "正在重新同步主页壁纸。",
            NotificationType.Information,
            2500));
    }

    [RelayCommand]
    private void OpenGameFolder()
    {
        if (!string.IsNullOrWhiteSpace(GamePath) && Directory.Exists(GamePath))
        {
            OpenFolder(GamePath);
        }
    }

    [RelayCommand]
    private void OpenPluginsFolder()
    {
        Directory.CreateDirectory(AppPaths.PluginsDir);
        OpenFolder(AppPaths.PluginsDir);
    }

    [RelayCommand]
    private void OpenDataFolder()
    {
        AppPaths.EnsureDirectories();
        OpenFolder(AppPaths.RootDir);
    }

    private static void OpenFolder(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true, Verb = "open" });
        }
        catch
        {
        }
    }
}
