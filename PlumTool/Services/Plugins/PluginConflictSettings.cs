/*
 * 同名插件 DLL 冲突检测开关读取（基于纯 JSON 配置）
 */

using PlumTool.Helpers;

namespace PlumTool.Services;

public static class PluginConflictSettings
{
    public const string CheckEnabledKey = "PluginConflictCheckEnabled";
    public const string MainDllOnlyKey = "PluginConflictMainDllOnly";

    public static PluginConflictCheckOptions Read(string? customSettingsFile = null)
    {
        var checkEnabled = ReadBool(CheckEnabledKey, defaultValue: true, customSettingsFile);
        var mainDllOnly = ReadBool(MainDllOnlyKey, defaultValue: true, customSettingsFile);
        return new PluginConflictCheckOptions(checkEnabled, mainDllOnly);
    }

    private static bool ReadBool(string key, bool defaultValue, string? customSettingsFile)
    {
        var raw = LocalSettingsService.ReadRawSettingFromDisk(key, customSettingsFile);
        return PluginInjectionResolver.ParseBoolSetting(raw, defaultValue);
    }
}
