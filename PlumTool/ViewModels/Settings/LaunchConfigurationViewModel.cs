/*
 * 游戏启动参数与注入器选项配置 ViewModel
 */

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PlumTool.Contracts.Services;
using PlumTool.Helpers;
using PlumTool.Models;
using PlumTool.Services;

namespace PlumTool.ViewModels;

public enum WindowModeType
{
    Normal,
    Popup,
    FullScreen
}

public partial class LaunchConfigurationViewModel : ObservableObject
{
    private readonly ILocalSettingsService _localSettingsService;
    private bool _isInitializing = true;
    private bool _isLoadingLaunchParams;
    private Task? _loadTask;

    public record MonitorItem(string DisplayName, int Index);

    public record InjectionModuleItem(string DisplayName, string Id);

    [ObservableProperty] private bool _isCustomLaunchParametersEnabled;
    [ObservableProperty] private string _customLaunchParameters = "";
    [ObservableProperty] private WindowModeType _launchArgsWindowMode = WindowModeType.Normal;
    [ObservableProperty] private string _launchArgsWidth = "";
    [ObservableProperty] private string _launchArgsHeight = "";
    [ObservableProperty] private string _customGameExeName = "";
    [ObservableProperty] private ObservableCollection<MonitorItem> _availableMonitors = new();
    [ObservableProperty] private MonitorItem? _selectedMonitor;
    [ObservableProperty] private int _launchArgsMonitorIndex;
    [ObservableProperty] private InjectionModuleItem? _selectedInjectionModule;
    [ObservableProperty] private bool _isPluginConflictCheckEnabled = true;
    [ObservableProperty] private bool _isPluginConflictMainDllOnly = true;
    [ObservableProperty] private bool _isReady;

    public List<InjectionModuleItem> InjectionModules { get; } = new()
    {
        new("内置 DLL 注入 (Launcher.dll)", "DLL"),
        new("独立 EXE 注入 (Launcher_2.exe)", "EXE")
    };

    public IRelayCommand<string> SetResolutionPresetCommand { get; }
    public IAsyncRelayCommand ResetGameExeNameCommand { get; }

    public LaunchConfigurationViewModel(ILocalSettingsService localSettingsService)
    {
        _localSettingsService = localSettingsService;
        ResetGameExeNameCommand = new AsyncRelayCommand(ResetGameExeNameAsync);
        SetResolutionPresetCommand = new RelayCommand<string>(value =>
        {
            var parts = value?.Split(' ');
            if (parts is not { Length: 2 }) return;
            LaunchArgsWidth = parts[0];
            LaunchArgsHeight = parts[1];
        });
    }

    public Task LoadAsync()
    {
        if (_loadTask is { IsCompleted: false }) return _loadTask;
        return _loadTask = LoadCoreAsync();
    }

    private async Task LoadCoreAsync()
    {
        IsReady = false;
        _isInitializing = true;
        _isLoadingLaunchParams = true;
        try
        {
            var isCustomParamsEnabled = await _localSettingsService.ReadSettingAsync("IsCustomLaunchParametersEnabled");
            IsCustomLaunchParametersEnabled = isCustomParamsEnabled != null && Convert.ToBoolean(isCustomParamsEnabled);

            var parameters = await _localSettingsService.ReadSettingAsync("CustomLaunchParameters");
            InitializeDefaultResolution();
            CustomLaunchParameters = parameters?.ToString() ?? "";
            LaunchArgsWindowMode = WindowModeType.Normal;
            LaunchArgsMonitorIndex = 0;
            ParseLaunchParameters(CustomLaunchParameters);

            var customExe = await _localSettingsService.ReadSettingAsync(GameExeManager.CustomExeNameKey);
            CustomGameExeName = customExe?.ToString() ?? "";

            var module = await _localSettingsService.ReadSettingAsync("InjectionModule");
            SelectedInjectionModule = InjectionModules.FirstOrDefault(item => item.Id == module?.ToString())
                                      ?? InjectionModules[0];

            var conflict = await _localSettingsService.ReadSettingAsync(PluginConflictSettings.CheckEnabledKey);
            IsPluginConflictCheckEnabled = conflict == null || Convert.ToBoolean(conflict);
            var mainOnly = await _localSettingsService.ReadSettingAsync(PluginConflictSettings.MainDllOnlyKey);
            IsPluginConflictMainDllOnly = mainOnly == null || Convert.ToBoolean(mainOnly);
            LoadMonitors();
            IsReady = true;
        }
        finally
        {
            _isLoadingLaunchParams = false;
            _isInitializing = false;
        }
    }

    partial void OnSelectedInjectionModuleChanged(InjectionModuleItem? value)
    {
        if (_isInitializing || value == null) return;
        _ = _localSettingsService.SaveSettingAsync("InjectionModule", value.Id);
    }

    partial void OnIsPluginConflictCheckEnabledChanged(bool value)
    {
        if (_isInitializing) return;
        _ = _localSettingsService.SaveSettingAsync(PluginConflictSettings.CheckEnabledKey, value);
    }

    partial void OnIsPluginConflictMainDllOnlyChanged(bool value)
    {
        if (_isInitializing) return;
        _ = _localSettingsService.SaveSettingAsync(PluginConflictSettings.MainDllOnlyKey, value);
    }

    partial void OnIsCustomLaunchParametersEnabledChanged(bool value)
    {
        if (_isInitializing) return;
        _ = _localSettingsService.SaveSettingAsync("IsCustomLaunchParametersEnabled", value);
    }
}
