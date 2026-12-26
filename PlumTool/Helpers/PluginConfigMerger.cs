/*
 * 主插件 config.ini 智能合并器（以新版结构为基准，自动回填旧版用户的非 [General] Value 设置）
 */

using System.Text;

namespace PlumTool.Helpers;

public static class PluginConfigMerger
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>
    /// 将旧版 config.ini 中所有非 [General] 节的用户 Value 值迁移合并至新版 config.ini 内容中。
    /// 新版新增的配置项、[General] 元信息（如版本/描述）、注释及字段顺序全部保留。
    /// </summary>
    public static string MergeConfigContent(string newIniContent, string oldIniContent)
    {
        if (string.IsNullOrWhiteSpace(newIniContent))
        {
            return oldIniContent ?? string.Empty;
        }

        if (string.IsNullOrWhiteSpace(oldIniContent))
        {
            return newIniContent;
        }

        var oldSectionValues = ExtractSectionValues(oldIniContent);
        if (oldSectionValues.Count == 0)
        {
            return newIniContent;
        }

        var newline = newIniContent.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var hasTrailingNewline = newIniContent.EndsWith('\n');
        var rawLines = newIniContent.Replace("\r\n", "\n").Split('\n');
        var lineCount = hasTrailingNewline ? rawLines.Length - 1 : rawLines.Length;

        var output = new List<string>(lineCount);
        var currentSection = string.Empty;

        for (var i = 0; i < lineCount; i++)
        {
            var line = rawLines[i];
            var trimmed = line.Trim();

            if (trimmed.StartsWith('[') && trimmed.EndsWith(']') && trimmed.Length > 2)
            {
                currentSection = trimmed[1..^1].Trim();
                output.Add(line);
                continue;
            }

            if (!string.IsNullOrEmpty(currentSection) &&
                !currentSection.Equals("General", StringComparison.OrdinalIgnoreCase) &&
                !trimmed.StartsWith(';') &&
                !trimmed.StartsWith('#'))
            {
                var separatorIndex = trimmed.IndexOf('=');
                if (separatorIndex > 0)
                {
                    var key = trimmed[..separatorIndex].Trim();
                    if (key.Equals("Value", StringComparison.OrdinalIgnoreCase) &&
                        oldSectionValues.TryGetValue(currentSection, out var oldValue))
                    {
                        output.Add($"{key} = {oldValue}");
                        continue;
                    }
                }
            }

            output.Add(line);
        }

        var merged = string.Join(newline, output);
        return hasTrailingNewline ? merged + newline : merged;
    }

    /// <summary>
    /// 合并磁盘上的新版与旧版 config.ini，并将合并结果写回新版路径
    /// </summary>
    public static void MergeConfigFiles(string newConfigPath, string oldConfigPath)
    {
        if (!File.Exists(newConfigPath) || !File.Exists(oldConfigPath))
        {
            return;
        }

        var newContent = File.ReadAllText(newConfigPath, Encoding.UTF8);
        var oldContent = File.ReadAllText(oldConfigPath, Encoding.UTF8);
        var merged = MergeConfigContent(newContent, oldContent);
        File.WriteAllText(newConfigPath, merged, Utf8NoBom);
    }

    private static Dictionary<string, string> ExtractSectionValues(string iniContent)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var currentSection = string.Empty;

        var lines = iniContent.Replace("\r\n", "\n").Split('\n');
        foreach (var rawLine in lines)
        {
            var trimmed = rawLine.Trim();
            if (string.IsNullOrWhiteSpace(trimmed) || trimmed.StartsWith(';') || trimmed.StartsWith('#'))
            {
                continue;
            }

            if (trimmed.StartsWith('[') && trimmed.EndsWith(']') && trimmed.Length > 2)
            {
                currentSection = trimmed[1..^1].Trim();
                continue;
            }

            if (string.IsNullOrEmpty(currentSection) ||
                currentSection.Equals("General", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var separatorIndex = trimmed.IndexOf('=');
            if (separatorIndex <= 0)
            {
                continue;
            }

            var key = trimmed[..separatorIndex].Trim();
            if (key.Equals("Value", StringComparison.OrdinalIgnoreCase))
            {
                var value = trimmed[(separatorIndex + 1)..].Trim();
                values[currentSection] = value;
            }
        }

        return values;
    }
}
