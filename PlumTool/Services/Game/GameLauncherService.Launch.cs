/*
 * 精简游戏启动主流程（无账号/版本拦截/签名校验/遥测耦合）
 */

using System.Text;
using CommunityToolkit.Mvvm.Messaging;
using PlumTool.Helpers;
using PlumTool.Messages;

namespace PlumTool.Services;

public partial class GameLauncherService
{
    public async Task<LaunchResult> LaunchGameAsync(CancellationToken cancellationToken = default)
    {
        var result = new LaunchResult { Success = false, ErrorMessage = "未知启动错误" };
        var logBuilder = new LaunchFlowLog();

        try
        {
            logBuilder.AppendLine("[LaunchFlow] 开始启动游戏");

            var gamePath = await GetGamePathAsync();
            if (string.IsNullOrEmpty(gamePath) || !Directory.Exists(gamePath))
            {
                result.ErrorMessage = "游戏路径未设置或目录不存在，请先在设置中配置游戏安装路径。";
                result.DetailLog = logBuilder.ToString();
                return result;
            }

            var exeNames = await GameExeManager.GetExeNamesAsync();
            var foundExes = exeNames.Where(name => File.Exists(Path.Combine(gamePath, name))).ToList();
            if (foundExes.Count == 0)
            {
                result.ErrorMessage = $"未在游戏目录中找到可执行文件（期望：{string.Join(" / ", exeNames)}）。";
                result.DetailLog = logBuilder.ToString();
                return result;
            }

            var gameExePath = Path.Combine(gamePath, foundExes[0]);
            var arguments = await BuildLaunchArgumentsAsync();
            var useInjection = await GetUseInjectionAsync();

            logBuilder.AppendLine($"[LaunchFlow] 游戏可执行文件: '{gameExePath}'");
            logBuilder.AppendLine($"[LaunchFlow] 启动参数: '{arguments}'");
            logBuilder.AppendLine($"[LaunchFlow] 注入模式: {(useInjection ? "开启" : "关闭")}");

            if (useInjection)
            {
                var conflictResult = BlockInjectionForPluginDllConflicts(logBuilder);
                if (conflictResult != null)
                {
                    return conflictResult;
                }
            }

            if (cancellationToken.IsCancellationRequested)
            {
                return BuildCancelledResult(logBuilder);
            }

            bool gameStarted;
            string? failureDetail = null;

            if (useInjection)
            {
                var injectionModule = await GetInjectionModuleAsync();
                logBuilder.AppendLine($"[LaunchFlow] 注入执行器: {injectionModule}");

                if (string.Equals(injectionModule, "EXE", StringComparison.OrdinalIgnoreCase))
                {
                    gameStarted = await LaunchViaExeModuleAsync(gameExePath, arguments, logBuilder);
                    if (!gameStarted)
                    {
                        failureDetail = "EXE 注入器（Launcher_2.exe）未找到或管理员授权被取消。";
                    }
                }
                else
                {
                    var targetDllPath = PluginInjectionResolver.ResolvePrimaryDllPath(
                        AppPaths.PluginsDir,
                        _launcherService.GetDefaultDllPath());

                    logBuilder.AppendLine($"[LaunchFlow] 主插件 DLL: '{targetDllPath}'");

                    if (IsAdministrator())
                    {
                        var code = _launcherService.LaunchGameAndInject(
                            gameExePath, targetDllPath, arguments, out var err, out _);
                        gameStarted = code == 0;
                        if (!gameStarted)
                        {
                            failureDetail = string.IsNullOrWhiteSpace(err)
                                ? $"DLL 注入启动失败（错误码 {code}），请确认程序目录下存在 Launcher.dll。"
                                : err;
                        }
                    }
                    else
                    {
                        var elevated = await LaunchViaElevatedProcessAsync(
                            gameExePath, arguments, logBuilder, cancellationToken);
                        gameStarted = elevated.Started;
                        failureDetail = elevated.Failure;
                    }
                }
            }
            else
            {
                gameStarted = StartGameNormally(gameExePath, arguments, gamePath, logBuilder);
            }

            if (cancellationToken.IsCancellationRequested)
            {
                return BuildCancelledResult(logBuilder);
            }

            if (!gameStarted)
            {
                result.ErrorMessage = string.IsNullOrWhiteSpace(failureDetail)
                    ? "游戏启动失败，请确认已将 Launcher.dll / Launcher_2.exe 及插件文件放置到程序目录。"
                    : failureDetail;
                result.DetailLog = logBuilder.ToString();
                return result;
            }

            result.Success = true;
            result.ErrorMessage = string.Empty;
            result.DetailLog = logBuilder.ToString();
            return result;
        }
        catch (OperationCanceledException)
        {
            return BuildCancelledResult(logBuilder);
        }
        catch (Exception ex)
        {
            logBuilder.AppendLine($"[LaunchFlow] 启动异常: {ex.Message}");
            result.ErrorMessage = $"启动异常：{ex.Message}";
            result.DetailLog = logBuilder.ToString();
            return result;
        }
    }

    private static LaunchResult BuildCancelledResult(LaunchFlowLog log) => new()
    {
        Success = false,
        Cancelled = true,
        ErrorMessage = "启动已取消。",
        DetailLog = log.ToString()
    };

    private sealed class LaunchFlowLog
    {
        private readonly StringBuilder _sb = new();

        public void AppendLine(string line)
        {
            _sb.AppendLine(line);
            DebugLog.Info("GameLauncherService", line);
        }

        public override string ToString() => _sb.ToString();
    }
}
