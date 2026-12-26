/*
 * 纯 JSON 本地设置服务（彻底取代 EF Core + SQLite）
 */

using System.Collections.Concurrent;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using PlumTool.Contracts.Services;
using PlumTool.Helpers;

namespace PlumTool.Services;

public class LocalSettingsService : ILocalSettingsService
{
    public const string BackgroundServerKey = "BackgroundServer";
    public const string IsBackgroundEnabledKey = "IsBackgroundEnabled";
    public const string BackgroundSourceKey = "BackgroundSource";
    public const string CustomBackgroundPathKey = "CustomBackgroundPath";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly string _settingsFilePath;
    private readonly ConcurrentDictionary<string, string> _settings = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _ioGate = new(1, 1);
    private volatile bool _isLoaded;

    public LocalSettingsService()
        : this(AppPaths.SettingsJsonFile)
    {
    }

    public LocalSettingsService(string settingsFilePath)
    {
        _settingsFilePath = settingsFilePath;
    }

    public void StartBackgroundLoad()
    {
        _ = Task.Run(EnsureLoadedAsync);
    }

    public async Task<object?> ReadSettingAsync(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return null;
        }

        await EnsureLoadedAsync().ConfigureAwait(false);

        if (!_settings.TryGetValue(key, out var rawJson))
        {
            return null;
        }

        return DeserializeValue(rawJson);
    }

    public async Task SaveSettingAsync<T>(string key, T value)
    {
        await TrySaveSettingAsync(key, value).ConfigureAwait(false);
    }

    public async Task<bool> TrySaveSettingAsync<T>(string key, T value)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return false;
        }

        await EnsureLoadedAsync().ConfigureAwait(false);

        var serialized = JsonSerializer.Serialize(value, JsonOptions);
        _settings[key] = serialized;

        return await PersistAsync().ConfigureAwait(false);
    }

    public async Task RemoveSettingAsync(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return;
        }

        await EnsureLoadedAsync().ConfigureAwait(false);

        if (_settings.TryRemove(key, out _))
        {
            await PersistAsync().ConfigureAwait(false);
        }
    }

    public async Task<bool> InvalidateAndReloadAsync()
    {
        await _ioGate.WaitAsync().ConfigureAwait(false);
        try
        {
            _settings.Clear();
            LoadFromDiskCore();
            _isLoaded = true;
            return true;
        }
        catch (Exception ex)
        {
            DebugLog.Info("LocalSettingsService", $"重新加载设置失败: {ex.Message}");
            return false;
        }
        finally
        {
            _ioGate.Release();
        }
    }

    /// <summary>
    /// 供命令行提权注入子进程等无 DI 场景直接同步读取原始配置项
    /// </summary>
    public static string? ReadRawSettingFromDisk(string key, string? customFilePath = null)
    {
        try
        {
            var path = customFilePath ?? AppPaths.SettingsJsonFile;
            if (!File.Exists(path)) return null;

            using var doc = JsonDocument.Parse(File.ReadAllText(path, Encoding.UTF8));
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return null;
            if (!doc.RootElement.TryGetProperty(key, out var element)) return null;

            return element.ValueKind == JsonValueKind.String
                ? element.GetString()
                : element.GetRawText();
        }
        catch (Exception ex)
        {
            DebugLog.Info("LocalSettingsService", $"读取磁盘配置项 '{key}' 失败: {ex.Message}");
            return null;
        }
    }

    private async Task EnsureLoadedAsync()
    {
        if (_isLoaded) return;

        await _ioGate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_isLoaded) return;
            LoadFromDiskCore();
            _isLoaded = true;
        }
        finally
        {
            _ioGate.Release();
        }
    }

    private void LoadFromDiskCore()
    {
        try
        {
            if (!File.Exists(_settingsFilePath))
            {
                return;
            }

            var content = File.ReadAllText(_settingsFilePath, Encoding.UTF8);
            if (string.IsNullOrWhiteSpace(content))
            {
                return;
            }

            using var doc = JsonDocument.Parse(content);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return;
            }

            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                _settings[prop.Name] = prop.Value.GetRawText();
            }
        }
        catch (Exception ex)
        {
            DebugLog.Info("LocalSettingsService", $"读取 settings.json 失败: {ex.Message}");
        }
    }

    private async Task<bool> PersistAsync()
    {
        await _ioGate.WaitAsync().ConfigureAwait(false);
        try
        {
            var dir = Path.GetDirectoryName(_settingsFilePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            // 构造结构化 JSON 对象写入临时文件后原子替换，避免进程中断损坏配置文件
            using var stream = new MemoryStream();
            using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions
                   {
                       Indented = true,
                       Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                   }))
            {
                writer.WriteStartObject();
                foreach (var kv in _settings.OrderBy(p => p.Key, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(kv.Key);
                    using var valueDoc = JsonDocument.Parse(kv.Value);
                    valueDoc.RootElement.WriteTo(writer);
                }
                writer.WriteEndObject();
            }

            var tempPath = _settingsFilePath + ".tmp";
            await File.WriteAllBytesAsync(tempPath, stream.ToArray()).ConfigureAwait(false);
            File.Move(tempPath, _settingsFilePath, overwrite: true);
            return true;
        }
        catch (Exception ex)
        {
            DebugLog.Info("LocalSettingsService", $"写入 settings.json 失败: {ex.Message}");
            return false;
        }
        finally
        {
            _ioGate.Release();
        }
    }

    private static object? DeserializeValue(string rawJson)
    {
        try
        {
            using var doc = JsonDocument.Parse(rawJson);
            return doc.RootElement.ValueKind switch
            {
                JsonValueKind.String => doc.RootElement.GetString(),
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                JsonValueKind.Number => doc.RootElement.TryGetInt64(out var l) ? l : doc.RootElement.GetDouble(),
                JsonValueKind.Null or JsonValueKind.Undefined => null,
                _ => rawJson
            };
        }
        catch
        {
            return rawJson;
        }
    }
}
