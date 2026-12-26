/*
 * 应用内自更新纯逻辑单元测试（版本比较、加速镜像拼接、主插件 config.ini 智能合并）
 */

using System.Text;
using PlumTool.Helpers;
using Xunit;

namespace PlumTool.Tests;

public class AppUpdateLogicTests
{
    [Theory]
    [InlineData("1.7.3.1", "v1.7.3.2", true)]
    [InlineData("1.7.3.1", "v1.7.4", true)]
    [InlineData("1.7.3.1", "2.0", true)]
    [InlineData("1.7.3.1", "v1.7.3.1", false)]
    [InlineData("1.7.3.0", "v1.7.3", false)]
    [InlineData("1.7.3.1", "v1.7.3.1-build.42", false)]
    [InlineData("1.7.3.1", "v1.7.3.2-build.5", true)]
    [InlineData("1.7.3.1", "v1.7.2.9", false)]
    [InlineData("1.7.3.1", "invalid-tag", false)]
    public void IsRemoteNewer_HandlesStandardTagsAndSuffixes(string current, string remoteTag, bool expected)
    {
        Assert.Equal(expected, UpdateVersionHelper.IsRemoteNewer(current, remoteTag));
    }

    [Theory]
    [InlineData("https://github.com/iszhangyt/PlumTool/releases/download/v1.7.4/PlumTool-Portable.zip", "", "https://github.com/iszhangyt/PlumTool/releases/download/v1.7.4/PlumTool-Portable.zip")]
    [InlineData("https://github.com/iszhangyt/PlumTool/releases/download/v1.7.4/PlumTool-Portable.zip", "https://gh-proxy.org", "https://gh-proxy.org/https://github.com/iszhangyt/PlumTool/releases/download/v1.7.4/PlumTool-Portable.zip")]
    [InlineData("https://github.com/iszhangyt/PlumTool/releases/download/v1.7.4/PlumTool-Portable.zip", "https://gh-proxy.org/", "https://gh-proxy.org/https://github.com/iszhangyt/PlumTool/releases/download/v1.7.4/PlumTool-Portable.zip")]
    [InlineData("https://github.com/iszhangyt/PlumTool/releases/download/v1.7.4/PlumTool-Portable.zip", "gh-proxy.org", "https://gh-proxy.org/https://github.com/iszhangyt/PlumTool/releases/download/v1.7.4/PlumTool-Portable.zip")]
    [InlineData("https://gh-proxy.org/https://github.com/iszhangyt/PlumTool/releases/download/v1.7.4/PlumTool-Portable.zip", "https://gh-proxy.org/", "https://gh-proxy.org/https://github.com/iszhangyt/PlumTool/releases/download/v1.7.4/PlumTool-Portable.zip")]
    public void BuildDownloadUrl_AppliesAndNormalizesMirrorPrefix(string rawUrl, string mirror, string expected)
    {
        Assert.Equal(expected, UpdateVersionHelper.BuildDownloadUrl(rawUrl, mirror));
    }

    [Theory]
    [InlineData("", true, "")]
    [InlineData("   ", true, "")]
    [InlineData("https://gh-proxy.org", true, "https://gh-proxy.org/")]
    [InlineData("gh-proxy.org/", true, "https://gh-proxy.org/")]
    [InlineData("http://127.0.0.1:7890", true, "http://127.0.0.1:7890/")]
    [InlineData("https://", false, "")]
    [InlineData("not a valid url with spaces", false, "")]
    public void TryNormalizeMirrorPrefix_ValidatesAndNormalizesInput(string input, bool expectedValid, string expectedOutput)
    {
        var ok = UpdateVersionHelper.TryNormalizeMirrorPrefix(input, out var normalized);
        Assert.Equal(expectedValid, ok);
        Assert.Equal(expectedOutput, normalized);
    }

    [Fact]
    public void MergeConfigContent_PreservesUserValuesAndAdoptsNewSectionsAndGeneralMetadata()
    {
        var oldIni = """
            [General]
            Name = FufuLauncher-Plugin
            Description = 旧版描述 1.7.3.0
            Developer = ME46231

            [UnlockFps]
            Name = 解锁帧率限制
            Type = bool
            Value = true

            [TargetFps]
            Name = 目标帧率
            Type = int
            Value = 144

            [DeprecatedFeature]
            Name = 已废弃旧选项
            Type = bool
            Value = true
            """;

        var newIni = """
            ; 新版注释保留
            [General]
            Name = FufuLauncher-Plugin
            Description = 新版描述 1.7.4.0
            Developer = ME46231

            [UnlockFps]
            Name = 解锁帧率限制（新版文案）
            Type = bool
            Value = false

            [TargetFps]
            Name = 目标帧率
            Type = int
            Value = 60

            [BrandNewFeature]
            Name = 新版新增功能
            Type = bool
            Value = true
            """;

        var merged = PluginConfigMerger.MergeConfigContent(newIni, oldIni);

        // [General] 与注释以新版为准
        Assert.Contains("; 新版注释保留", merged);
        Assert.Contains("Description = 新版描述 1.7.4.0", merged);
        Assert.DoesNotContain("旧版描述 1.7.3.0", merged);

        // 旧版用户值成功迁移，同时保留新版字段元数据与原换行符风格
        var expectedNewline = newIni.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        Assert.Contains("Name = 解锁帧率限制（新版文案）", merged);
        Assert.Contains($"[UnlockFps]{expectedNewline}Name = 解锁帧率限制（新版文案）{expectedNewline}Type = bool{expectedNewline}Value = true", merged);
        Assert.Contains($"[TargetFps]{expectedNewline}Name = 目标帧率{expectedNewline}Type = int{expectedNewline}Value = 144", merged);

        // 新版新增项保留默认，旧版已废弃项自然淘汰
        Assert.Contains("[BrandNewFeature]", merged);
        Assert.DoesNotContain("[DeprecatedFeature]", merged);
    }

    [Fact]
    public void MergeConfigFiles_WritesUtf8WithoutBom()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"PlumToolMergeTest_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var oldPath = Path.Combine(tempDir, "old.ini");
            var newPath = Path.Combine(tempDir, "new.ini");

            File.WriteAllText(oldPath, "[Fov]\r\nValue = 95\r\n", Encoding.UTF8);
            File.WriteAllText(newPath, "[Fov]\r\nName = 视场角\r\nValue = 60\r\n", Encoding.UTF8);

            PluginConfigMerger.MergeConfigFiles(newPath, oldPath);

            var bytes = File.ReadAllBytes(newPath);
            // 验证无 UTF-8 BOM
            Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);

            var content = Encoding.UTF8.GetString(bytes);
            Assert.Contains("Name = 视场角", content);
            Assert.Contains("Value = 95", content);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }
}
