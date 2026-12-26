/*
 * PlumTool 本地路径管理
 */

using System.Text.Json;

namespace PlumTool.Helpers;

public static class AppPaths
{
    public static string RootDir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "PlumTool");

    public static string SettingsDir => Path.Combine(RootDir, "Settings");

    private static string _dataDir = Path.Combine(RootDir, "Data");
    private static string _cacheDir = Path.Combine(RootDir, "Cache");

    public static string DataDir => _dataDir;
    public static string CacheDir => _cacheDir;

    private static string PathsConfigFile => Path.Combine(SettingsDir, "paths.json");

    /// <summary>
    /// 纯 JSON 本地设置文件路径
    /// </summary>
    public static string SettingsJsonFile => Path.Combine(DataDir, "settings.json");

    /// <summary>
    /// 注入预设目录
    /// </summary>
    public static string PluginPresetsDir => Path.Combine(DataDir, "PluginPresets");

    /// <summary>
    /// 程序运行目录下的 Plugins 目录
    /// </summary>
    public static string PluginsDir => Path.Combine(AppContext.BaseDirectory, "Plugins");

    /// <summary>
    /// 崩溃日志路径
    /// </summary>
    public static string CrashLogFile => Path.Combine(RootDir, "CrashLog.txt");

    public static void EnsureDirectories()
    {
        Directory.CreateDirectory(SettingsDir);
        LoadCustomPaths();
        Directory.CreateDirectory(DataDir);
        Directory.CreateDirectory(CacheDir);
        Directory.CreateDirectory(PluginPresetsDir);
    }

    private static void LoadCustomPaths()
    {
        try
        {
            if (!File.Exists(PathsConfigFile)) return;
            var json = File.ReadAllText(PathsConfigFile);
            var config = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
            if (config == null) return;

            if (config.TryGetValue("DataDir", out var customData) && !string.IsNullOrWhiteSpace(customData))
            {
                _dataDir = customData.Trim();
            }

            if (config.TryGetValue("CacheDir", out var customCache) && !string.IsNullOrWhiteSpace(customCache))
            {
                _cacheDir = customCache.Trim();
            }
        }
        catch (Exception ex)
        {
            DebugLog.Info("AppPaths", $"读取自定义路径配置失败，将使用默认目录: {ex.Message}");
        }
    }
}
