using PlumTool.Helpers;
using PlumTool.Services;
using Xunit;

namespace PlumTool.Tests;

public sealed class LocalSettingsAndShortcutTests : IDisposable
{
    private readonly string _tempRoot;

    public LocalSettingsAndShortcutTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), $"PlumToolCoreTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempRoot);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempRoot))
            {
                Directory.Delete(_tempRoot, recursive: true);
            }
        }
        catch
        {
        }
    }

    [Fact]
    public async Task LocalSettingsService_SavesAndReloadsJsonValues()
    {
        var jsonFile = Path.Combine(_tempRoot, "settings.json");
        var service = new LocalSettingsService(jsonFile);

        await service.SaveSettingAsync("GameInstallationPath", @"D:\Games\Genshin Impact\Genshin Impact Game");
        await service.SaveSettingAsync("UseInjection", true);
        await service.SaveSettingAsync(PluginConflictSettings.CheckEnabledKey, false);

        // 新建实例从磁盘读取，验证原子持久化生效
        var reloaded = new LocalSettingsService(jsonFile);
        Assert.Equal(@"D:\Games\Genshin Impact\Genshin Impact Game", await reloaded.ReadSettingAsync("GameInstallationPath"));
        Assert.Equal(true, await reloaded.ReadSettingAsync("UseInjection"));

        var conflictOptions = PluginConflictSettings.Read(jsonFile);
        Assert.False(conflictOptions.CheckEnabled);
        Assert.True(conflictOptions.MainDllOnly);
    }

    [Fact]
    public void PluginInjectionGuard_DetectsDuplicatePluginDllNames()
    {
        var pluginsDir = Path.Combine(_tempRoot, "Plugins");
        var dirA = Path.Combine(pluginsDir, "FuFuPlugin");
        var dirB = Path.Combine(pluginsDir, "FuFuPlugin_Copy");
        Directory.CreateDirectory(dirA);
        Directory.CreateDirectory(dirB);

        var dllName = PluginInjectionResolver.MainPluginDllName;
        File.WriteAllText(Path.Combine(dirA, dllName), "a");
        File.WriteAllText(Path.Combine(dirA, "config.ini"), $"[General]\nFile = {dllName}\n");

        File.WriteAllText(Path.Combine(dirB, dllName), "b");
        File.WriteAllText(Path.Combine(dirB, "config.ini"), $"[General]\nFile = {dllName}\n");

        var conflicts = PluginInjectionGuard.FindDuplicateDllNames(
            new PluginConflictCheckOptions(CheckEnabled: true, MainDllOnly: true),
            pluginsDir);

        Assert.Single(conflicts);
        Assert.Equal(dllName, conflicts[0].DllName);
        Assert.Equal(2, conflicts[0].Candidates.Count);
    }

    [Fact]
    public void ShortcutArgumentBuilder_BuildsExpectedElevatedCommandLine()
    {
        var args = ShortcutArgumentBuilder.BuildElevatedShortcutArguments(
            @"D:\Genshin Impact\YuanShen.exe",
            "preset-123",
            "-popupwindow -screen-width 1920");

        Assert.Equal(
            "--elevated-inject \"D:\\Genshin Impact\\YuanShen.exe\" --preset \"preset-123\" -- -popupwindow -screen-width 1920",
            args);
    }

    [Fact]
    public void ShortcutArgumentBuilder_SanitizesFileNameAndAppendsLnk()
    {
        Assert.Equal("我的预设.lnk", ShortcutArgumentBuilder.SanitizeShortcutFileName("我的:预设*?"));
        Assert.Equal("test.lnk", ShortcutArgumentBuilder.SanitizeShortcutFileName("test.lnk"));
        Assert.Equal("原神一键注入启动.lnk", ShortcutArgumentBuilder.SanitizeShortcutFileName("   "));
    }
}
