/*
 * 游戏启动配置项与启动命令行参数构建
 */

using System.Text;
using PlumTool.Helpers;

namespace PlumTool.Services;

public partial class GameLauncherService
{
    public const string GamePathKey = "GameInstallationPath";
    public const string UseInjectionKey = "UseInjection";
    public const string InjectionModuleKey = "InjectionModule";
    public const string CustomLaunchParametersKey = "CustomLaunchParameters";
    public const string IsCustomLaunchParametersEnabledKey = "IsCustomLaunchParametersEnabled";

    public bool IsGamePathSelected()
    {
        try
        {
            var savedPath = GetGamePath();
            return !string.IsNullOrEmpty(savedPath) && Directory.Exists(savedPath);
        }
        catch
        {
            return false;
        }
    }

    public async Task<string> GetGamePathAsync()
    {
        var pathObj = await _localSettingsService.ReadSettingAsync(GamePathKey);
        var path = pathObj?.ToString() ?? string.Empty;
        return string.IsNullOrEmpty(path) ? string.Empty : path.Trim('"').Trim();
    }

    public string GetGamePath() => GetGamePathAsync().GetAwaiter().GetResult();

    public async Task SaveGamePathAsync(string path)
    {
        var normalized = string.IsNullOrEmpty(path) ? string.Empty : path.Trim('"').Trim();
        await _localSettingsService.SaveSettingAsync(GamePathKey, normalized);
    }

    public async Task<bool> GetUseInjectionAsync()
    {
        var obj = await _localSettingsService.ReadSettingAsync(UseInjectionKey);
        var useInjection = obj == null || Convert.ToBoolean(obj);
        _lastUseInjection = useInjection;
        return useInjection;
    }

    public async Task SetUseInjectionAsync(bool useInjection)
    {
        if (useInjection == _lastUseInjection) return;
        _lastUseInjection = useInjection;
        await _localSettingsService.SaveSettingAsync(UseInjectionKey, useInjection);
    }

    public async Task<string> GetInjectionModuleAsync()
    {
        var obj = await _localSettingsService.ReadSettingAsync(InjectionModuleKey);
        var mode = obj?.ToString();
        return string.Equals(mode, "EXE", StringComparison.OrdinalIgnoreCase) ? "EXE" : "DLL";
    }

    public async Task SetInjectionModuleAsync(string module)
    {
        var normalized = string.Equals(module, "EXE", StringComparison.OrdinalIgnoreCase) ? "EXE" : "DLL";
        await _localSettingsService.SaveSettingAsync(InjectionModuleKey, normalized);
    }

    public async Task<string> GetCustomLaunchParametersAsync()
    {
        var obj = await _localSettingsService.ReadSettingAsync(CustomLaunchParametersKey);
        return obj?.ToString() ?? string.Empty;
    }

    public async Task SetCustomLaunchParametersAsync(string parameters)
    {
        await _localSettingsService.SaveSettingAsync(CustomLaunchParametersKey, parameters);
    }

    public async Task<bool> GetIsCustomLaunchParametersEnabledAsync()
    {
        var obj = await _localSettingsService.ReadSettingAsync(IsCustomLaunchParametersEnabledKey);
        return obj != null && Convert.ToBoolean(obj);
    }

    public async Task SetIsCustomLaunchParametersEnabledAsync(bool enabled)
    {
        await _localSettingsService.SaveSettingAsync(IsCustomLaunchParametersEnabledKey, enabled);
    }

    private async Task<string> BuildLaunchArgumentsAsync()
    {
        var args = new StringBuilder();
        var isCustomParamsEnabled = await GetIsCustomLaunchParametersEnabledAsync();
        if (isCustomParamsEnabled)
        {
            var customParams = (await GetCustomLaunchParametersAsync()).Trim('"').Trim();
            if (!string.IsNullOrWhiteSpace(customParams))
            {
                args.Append(customParams);
            }
        }

        return args.ToString();
    }
}
