/*
 * 桌面一键注入快捷方式命令行参数与文件名构造器（纯逻辑，零 UI 依赖）
 */

using PlumTool.Services;

namespace PlumTool.Helpers;

public static class ShortcutArgumentBuilder
{
    public static string BuildElevatedShortcutArguments(
        string gameExePath,
        string? presetId = null,
        string? customLaunchParams = null)
    {
        var presetArg = string.IsNullOrWhiteSpace(presetId)
            ? string.Empty
            : $" --preset {GameLauncherService.QuoteArgument(presetId.Trim(), forceQuotes: true)}";

        var customArg = string.IsNullOrWhiteSpace(customLaunchParams)
            ? string.Empty
            : $" {customLaunchParams.Trim()}";

        return $"--elevated-inject {GameLauncherService.QuoteArgument(gameExePath)}{presetArg} --{customArg}";
    }

    public static string SanitizeShortcutFileName(string? name, string fallbackName = "原神一键注入启动")
    {
        var result = string.IsNullOrWhiteSpace(name) ? fallbackName : name.Trim();
        foreach (var invalidChar in Path.GetInvalidFileNameChars())
        {
            result = result.Replace(invalidChar.ToString(), string.Empty);
        }

        if (string.IsNullOrWhiteSpace(result))
        {
            result = fallbackName;
        }

        if (!result.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
        {
            result += ".lnk";
        }

        return result;
    }
}
