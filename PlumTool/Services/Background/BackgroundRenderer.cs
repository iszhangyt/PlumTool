/*
 * 精简静态壁纸渲染与缓存服务（支持米哈游官方静态壁纸 + 本地自定义静态图片 + 内置兜底图）
 */

using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using PlumTool.Helpers;
using PlumTool.Models;

namespace PlumTool.Services.Background;

public class BackgroundRenderResult
{
    public bool IsFallback { get; set; }
    public ImageSource? ImageSource { get; set; }
}

public interface IBackgroundRenderer
{
    Task<BackgroundRenderResult> GetOfficialBackgroundAsync(ServerType server);
    Task<BackgroundRenderResult> GetCustomBackgroundAsync(string filePath);
    Task<BackgroundRenderResult> GetFallbackBackgroundAsync();
    void ClearImageCaches();
}

public class BackgroundRenderer : IBackgroundRenderer
{
    private static readonly HttpClient HttpClient = new() { Timeout = TimeSpan.FromSeconds(25) };

    private readonly IHoyoverseBackgroundService _officialBackgroundService;
    private readonly SemaphoreSlim _downloadLock = new(1, 1);

    private string CacheFolderPath => Path.Combine(AppPaths.CacheDir, "BackgroundCache");

    static BackgroundRenderer()
    {
        HttpClient.DefaultRequestHeaders.UserAgent.ParseAdd(
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36");
    }

    public BackgroundRenderer(IHoyoverseBackgroundService officialBackgroundService)
    {
        _officialBackgroundService = officialBackgroundService;
    }

    public async Task<BackgroundRenderResult> GetOfficialBackgroundAsync(ServerType server)
    {
        try
        {
            Directory.CreateDirectory(CacheFolderPath);
            var url = await _officialBackgroundService.GetLatestImageUrlAsync(server);

            if (!string.IsNullOrWhiteSpace(url))
            {
                var cachedFile = await DownloadOrGetCachedImageAsync(url);
                if (!string.IsNullOrEmpty(cachedFile) && File.Exists(cachedFile))
                {
                    var img = await LoadImageFromFileAsync(cachedFile);
                    if (img != null)
                    {
                        return new BackgroundRenderResult { ImageSource = img, IsFallback = false };
                    }
                }
            }

            // 离线或拉取失败时尝试使用缓存中最新一张壁纸
            var latestCached = Directory.GetFiles(CacheFolderPath, "*.img")
                .Select(f => new FileInfo(f))
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .FirstOrDefault();

            if (latestCached != null)
            {
                var img = await LoadImageFromFileAsync(latestCached.FullName);
                if (img != null)
                {
                    return new BackgroundRenderResult { ImageSource = img, IsFallback = false };
                }
            }
        }
        catch (Exception ex)
        {
            DebugLog.Info("BackgroundRenderer", $"加载官方壁纸异常: {ex.Message}");
        }

        return await GetFallbackBackgroundAsync();
    }

    public async Task<BackgroundRenderResult> GetCustomBackgroundAsync(string filePath)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(filePath) && File.Exists(filePath))
            {
                var img = await LoadImageFromFileAsync(filePath);
                if (img != null)
                {
                    return new BackgroundRenderResult { ImageSource = img, IsFallback = false };
                }
            }
        }
        catch (Exception ex)
        {
            DebugLog.Info("BackgroundRenderer", $"加载本地壁纸失败 ({filePath}): {ex.Message}");
        }

        return await GetFallbackBackgroundAsync();
    }

    public async Task<BackgroundRenderResult> GetFallbackBackgroundAsync()
    {
        try
        {
            var assembly = Assembly.GetExecutingAssembly();
            using var stream = assembly.GetManifestResourceStream("PlumTool.Assets.bg.png");
            if (stream != null)
            {
                using var mem = new MemoryStream();
                await stream.CopyToAsync(mem);
                mem.Position = 0;

                var bitmap = new BitmapImage();
                using var ras = mem.AsRandomAccessStream();
                await bitmap.SetSourceAsync(ras);
                return new BackgroundRenderResult { ImageSource = bitmap, IsFallback = true };
            }
        }
        catch (Exception ex)
        {
            DebugLog.Info("BackgroundRenderer", $"加载内置默认壁纸失败: {ex.Message}");
        }

        return new BackgroundRenderResult { ImageSource = null, IsFallback = true };
    }

    public void ClearImageCaches()
    {
        try
        {
            if (Directory.Exists(CacheFolderPath))
            {
                foreach (var file in Directory.GetFiles(CacheFolderPath))
                {
                    try { File.Delete(file); } catch { }
                }
            }
        }
        catch
        {
        }
    }

    private async Task<string?> DownloadOrGetCachedImageAsync(string url)
    {
        var hash = ComputeHash(url);
        var cachePath = Path.Combine(CacheFolderPath, $"{hash}.img");

        if (File.Exists(cachePath) && new FileInfo(cachePath).Length > 1024)
        {
            return cachePath;
        }

        await _downloadLock.WaitAsync();
        try
        {
            if (File.Exists(cachePath) && new FileInfo(cachePath).Length > 1024)
            {
                return cachePath;
            }

            var bytes = await HttpClient.GetByteArrayAsync(url);
            if (bytes.Length > 1024)
            {
                var tempPath = cachePath + ".tmp";
                await File.WriteAllBytesAsync(tempPath, bytes);
                File.Move(tempPath, cachePath, overwrite: true);
                return cachePath;
            }
        }
        catch (Exception ex)
        {
            DebugLog.Info("BackgroundRenderer", $"下载官方壁纸失败: {ex.Message}");
        }
        finally
        {
            _downloadLock.Release();
        }

        return null;
    }

    private static async Task<BitmapImage?> LoadImageFromFileAsync(string path)
    {
        try
        {
            var bytes = await File.ReadAllBytesAsync(path);
            using var mem = new MemoryStream(bytes);
            var bitmap = new BitmapImage();
            using var ras = mem.AsRandomAccessStream();
            await bitmap.SetSourceAsync(ras);
            return bitmap;
        }
        catch (Exception ex)
        {
            DebugLog.Info("BackgroundRenderer", $"解码图片失败 ({path}): {ex.Message}");
            return null;
        }
    }

    private static string ComputeHash(string text)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(text));
        return Convert.ToHexString(bytes)[..16].ToLowerInvariant();
    }
}
