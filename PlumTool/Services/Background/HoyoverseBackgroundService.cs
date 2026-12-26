/*
 * 米哈游 / HoYoVerse 官方启动器静态壁纸获取服务（直连官方接口）
 */

using System.Text.Json;
using PlumTool.Constants;
using PlumTool.Helpers;
using PlumTool.Models;

namespace PlumTool.Services.Background;

public interface IHoyoverseBackgroundService
{
    Task<string?> GetLatestImageUrlAsync(ServerType server, CancellationToken cancellationToken = default);
}

public class HoyoverseBackgroundService : IHoyoverseBackgroundService
{
    private static readonly HttpClient HttpClient = new() { Timeout = TimeSpan.FromSeconds(15) };

    static HoyoverseBackgroundService()
    {
        HttpClient.DefaultRequestHeaders.UserAgent.ParseAdd(
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36");
    }

    public async Task<string?> GetLatestImageUrlAsync(ServerType server, CancellationToken cancellationToken = default)
    {
        var apiUrl = server == ServerType.OS ? ApiEndpoints.BackgroundOsApi : ApiEndpoints.BackgroundCnApi;

        try
        {
            using var response = await HttpClient.GetAsync(apiUrl, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("data", out var data) ||
                !data.TryGetProperty("game_info_list", out var list) ||
                list.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            foreach (var item in list.EnumerateArray())
            {
                if (!item.TryGetProperty("backgrounds", out var backgrounds) ||
                    backgrounds.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                foreach (var bg in backgrounds.EnumerateArray())
                {
                    if (bg.TryGetProperty("background", out var bgObj) &&
                        bgObj.TryGetProperty("url", out var urlEl))
                    {
                        var url = urlEl.GetString();
                        if (!string.IsNullOrWhiteSpace(url))
                        {
                            return url;
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            DebugLog.Info("HoyoverseBackgroundService", $"获取官方壁纸失败 ({server}): {ex.Message}");
        }

        return null;
    }
}
