/*
 * 游戏启动与注入服务契约
 */

using PlumTool.Services;

namespace PlumTool.Contracts.Services;

public interface IGameLauncherService
{
    bool IsGamePathSelected();
    string GetGamePath();
    Task SaveGamePathAsync(string path);

    Task<bool> GetUseInjectionAsync();
    Task SetUseInjectionAsync(bool useInjection);

    Task<string> GetInjectionModuleAsync();
    Task SetInjectionModuleAsync(string module);

    Task<string> GetCustomLaunchParametersAsync();
    Task SetCustomLaunchParametersAsync(string parameters);

    Task<bool> GetIsCustomLaunchParametersEnabledAsync();
    Task SetIsCustomLaunchParametersEnabledAsync(bool enabled);

    Task<LaunchResult> LaunchGameAsync(CancellationToken cancellationToken = default);
}
