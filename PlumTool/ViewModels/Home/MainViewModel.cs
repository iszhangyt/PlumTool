/*
 * 极简主页 ViewModel（游戏路径状态、注入开关、一键启动游戏与桌面快捷方式）
 */

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using PlumTool.Contracts.Services;
using PlumTool.Helpers;
using PlumTool.Messages;
using PlumTool.Services;

namespace PlumTool.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private readonly IGameLauncherService _gameLauncherService;
    private readonly IGameConfigService _gameConfigService;

    [ObservableProperty] private bool _isLaunching;
    [ObservableProperty] private bool _useInjection = true;
    [ObservableProperty] private string _gamePathSummary = "尚未配置游戏安装路径";
    [ObservableProperty] private string _launchStatusText = "就绪";
    [ObservableProperty] private bool _hasValidGamePath;
    [ObservableProperty] private string _injectionModuleLabel = "DLL 注入";
    [ObservableProperty] private string _launchButtonText = "注入启动游戏";

    public event EventHandler<LaunchResult>? LaunchCompleted;

    public MainViewModel(
        IGameLauncherService gameLauncherService,
        IGameConfigService gameConfigService)
    {
        _gameLauncherService = gameLauncherService;
        _gameConfigService = gameConfigService;

        WeakReferenceMessenger.Default.Register<GamePathChangedMessage>(this, (_, _) =>
        {
            _ = RefreshStateAsync();
        });
    }

    partial void OnUseInjectionChanged(bool value)
    {
        LaunchButtonText = value ? "注入启动游戏" : "普通启动游戏";
        _ = _gameLauncherService.SetUseInjectionAsync(value);
    }

    public async Task RefreshStateAsync()
    {
        try
        {
            var useInj = await _gameLauncherService.GetUseInjectionAsync();
            UseInjection = useInj;
            LaunchButtonText = useInj ? "注入启动游戏" : "普通启动游戏";

            var module = await _gameLauncherService.GetInjectionModuleAsync();
            InjectionModuleLabel = string.Equals(module, "EXE", StringComparison.OrdinalIgnoreCase)
                ? "EXE 注入 (Launcher_2.exe)"
                : "DLL 注入 (Launcher.dll)";

            var savedPath = await _gameConfigService.GetSavedGamePathAsync();
            if (!string.IsNullOrWhiteSpace(savedPath) && Directory.Exists(savedPath))
            {
                var config = await _gameConfigService.LoadGameConfigAsync(savedPath);
                HasValidGamePath = true;
                GamePathSummary = config != null
                    ? $"{config.ServerType} · 版本 {config.Version}"
                    : savedPath;
            }
            else
            {
                HasValidGamePath = false;
                GamePathSummary = "尚未配置游戏安装路径，请前往设置页选择";
            }
        }
        catch (Exception ex)
        {
            DebugLog.Info("MainViewModel", $"刷新主页状态失败: {ex.Message}");
        }
    }

    [RelayCommand]
    private async Task LaunchGameAsync()
    {
        if (IsLaunching) return;

        IsLaunching = true;
        LaunchStatusText = UseInjection ? "正在执行注入启动..." : "正在启动游戏...";
        try
        {
            var result = await _gameLauncherService.LaunchGameAsync();
            LaunchStatusText = result.Success ? "已拉起游戏进程" : result.ErrorMessage;
            LaunchCompleted?.Invoke(this, result);
        }
        finally
        {
            IsLaunching = false;
        }
    }
}
