/*
 * 简体中文本地化资源加载器
 */

using System.Xml.Linq;

namespace PlumTool.Helpers;

public static class ResourceExtensions
{
    private static readonly Dictionary<string, string> _resources = new(StringComparer.Ordinal);
    private static readonly object _lock = new();
    private static bool _loaded;

    public static string CurrentCulture => "zh-CN";

    public static void SetLanguage(string? culture)
    {
        // 仅保留简体中文，此方法保留兼容空实现
    }

    private static void EnsureLoaded()
    {
        if (_loaded) return;
        lock (_lock)
        {
            if (_loaded) return;

            try
            {
                var path = Path.Combine(AppContext.BaseDirectory, "Strings", "zh-CN", "Resources.resw");
                if (File.Exists(path))
                {
                    var doc = XDocument.Load(path);
                    if (doc.Root != null)
                    {
                        foreach (var data in doc.Root.Elements("data"))
                        {
                            var key = data.Attribute("name")?.Value;
                            var value = data.Element("value")?.Value;
                            if (!string.IsNullOrEmpty(key) && value != null)
                            {
                                _resources[key] = value.Replace("\\n", "\n");
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                DebugLog.Info("ResourceExtensions", $"加载简体中文资源文件失败: {ex.Message}");
            }
            finally
            {
                _loaded = true;
            }
        }
    }

    public static string GetLocalized(this string resourceKey)
    {
        if (string.IsNullOrEmpty(resourceKey)) return string.Empty;

        EnsureLoaded();
        if (_resources.TryGetValue(resourceKey, out var value))
        {
            return value;
        }

        return resourceKey;
    }
}
