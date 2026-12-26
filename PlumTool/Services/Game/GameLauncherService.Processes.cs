/*
 * 游戏进程权限检查与普通模式启动
 */

using System.Diagnostics;
using System.Security.Principal;

namespace PlumTool.Services;

public partial class GameLauncherService
{
    public bool IsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var principal = new WindowsPrincipal(identity);
        return principal.IsInRole(WindowsBuiltInRole.Administrator);
    }

    private static bool StartGameNormally(string exePath, string args, string workingDir, LaunchFlowLog log)
    {
        try
        {
            log.AppendLine($"[LaunchFlow] 普通启动游戏: '{exePath}' (参数: '{args}')");

            Process.Start(new ProcessStartInfo
            {
                FileName = exePath,
                Arguments = args,
                WorkingDirectory = workingDir,
                UseShellExecute = true
            });

            return true;
        }
        catch (Exception ex)
        {
            log.AppendLine($"[LaunchFlow] 普通启动失败: {ex.Message}");
            return false;
        }
    }
}
