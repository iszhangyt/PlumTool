using System.Text.Json;
using PlumTool.Helpers;
using Xunit;

namespace PlumTool.Tests;

public sealed class PluginPresetInjectionTests : IDisposable
{
    private readonly string _tempRoot;

    public PluginPresetInjectionTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), $"PlumToolPresetTests_{Guid.NewGuid():N}");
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
    public void ResolvePrimaryDllPath_PrefersMainPluginOverOtherPlugins()
    {
        var pluginsDir = Path.Combine(_tempRoot, "Plugins");
        var otherDll = CreateFile(Path.Combine(pluginsDir, "AutoMod", "AutoMod.dll"), "auto");
        var mainDll = CreateFile(
            Path.Combine(pluginsDir, PluginInjectionResolver.MainPluginFolderName, PluginInjectionResolver.MainPluginDllName),
            "main");

        var resolved = PluginInjectionResolver.ResolvePrimaryDllPath(pluginsDir, defaultDllPath: string.Empty);

        Assert.Equal(mainDll, resolved);
        Assert.NotEqual(otherDll, resolved);
    }

    [Fact]
    public void ResolvePrimaryDllPath_FallsBackToAvailablePluginWhenMainMissing()
    {
        var pluginsDir = Path.Combine(_tempRoot, "Plugins");
        var thirdPartyDll = CreateFile(Path.Combine(pluginsDir, "CustomMod", "CustomMod.dll"), "custom");

        var resolved = PluginInjectionResolver.ResolvePrimaryDllPath(pluginsDir, defaultDllPath: string.Empty);

        Assert.Equal(thirdPartyDll, resolved);
    }

    [Fact]
    public void TryApplyPreset_FindsMainPresetStripsGeneralAndWritesState()
    {
        var pluginsDir = Path.Combine(_tempRoot, "Plugins");
        var mainDir = Path.Combine(pluginsDir, PluginInjectionResolver.MainPluginFolderName);
        var mainIni = CreateFile(Path.Combine(mainDir, "config.ini"),
            "[General]\nFile = FufuLauncher.UnlockerIsland.dll\n[TouchScreen]\nValue = 0\n");

        var presetsRoot = Path.Combine(_tempRoot, "Data", "PluginPresets");
        var presetId = "0f1a77e0-8e52-409b-8fc6-71161b4305b0";
        WritePresetJson(Path.Combine(presetsRoot, $"{presetId}.json"), presetId, "MobileUI",
            new Dictionary<string, Dictionary<string, string>>
            {
                ["general"] = new() { ["File"] = "should-be-stripped.dll" },
                ["TouchScreen"] = new() { ["Value"] = "1" },
                ["DisableFog"] = new() { ["Value"] = "1" }
            });

        string? writtenIniPath = null;
        Dictionary<string, Dictionary<string, string>>? writtenConfig = null;

        var result = PluginInjectionResolver.TryApplyPreset(
            presetId,
            mainDir,
            pluginsDir,
            presetsRoot,
            fallbackPresetsRootDir: null,
            (iniPath, dict) =>
            {
                writtenIniPath = iniPath;
                writtenConfig = dict;
            });

        Assert.True(result.Applied);
        Assert.Equal(PluginInjectionResolver.MainPluginFolderName, result.PluginFolder);
        Assert.Equal(mainIni, writtenIniPath);
        Assert.NotNull(writtenConfig);
        Assert.False(writtenConfig!.ContainsKey("General"));
        Assert.Equal("1", writtenConfig["TouchScreen"]["Value"]);
        Assert.Equal("1", writtenConfig["DisableFog"]["Value"]);

        var activeStatePath = Path.Combine(presetsRoot, "active_state.json");
        Assert.True(File.Exists(activeStatePath));
        var activeState = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(activeStatePath));
        Assert.Equal(presetId, activeState?["ActiveId"]);
    }

    [Fact]
    public void TryApplyPreset_UsesFallbackDirectoryWhenPrimaryHasNoMatch()
    {
        var pluginsDir = Path.Combine(_tempRoot, "Plugins");
        var mainDir = Path.Combine(pluginsDir, PluginInjectionResolver.MainPluginFolderName);
        var mainIni = CreateFile(Path.Combine(mainDir, "config.ini"), "[TouchScreen]\nValue = 0\n");

        var primaryPresetsRoot = Path.Combine(_tempRoot, "CustomData", "PluginPresets");
        var fallbackPresetsRoot = Path.Combine(_tempRoot, "FallbackData", "PluginPresets");
        Directory.CreateDirectory(primaryPresetsRoot);

        var presetId = "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee";
        WritePresetJson(Path.Combine(fallbackPresetsRoot, $"{presetId}.json"), presetId, "FallbackPreset",
            new Dictionary<string, Dictionary<string, string>>
            {
                ["TouchScreen"] = new() { ["Value"] = "1" }
            });

        string? writtenIniPath = null;
        var result = PluginInjectionResolver.TryApplyPreset(
            presetId,
            mainDir,
            pluginsDir,
            primaryPresetsRoot,
            fallbackPresetsRoot,
            (iniPath, _) => writtenIniPath = iniPath);

        Assert.True(result.Applied);
        Assert.Equal(mainIni, writtenIniPath);
        Assert.Equal(Path.Combine(fallbackPresetsRoot, "active_state.json"), result.StateFilePath);
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("\"true\"", true)]
    [InlineData("1", true)]
    [InlineData("false", false)]
    [InlineData("\"false\"", false)]
    [InlineData("0", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void ParseBoolSetting_ParsesStoredFormats(string? raw, bool expected)
    {
        Assert.Equal(expected, PluginInjectionResolver.ParseBoolSetting(raw));
    }

    private static string CreateFile(string path, string content)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(path, content);
        return path;
    }

    private static void WritePresetJson(string path, string id, string name,
        Dictionary<string, Dictionary<string, string>> configData)
    {
        var payload = new
        {
            Id = id,
            Name = name,
            DllHash = string.Empty,
            ConfigData = configData
        };
        CreateFile(path, JsonSerializer.Serialize(payload));
    }
}
