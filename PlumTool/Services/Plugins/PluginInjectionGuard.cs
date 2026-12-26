/*
 * 纯本地同名插件 DLL 冲突检测与根目录游离文件隔离
 */

using System.Text;
using PlumTool.Helpers;

namespace PlumTool.Services;

public sealed record PluginDllCandidate(string FilePath, DateTime LastWriteTime);

public sealed record PluginDllConflict(string DllName, IReadOnlyList<PluginDllCandidate> Candidates);

public sealed record PluginConflictCheckOptions(bool CheckEnabled, bool MainDllOnly);

public static class PluginInjectionGuard
{
    private static readonly string[] StrayFilePatterns = { "*.dll", "*.ini", "*.config" };

    public static IReadOnlyList<string> QuarantineRootStrayFiles(string? pluginsRootOverride = null)
    {
        var pluginsRoot = pluginsRootOverride ?? AppPaths.PluginsDir;
        if (!Directory.Exists(pluginsRoot)) return Array.Empty<string>();

        var quarantined = new List<string>();
        var suffix = "." + Guid.NewGuid().ToString("N")[..8];

        foreach (var pattern in StrayFilePatterns)
        {
            foreach (var file in Directory.EnumerateFiles(pluginsRoot, pattern, SearchOption.TopDirectoryOnly))
            {
                if (string.Equals(Path.GetFileName(file), "desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;

                try
                {
                    var target = file + suffix;
                    File.Move(file, target);
                    quarantined.Add(target);
                }
                catch (Exception ex)
                {
                    DebugLog.Info("PluginInjectionGuard", $"隔离插件根目录游离文件 {file} 失败: {ex.Message}");
                }
            }
        }

        return quarantined;
    }

    public static IReadOnlyList<PluginDllConflict> FindDuplicateDllNames(
        PluginConflictCheckOptions options,
        string? pluginsRootOverride = null)
    {
        if (!options.CheckEnabled) return Array.Empty<PluginDllConflict>();

        var pluginsRoot = pluginsRootOverride ?? AppPaths.PluginsDir;
        if (!Directory.Exists(pluginsRoot)) return Array.Empty<PluginDllConflict>();

        try
        {
            return Directory.EnumerateFiles(pluginsRoot, "*.dll", SearchOption.AllDirectories)
                .Where(IsActiveDll)
                .Where(path => !options.MainDllOnly || IsMainPluginDll(path))
                .Where(IsPluginDll)
                .GroupBy(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase)
                .Where(group => group.Count() > 1)
                .Select(group => new PluginDllConflict(
                    group.Key!,
                    group.Select(ToCandidate)
                        .OrderByDescending(candidate => candidate.LastWriteTime)
                        .ToList()))
                .OrderByDescending(conflict => conflict.Candidates[0].LastWriteTime)
                .ToList();
        }
        catch (Exception ex)
        {
            DebugLog.Info("PluginInjectionGuard", $"扫描插件目录失败: {ex.Message}");
            return Array.Empty<PluginDllConflict>();
        }
    }

    public static bool TryRemovePlugin(string dllPath, out string errorMessage)
    {
        errorMessage = string.Empty;

        var directory = Path.GetDirectoryName(dllPath);
        var configPath = string.IsNullOrEmpty(directory) ? null : Path.Combine(directory, "config.ini");

        try
        {
            if (File.Exists(dllPath)) File.Delete(dllPath);
            if (configPath != null && File.Exists(configPath)) File.Delete(configPath);

            if (!string.IsNullOrEmpty(directory) && Directory.Exists(directory) &&
                !Directory.EnumerateFileSystemEntries(directory).Any())
            {
                Directory.Delete(directory);
            }

            return true;
        }
        catch (Exception ex)
        {
            var lockedFile = FileLockHelper.FindLockedFile(dllPath, configPath);
            errorMessage = lockedFile != null ? FileLockHelper.GetLockedFileMessage(lockedFile) : ex.Message;
            DebugLog.Info("PluginInjectionGuard", $"删除插件文件 {dllPath} 失败: {ex.Message}");
            return false;
        }
    }

    public static string BuildConflictReport(IReadOnlyList<PluginDllConflict> conflicts)
    {
        var report = new StringBuilder();
        report.AppendLine("检测到多个插件目录存在同名 DLL，请清理重复插件后再进行注入：");
        report.AppendLine();

        foreach (var conflict in conflicts)
        {
            report.AppendLine($"冲突 DLL：{conflict.DllName}");

            for (var i = 0; i < conflict.Candidates.Count; i++)
            {
                var candidate = conflict.Candidates[i];
                var badge = i == 0 ? "最新" : "旧版";
                report.AppendLine($"  [{badge}] {candidate.FilePath}    {candidate.LastWriteTime:yyyy-MM-dd HH:mm:ss}");
            }

            report.AppendLine();
        }

        report.Append("请在“插件管理”中删除或禁用重复项后重试。");
        return report.ToString();
    }

    private static bool IsActiveDll(string path) =>
        string.Equals(Path.GetExtension(path), ".dll", StringComparison.OrdinalIgnoreCase);

    private static bool IsMainPluginDll(string path) =>
        string.Equals(Path.GetFileName(path), PluginInjectionResolver.MainPluginDllName,
            StringComparison.OrdinalIgnoreCase);

    private static bool IsPluginDll(string dllPath)
    {
        var directory = Path.GetDirectoryName(dllPath);
        if (string.IsNullOrEmpty(directory)) return false;

        var configPath = Path.Combine(directory, "config.ini");
        if (!File.Exists(configPath)) return false;

        try
        {
            var config = new IniFile(configPath).ReadAll();
            if (!config.TryGetValue("General", out var general)) return false;
            if (!general.TryGetValue("File", out var fileName) || string.IsNullOrWhiteSpace(fileName)) return false;

            return string.Equals(Path.GetFileName(fileName.Trim()), Path.GetFileName(dllPath),
                StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex)
        {
            DebugLog.Info("PluginInjectionGuard", $"读取插件配置 {configPath} 失败: {ex.Message}");
            return false;
        }
    }

    private static PluginDllCandidate ToCandidate(string path)
    {
        var info = new FileInfo(path);
        return new PluginDllCandidate(path, info.LastWriteTime);
    }
}
