/*
 * PlumTool 应用激活与主题初始化服务
 */

using PlumTool.Contracts.Services;

namespace PlumTool.Services;

public class ActivationService : IActivationService
{
    private readonly IThemeSelectorService _themeSelectorService;

    public ActivationService(IThemeSelectorService themeSelectorService)
    {
        _themeSelectorService = themeSelectorService;
    }

    public async Task ActivateAsync(object activationArgs)
    {
        await _themeSelectorService.InitializeAsync().ConfigureAwait(false);
        App.MainWindow.Activate();
        await _themeSelectorService.SetRequestedThemeAsync();
    }
}
