/*
 * 精简游戏启动与注入服务核心定义
 */

using PlumTool.Contracts.Services;

namespace PlumTool.Services;

public partial class GameLauncherService : IGameLauncherService
{
    private readonly ILocalSettingsService _localSettingsService;
    private readonly IGameConfigService _gameConfigService;
    private readonly ILauncherService _launcherService;

    private bool _lastUseInjection;

    public GameLauncherService(
        ILocalSettingsService localSettingsService,
        IGameConfigService gameConfigService,
        ILauncherService launcherService)
    {
        _localSettingsService = localSettingsService;
        _gameConfigService = gameConfigService;
        _launcherService = launcherService;
    }
}
