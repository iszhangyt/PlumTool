/*
 * 注入启动辅助：纯本地同名 DLL 冲突拦截、EXE 注入模块拉起、UAC 提权子进程拉起
 */

using System.ComponentModel;
using System.Diagnostics;
using PlumTool.Helpers;

namespace PlumTool.Services;

public partial class GameLauncherService
{
    private LaunchResult? BlockInjectionForPluginDllConflicts(LaunchFlowLog logBuilder)
    {
        foreach (var quarantined in PluginInjectionGuard.QuarantineRootStrayFiles())
        {
            logBuilder.AppendLine($"[LaunchFlow] 已隔离插件根目录游离文件: '{Path.GetFileName(quarantined)}'");
        }

        var conflicts = PluginInjectionGuard.FindDuplicateDllNames(PluginConflictSettings.Read());
        if (conflicts.Count == 0) return null;

        logBuilder.AppendLine($"[LaunchFlow] 检测到 {conflicts.Count} 组同名插件 DLL 冲突，已取消注入");
        foreach (var conflict in conflicts)
        {
            logBuilder.AppendLine($"[LaunchFlow] 冲突 DLL: {conflict.DllName}");
            foreach (var candidate in conflict.Candidates)
            {
                logBuilder.AppendLine($"[LaunchFlow] 候选路径: '{candidate.FilePath}' ({candidate.LastWriteTime:yyyy-MM-dd HH:mm:ss})");
            }
        }

        return new LaunchResult
        {
            Success = false,
            ErrorMessage = "检测到多个插件目录存在同名 DLL，请清理重复插件后再启动。",
            DetailLog = logBuilder.ToString(),
            PluginDllConflicts = conflicts
        };
    }

    private Task<bool> LaunchViaExeModuleAsync(string gameExePath, string arguments, LaunchFlowLog log)
    {
        try
        {
            var launcher2Path = Path.Combine(AppContext.BaseDirectory, "Launcher_2.exe");
            if (!File.Exists(launcher2Path))
            {
                log.AppendLine($"[LaunchFlow] EXE 注入失败：未找到 '{launcher2Path}'");
                return Task.FromResult(false);
            }

            var launchArgs = QuoteArgument(gameExePath);
            if (!string.IsNullOrWhiteSpace(arguments))
            {
                launchArgs += " " + arguments;
            }

            var psi = new ProcessStartInfo
            {
                FileName = launcher2Path,
                Arguments = launchArgs,
                UseShellExecute = true,
                Verb = "runas",
                WorkingDirectory = Path.GetDirectoryName(launcher2Path)
            };

            Process.Start(psi);
            log.AppendLine("[LaunchFlow] 已通过 Launcher_2.exe 拉起注入");
            return Task.FromResult(true);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            log.AppendLine("[LaunchFlow] 用户取消了管理员权限授权");
            return Task.FromResult(false);
        }
        catch (Exception ex)
        {
            log.AppendLine($"[LaunchFlow] EXE 注入异常: {ex.Message}");
            return Task.FromResult(false);
        }
    }

    private async Task<(bool Started, string? Failure)> LaunchViaElevatedProcessAsync(
        string gameExePath,
        string arguments,
        LaunchFlowLog log,
        CancellationToken cancellationToken)
    {
        try
        {
            var currentExe = Process.GetCurrentProcess().MainModule?.FileName ?? Environment.ProcessPath;
            if (string.IsNullOrEmpty(currentExe))
            {
                log.AppendLine("[LaunchFlow] 无法获取当前程序路径");
                return (false, null);
            }

            var psi = new ProcessStartInfo
            {
                FileName = currentExe,
                Arguments = BuildElevatedArgumentString(gameExePath, arguments),
                UseShellExecute = true,
                Verb = "runas",
                WorkingDirectory = Path.GetDirectoryName(currentExe)
            };

            ElevatedInjectionResultFile.Clear();

            using var process = Process.Start(psi);
            if (process == null)
            {
                log.AppendLine("[LaunchFlow] 无法启动管理员提权注入进程");
                return (false, null);
            }

            try
            {
                await process.WaitForExitAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                try
                {
                    if (!process.HasExited) process.Kill();
                }
                catch
                {
                }

                return (false, null);
            }

            log.AppendLine($"[LaunchFlow] 提权注入进程退出 (ExitCode={process.ExitCode})");
            if (process.ExitCode == 0)
            {
                return (true, null);
            }

            var failureMessage = ElevatedInjectionResultFile.Consume();
            return (false, failureMessage);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            log.AppendLine("[LaunchFlow] 用户取消了 UAC 提权");
            return (false, null);
        }
        catch (Exception ex)
        {
            log.AppendLine($"[LaunchFlow] 提权注入过程异常: {ex.Message}");
            return (false, null);
        }
    }
}
