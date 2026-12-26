/*
 * 注入预设本地存储读写辅助类
 */

using System.Text.Json;
using PlumTool.ViewModels;

namespace PlumTool.Helpers;

public static class PluginPresetStorage
{
    public static string GetDirectory(string pluginFolderName = PluginInjectionResolver.MainPluginFolderName) =>
        ResolveDirectory(AppPaths.PluginPresetsDir, pluginFolderName);

    public static string GetFallbackDirectory(string pluginFolderName = PluginInjectionResolver.MainPluginFolderName) =>
        ResolveDirectory(Path.Combine(AppPaths.RootDir, "Data", "PluginPresets"), pluginFolderName);

    private static string ResolveDirectory(string root, string pluginFolderName) =>
        pluginFolderName.Equals(PluginInjectionResolver.MainPluginFolderName, StringComparison.OrdinalIgnoreCase)
            ? root
            : Path.Combine(root, pluginFolderName);

    public static IEnumerable<string> EnumerateFiles(string directory, bool includeLegacyMain = true)
    {
        foreach (var candidate in GetReadDirectories(directory, includeLegacyMain))
        {
            if (!Directory.Exists(candidate)) continue;

            foreach (var file in Directory.EnumerateFiles(candidate, "*.json"))
            {
                if (!Path.GetFileName(file).Equals("active_state.json", StringComparison.OrdinalIgnoreCase))
                {
                    yield return file;
                }
            }
        }
    }

    public static IReadOnlyList<PresetModel> ReadPresets(string directory, bool includeLegacyMain = true)
    {
        var result = new List<PresetModel>();
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in EnumerateFiles(directory, includeLegacyMain))
        {
            try
            {
                var preset = JsonSerializer.Deserialize<PresetModel>(File.ReadAllText(file));
                if (preset == null || string.IsNullOrWhiteSpace(preset.Id) || preset.ConfigData == null ||
                    !ids.Add(preset.Id)) continue;

                preset.FilePath = file;
                result.Add(preset);
            }
            catch (Exception ex)
            {
                DebugLog.Info("PluginPresetStorage", $"读取预设失败: {file}: {ex.Message}");
            }
        }

        return result;
    }

    public static string ReadActivePresetId(string directory, bool includeLegacyMain = true)
    {
        foreach (var candidate in GetReadDirectories(directory, includeLegacyMain))
        {
            var file = Path.Combine(candidate, "active_state.json");
            if (!File.Exists(file)) continue;

            try
            {
                var state = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file));
                if (state?.TryGetValue("ActiveId", out var id) == true && !string.IsNullOrWhiteSpace(id))
                {
                    return id;
                }
            }
            catch (Exception ex)
            {
                DebugLog.Info("PluginPresetStorage", $"读取当前激活预设失败: {file}: {ex.Message}");
            }
        }

        return string.Empty;
    }

    private static IEnumerable<string> GetReadDirectories(string directory, bool includeLegacyMain)
    {
        yield return directory;
        if (includeLegacyMain)
        {
            yield return Path.Combine(directory, PluginInjectionResolver.MainPluginFolderName);
        }
    }
}
