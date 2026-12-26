/*
 * 纯本地游戏目录配置读取服务
 */

using CommunityToolkit.Mvvm.ComponentModel;
using PlumTool.Contracts.Services;

namespace PlumTool.Services;

public interface IGameConfigService
{
    Task<GameConfig?> LoadGameConfigAsync(string gamePath);
    Task SaveGamePathAsync(string gamePath);
    Task<string?> GetSavedGamePathAsync();
}

public class GameConfig : ObservableObject
{
    private string _gamePath = string.Empty;
    private string _version = string.Empty;
    private string _serverType = string.Empty;

    public string GamePath
    {
        get => _gamePath;
        set => SetProperty(ref _gamePath, value);
    }

    public string Version
    {
        get => _version;
        set => SetProperty(ref _version, value);
    }

    public string ServerType
    {
        get => _serverType;
        set => SetProperty(ref _serverType, value);
    }
}

public class GameConfigService : IGameConfigService
{
    private const string SettingsKey = "GameInstallationPath";
    private readonly ILocalSettingsService _localSettingsService;

    public GameConfigService(ILocalSettingsService localSettingsService)
    {
        _localSettingsService = localSettingsService;
    }

    public async Task<GameConfig?> LoadGameConfigAsync(string gamePath)
    {
        if (string.IsNullOrEmpty(gamePath) || !Directory.Exists(gamePath))
        {
            return null;
        }

        try
        {
            var config = new GameConfig { GamePath = gamePath };
            var configPath = Path.Combine(gamePath, "config.ini");

            if (File.Exists(configPath))
            {
                var content = await File.ReadAllTextAsync(configPath);
                var versionLine = content.Split('\n')
                    .FirstOrDefault(line => line.StartsWith("game_version=", StringComparison.OrdinalIgnoreCase));
                if (versionLine != null)
                {
                    var parts = versionLine.Split('=', 2);
                    if (parts.Length > 1)
                    {
                        config.Version = parts[1].Trim();
                    }
                }
            }
            else
            {
                config.Version = "未检测到版本信息";
            }

            if (File.Exists(Path.Combine(gamePath, "YuanShen.exe")))
            {
                config.ServerType = "国服 (CN)";
            }
            else if (File.Exists(Path.Combine(gamePath, "GenshinImpact.exe")))
            {
                config.ServerType = "国际服 (OS)";
            }
            else
            {
                config.ServerType = "未知";
            }

            return config;
        }
        catch
        {
            return null;
        }
    }

    public async Task SaveGamePathAsync(string gamePath)
    {
        await _localSettingsService.SaveSettingAsync(SettingsKey, gamePath);
    }

    public async Task<string?> GetSavedGamePathAsync()
    {
        var result = await _localSettingsService.ReadSettingAsync(SettingsKey);
        return result?.ToString();
    }
}
