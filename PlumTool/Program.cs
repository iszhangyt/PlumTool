/*
 * PlumTool 程序入口（支持单实例激活与 --elevated-inject 静默提权一键注入）
 */

using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;
using PlumTool.Helpers;
using PlumTool.Services;

namespace PlumTool;

public static class Program
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBox(IntPtr hWnd, string text, string caption, uint type);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(uint dwProcessId);

    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Length > 0 && string.Equals(args[0], "--elevated-inject", StringComparison.OrdinalIgnoreCase))
        {
            AppPaths.EnsureDirectories();
            RunElevatedInjection(args);
            return;
        }

        const string instanceKey = "PlumTool";

        if (args.Length > 0 && string.Equals(args[0], "restart", StringComparison.OrdinalIgnoreCase))
        {
            const int maxRetries = 50;
            const int retryDelayMs = 100;
            for (var i = 0; i < maxRetries; i++)
            {
                var instance = AppInstance.FindOrRegisterForKey(instanceKey);
                if (instance.IsCurrent)
                {
                    goto startApp;
                }

                instance.UnregisterKey();
                Thread.Sleep(retryDelayMs);
            }
        }

        var mainInstance = AppInstance.FindOrRegisterForKey(instanceKey);
        if (!mainInstance.IsCurrent)
        {
            // 将新启动实例的前台窗口权限正式移交给已运行的主实例，确保其可被系统允许置前显示
            AllowSetForegroundWindow(mainInstance.ProcessId != 0 ? mainInstance.ProcessId : unchecked((uint)-1));
            var activationArgs = AppInstance.GetCurrent().GetActivatedEventArgs();
            mainInstance.RedirectActivationToAsync(activationArgs).AsTask().Wait();
            return;
        }

        startApp:
        Application.Start((p) =>
        {
            var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
            SynchronizationContext.SetSynchronizationContext(context);
            new App();
        });
    }

    private static void RunElevatedInjection(string[] args)
    {
        var exitCode = 1;
        try
        {
            if (args.Length < 2)
            {
                return;
            }

            var gameExePath = args[1];
            var launcher = new LauncherService();

            string dllPath;
            string commandLineArgs;
            var separatorIndex = Array.IndexOf(args, "--", 2);
            if (separatorIndex == -1 &&
                TryParseLegacyElevatedInjection(args, out var legacyDllPath, out var legacyCommandLineArgs))
            {
                dllPath = string.IsNullOrEmpty(legacyDllPath) ? ResolveInjectDllPath(launcher) : legacyDllPath;
                commandLineArgs = legacyCommandLineArgs;
            }
            else
            {
                if (separatorIndex == -1)
                {
                    return;
                }

                // 清理根目录遗留的游离插件文件，执行纯本地同名 DLL 冲突检测
                foreach (var quarantined in PluginInjectionGuard.QuarantineRootStrayFiles())
                {
                    DebugLog.Info("Program", $"已隔离插件根目录游离文件: {quarantined}");
                }

                var conflicts = PluginInjectionGuard.FindDuplicateDllNames(PluginConflictSettings.Read());
                if (conflicts.Count > 0)
                {
                    MessageBox(IntPtr.Zero,
                        PluginInjectionGuard.BuildConflictReport(conflicts),
                        "检测到同名插件 DLL 冲突",
                        0x30);
                    exitCode = 4;
                    return;
                }

                dllPath = ResolveInjectDllPath(launcher);

                // 应用命令行传入的预设（桌面快捷方式可携带 --preset <ID>）
                for (var i = 2; i < separatorIndex; i++)
                {
                    if (string.Equals(args[i], "--preset", StringComparison.OrdinalIgnoreCase) && i + 1 < separatorIndex)
                    {
                        ApplyPreset(args[++i], Path.GetDirectoryName(dllPath) ?? string.Empty);
                    }
                }

                commandLineArgs = string.Join(" ", args
                    .Skip(separatorIndex + 1)
                    .Select(argument => GameLauncherService.QuoteArgument(argument)));
            }

            var injectionModule = LocalSettingsService.ReadRawSettingFromDisk(GameLauncherService.InjectionModuleKey);
            if (string.Equals(injectionModule?.Trim().Trim('"'), "EXE", StringComparison.OrdinalIgnoreCase))
            {
                var launcher2Path = Path.Combine(AppContext.BaseDirectory, "Launcher_2.exe");
                if (!File.Exists(launcher2Path))
                {
                    var missingMsg = $"未找到 EXE 注入器：{launcher2Path}";
                    ElevatedInjectionResultFile.Write(missingMsg);
                    MessageBox(IntPtr.Zero, missingMsg, "PlumTool 注入失败", 0x10);
                    exitCode = 1;
                    return;
                }

                var exeArgs = GameLauncherService.QuoteArgument(gameExePath);
                if (!string.IsNullOrWhiteSpace(commandLineArgs))
                {
                    exeArgs += " " + commandLineArgs;
                }

                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = launcher2Path,
                    Arguments = exeArgs,
                    UseShellExecute = true,
                    WorkingDirectory = Path.GetDirectoryName(launcher2Path)
                });
                exitCode = 0;
                return;
            }

            var result = launcher.LaunchGameAndInject(gameExePath, dllPath, commandLineArgs, out var errorMessage, out _);
            if (result != 0)
            {
                var failureMessage = $"游戏注入启动失败（错误码 {result}）：\n{errorMessage}";
                ElevatedInjectionResultFile.Write(failureMessage);
                MessageBox(IntPtr.Zero, failureMessage, "PlumTool 注入失败", 0x10);
            }

            exitCode = result == 0 ? 0 : 1;
        }
        catch (Exception ex)
        {
            var exceptionMessage = $"游戏注入启动发生异常：\n{ex.Message}";
            ElevatedInjectionResultFile.Write(exceptionMessage);
            MessageBox(IntPtr.Zero, exceptionMessage, "PlumTool 注入异常", 0x10);
        }
        finally
        {
            Environment.Exit(exitCode);
        }
    }

    private static bool TryParseLegacyElevatedInjection(string[] args, out string dllPath, out string commandLineArgs)
    {
        dllPath = string.Empty;
        commandLineArgs = string.Empty;

        if (args.Length != 5 ||
            !int.TryParse(args[3], out _) ||
            (!string.IsNullOrEmpty(args[2]) &&
             !string.Equals(Path.GetExtension(args[2]), ".dll", StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        dllPath = args[2];
        commandLineArgs = args[4];
        return true;
    }

    private static string ResolveInjectDllPath(LauncherService launcher)
    {
        return PluginInjectionResolver.ResolvePrimaryDllPath(
            AppPaths.PluginsDir,
            launcher.GetDefaultDllPath());
    }

    private static void ApplyPreset(string presetId, string pluginDirectory)
    {
        var fallbackPresetsRoot = Path.Combine(AppPaths.RootDir, "Data", "PluginPresets");
        var result = PluginInjectionResolver.TryApplyPreset(
            presetId,
            pluginDirectory,
            AppPaths.PluginsDir,
            AppPaths.PluginPresetsDir,
            fallbackPresetsRoot,
            (iniPath, dict) =>
            {
                var iniFile = new IniFile(iniPath);
                iniFile.UpdateMultiple(dict);
            });

        if (!result.Applied)
        {
            DebugLog.Info("Program", $"预设 '{presetId}' 未生效: {result.Reason}");
        }
    }
}
