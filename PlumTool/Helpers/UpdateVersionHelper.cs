/*
 * 应用内更新版本号解析比较与 GitHub 下载镜像链接拼接工具（纯 .NET，无 UI 依赖）
 */

namespace PlumTool.Helpers;

public static class UpdateVersionHelper
{
    /// <summary>
    /// 将版本号或 GitHub Release Tag（如 "v1.7.4"、"1.7.3.2"、"v1.7.3.2-build.5"）标准化为四段 Version（缺失位补 0）
    /// </summary>
    public static bool TryParseNormalizedVersion(string? raw, out Version version)
    {
        version = new Version(0, 0, 0, 0);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var text = raw.Trim();
        if (text.StartsWith('v') || text.StartsWith('V'))
        {
            text = text[1..].Trim();
        }

        // 剥离预发布后缀（-beta / -build.N）、构建元数据（+sha）与空格附加文本
        var cutIndex = text.IndexOfAny(['-', '+', ' ']);
        if (cutIndex >= 0)
        {
            text = text[..cutIndex].Trim();
        }

        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        var parts = text.Split('.', StringSplitOptions.None);
        if (parts.Length < 2 || parts.Length > 4)
        {
            return false;
        }

        var numbers = new int[4];
        for (var i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], out var value) || value < 0)
            {
                return false;
            }

            numbers[i] = value;
        }

        version = new Version(numbers[0], numbers[1], numbers[2], numbers[3]);
        return true;
    }

    /// <summary>
    /// 判断远端 Release Tag 是否严格高于当前本地版本
    /// </summary>
    public static bool IsRemoteNewer(string? currentVersion, string? remoteTag)
    {
        if (!TryParseNormalizedVersion(currentVersion, out var current) ||
            !TryParseNormalizedVersion(remoteTag, out var remote))
        {
            return false;
        }

        return remote > current;
    }

    /// <summary>
    /// 校验并规范化用户填写的 GitHub 加速镜像前缀（留空返回 true 且输出空字符串；非空须为有效 http/https 地址）
    /// </summary>
    public static bool TryNormalizeMirrorPrefix(string? mirrorPrefix, out string normalizedPrefix)
    {
        if (string.IsNullOrWhiteSpace(mirrorPrefix))
        {
            normalizedPrefix = string.Empty;
            return true;
        }

        var trimmed = mirrorPrefix.Trim();
        if (!trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = "https://" + trimmed;
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
            string.IsNullOrWhiteSpace(uri.Host))
        {
            normalizedPrefix = string.Empty;
            return false;
        }

        normalizedPrefix = trimmed.TrimEnd('/') + "/";
        return true;
    }

    /// <summary>
    /// 规范化用户填写的 GitHub 加速镜像前缀（非法输入将回退为空字符串以保证安全直连）
    /// </summary>
    public static string NormalizeMirrorPrefix(string? mirrorPrefix)
    {
        return TryNormalizeMirrorPrefix(mirrorPrefix, out var normalized)
            ? normalized
            : string.Empty;
    }

    /// <summary>
    /// 按可选镜像前缀拼接最终下载地址；前缀为空时直连原始地址，并避免重复拼接
    /// </summary>
    public static string BuildDownloadUrl(string rawUrl, string? mirrorPrefix)
    {
        if (string.IsNullOrWhiteSpace(rawUrl))
        {
            return string.Empty;
        }

        var cleanRaw = rawUrl.Trim();
        var normalizedPrefix = NormalizeMirrorPrefix(mirrorPrefix);
        if (string.IsNullOrEmpty(normalizedPrefix))
        {
            return cleanRaw;
        }

        if (cleanRaw.StartsWith(normalizedPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return cleanRaw;
        }

        return normalizedPrefix + cleanRaw;
    }
}
