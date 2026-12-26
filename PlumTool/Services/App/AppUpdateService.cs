/*
 * PlumTool 应用内自更新服务（对接 GitHub Releases 与本地 ZIP 无损更新，保护第三方插件并智能合并主插件配置）
 */

using System.ComponentModel;
using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using PlumTool.Constants;
using PlumTool.Contracts.Services;
using PlumTool.Helpers;

namespace PlumTool.Services;

public sealed record AppUpdateCheckResult(
    bool Success,
    bool HasUpdate,
    string CurrentVersion,
    string LatestTag,
    string ReleaseName,
    string ReleaseNotes,
    string ReleasePageUrl,
    string DownloadUrl,
    string AssetName,
    long AssetSizeBytes,
    string ErrorMessage);

public readonly record struct AppUpdateDownloadProgress(
    long BytesReceived,
    long? TotalBytes,
    double Percentage);

public interface IAppUpdateService
{
    AppUpdateCheckResult? LastCheckResult { get; }

    Task<bool> GetAutoCheckOnStartupAsync();
    Task SetAutoCheckOnStartupAsync(bool enabled);

    Task<string> GetMirrorPrefixAsync();
    Task SetMirrorPrefixAsync(string? mirrorPrefix);

    Task<AppUpdateCheckResult> CheckForUpdateAsync(CancellationToken cancellationToken = default);

    Task<string> DownloadUpdatePackageAsync(
        string downloadUrl,
        string? mirrorPrefix,
        IProgress<AppUpdateDownloadProgress>? progress = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 解压更新包、智能合并主插件配置与启停状态、拉起外部热替换脚本并在启动脚本后返回 true（由调用方或内部退出主进程）
    /// </summary>
    Task<bool> PrepareAndLaunchUpdateAsync(
        string zipFilePath,
        bool deleteSourceZipAfterUpdate = false,
        CancellationToken cancellationToken = default);
}

public sealed class AppUpdateService : IAppUpdateService
{
    public const string AutoCheckUpdateOnStartupKey = "AutoCheckUpdateOnStartup";
    public const string GitHubMirrorPrefixKey = "GitHubMirrorPrefix";

    private static readonly UTF8Encoding Utf8WithBom = new(encoderShouldEmitUTF8Identifier: true);

    private readonly ILocalSettingsService _localSettings;
    private readonly HttpClient _apiHttpClient;
    private readonly HttpClient _downloadHttpClient;

    public AppUpdateCheckResult? LastCheckResult { get; private set; }

    public AppUpdateService(ILocalSettingsService localSettings)
    {
        _localSettings = localSettings;

        _apiHttpClient = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(15)
        };
        ConfigureDefaultHeaders(_apiHttpClient);

        _downloadHttpClient = new HttpClient
        {
            Timeout = TimeSpan.FromMinutes(15)
        };
        ConfigureDefaultHeaders(_downloadHttpClient);
    }

    public async Task<bool> GetAutoCheckOnStartupAsync()
    {
        var raw = await _localSettings.ReadSettingAsync(AutoCheckUpdateOnStartupKey).ConfigureAwait(false);
        return raw == null || Convert.ToBoolean(raw);
    }

    public Task SetAutoCheckOnStartupAsync(bool enabled)
    {
        return _localSettings.SaveSettingAsync(AutoCheckUpdateOnStartupKey, enabled);
    }

    public async Task<string> GetMirrorPrefixAsync()
    {
        var raw = await _localSettings.ReadSettingAsync(GitHubMirrorPrefixKey).ConfigureAwait(false);
        return raw?.ToString()?.Trim() ?? string.Empty;
    }

    public Task SetMirrorPrefixAsync(string? mirrorPrefix)
    {
        var cleaned = string.IsNullOrWhiteSpace(mirrorPrefix)
            ? string.Empty
            : UpdateVersionHelper.NormalizeMirrorPrefix(mirrorPrefix);
        return _localSettings.SaveSettingAsync(GitHubMirrorPrefixKey, cleaned);
    }

    public async Task<AppUpdateCheckResult> CheckForUpdateAsync(CancellationToken cancellationToken = default)
    {
        var currentVersion = AppVersionHelper.NumericVersion;
        var mirrorPrefix = await GetMirrorPrefixAsync().ConfigureAwait(false);

        try
        {
            var json = await FetchLatestReleaseJsonAsync(mirrorPrefix, cancellationToken).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            var tagName = GetStringProperty(root, "tag_name");
            if (string.IsNullOrWhiteSpace(tagName))
            {
                return StoreResult(CreateFailure(currentVersion, "GitHub Release 返回中缺少版本标签（tag_name）。"));
            }

            var releaseName = GetStringProperty(root, "name");
            if (string.IsNullOrWhiteSpace(releaseName))
            {
                releaseName = tagName;
            }

            var releaseNotes = GetStringProperty(root, "body");
            var htmlUrl = GetStringProperty(root, "html_url");
            if (string.IsNullOrWhiteSpace(htmlUrl))
            {
                htmlUrl = ApiEndpoints.GitHubReleasesPageUrl;
            }

            var (assetName, downloadUrl, assetSize) = ExtractZipAsset(root);
            var hasUpdate = UpdateVersionHelper.IsRemoteNewer(currentVersion, tagName);

            return StoreResult(new AppUpdateCheckResult(
                Success: true,
                HasUpdate: hasUpdate,
                CurrentVersion: currentVersion,
                LatestTag: tagName,
                ReleaseName: releaseName,
                ReleaseNotes: releaseNotes,
                ReleasePageUrl: htmlUrl,
                DownloadUrl: downloadUrl,
                AssetName: assetName,
                AssetSizeBytes: assetSize,
                ErrorMessage: string.Empty));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return StoreResult(CreateFailure(currentVersion, "检查更新已取消。"));
        }
        catch (TaskCanceledException)
        {
            DebugLog.Info("AppUpdateService", "检查更新请求超时");
            return StoreResult(CreateFailure(currentVersion, "连接 GitHub 超时，请稍后重试或配置加速镜像前缀。"));
        }
        catch (HttpRequestException ex)
        {
            DebugLog.Info("AppUpdateService", $"检查更新网络异常: {ex.Message}");
            return StoreResult(CreateFailure(currentVersion, $"连接 GitHub 失败：{ex.Message}"));
        }
        catch (Exception ex)
        {
            DebugLog.Info("AppUpdateService", $"解析更新信息失败: {ex.Message}");
            return StoreResult(CreateFailure(currentVersion, $"检查更新失败：{ex.Message}"));
        }
    }

    public async Task<string> DownloadUpdatePackageAsync(
        string downloadUrl,
        string? mirrorPrefix,
        IProgress<AppUpdateDownloadProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(downloadUrl))
        {
            throw new InvalidOperationException("该 Release 未附带可下载的 ZIP 更新包。");
        }

        var finalUrl = UpdateVersionHelper.BuildDownloadUrl(downloadUrl, mirrorPrefix);
        var downloadsDir = Path.Combine(AppPaths.CacheDir, "Updates");
        Directory.CreateDirectory(downloadsDir);
        CleanupStaleDownloads(downloadsDir);

        var fileName = $"PlumTool-Update-{DateTime.Now:yyyyMMddHHmmss}.zip";
        var finalPath = Path.Combine(downloadsDir, fileName);
        var partPath = finalPath + ".part";

        DebugLog.Info("AppUpdateService", $"开始下载更新包: {finalUrl}");

        try
        {
            using var response = await _downloadHttpClient
                .GetAsync(finalUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);
            response.EnsureSuccessStatusCode();

            var totalBytes = response.Content.Headers.ContentLength;
            await using (var remoteStream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
            await using (var localStream = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                var buffer = new byte[65536];
                long received = 0;
                var lastReportTick = 0L;
                int read;

                while ((read = await remoteStream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    await localStream.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    received += read;

                    // 节流 UI 进度汇报（每 80ms 或下载满 100% 时汇报），避免高速网络下淹没 UI 线程
                    var nowTick = Environment.TickCount64;
                    var isComplete = totalBytes.HasValue && received >= totalBytes.Value;
                    if (progress != null && (isComplete || nowTick - lastReportTick >= 80))
                    {
                        lastReportTick = nowTick;
                        var percent = totalBytes.HasValue && totalBytes.Value > 0
                            ? Math.Clamp(received * 100.0 / totalBytes.Value, 0, 100)
                            : 0;
                        progress.Report(new AppUpdateDownloadProgress(received, totalBytes, percent));
                    }
                }
            }

            File.Move(partPath, finalPath, overwrite: true);
            DebugLog.Info("AppUpdateService", $"更新包下载完成: {finalPath}");
            return finalPath;
        }
        catch
        {
            // 下载取消或中途失败时立即清理半截 .part 临时文件
            TryDeleteFile(partPath);
            throw;
        }
    }

    public async Task<bool> PrepareAndLaunchUpdateAsync(
        string zipFilePath,
        bool deleteSourceZipAfterUpdate = false,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(zipFilePath) || !File.Exists(zipFilePath))
        {
            throw new FileNotFoundException("未找到指定的更新压缩包文件。", zipFilePath);
        }

        var stagingRoot = Path.Combine(AppPaths.CacheDir, "UpdateStaging");
        Directory.CreateDirectory(stagingRoot);
        CleanupStaleStaging(stagingRoot);

        var sessionId = $"{DateTime.Now:yyyyMMddHHmmss}_{Guid.NewGuid():N}";
        var sessionDir = Path.Combine(stagingRoot, sessionId);
        var extractDir = Path.Combine(sessionDir, "extract");
        var scriptPath = Path.Combine(stagingRoot, $"apply_update_{sessionId}.ps1");
        Directory.CreateDirectory(extractDir);

        try
        {
            await Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                ZipFile.ExtractToDirectory(zipFilePath, extractDir, overwriteFiles: true);
            }, cancellationToken).ConfigureAwait(false);

            var payloadDir = ResolvePayloadDirectory(extractDir, sessionDir, cancellationToken);
            if (string.IsNullOrEmpty(payloadDir))
            {
                throw new InvalidOperationException("所选压缩包不是有效的 PlumTool 程序包（未找到 PlumTool.exe）。");
            }

            var appDir = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);

            // 在启动替换脚本前，先在暂存区完成主插件 config.ini 的智能合并与主插件启停状态同步
            MergeMainPluginStateIntoStaging(appDir, payloadDir);

            var logPath = Path.Combine(stagingRoot, "last_update_error.log");
            var appExePath = Path.Combine(appDir, "PlumTool.exe");
            var currentPid = Environment.ProcessId;

            var scriptContent = BuildUpdatePowerShellScript(
                oldPid: currentPid,
                payloadDir: payloadDir,
                targetDir: appDir,
                appExePath: appExePath,
                sessionDir: sessionDir,
                errorLogPath: logPath,
                sourceZipToDelete: deleteSourceZipAfterUpdate ? zipFilePath : string.Empty);

            await File.WriteAllTextAsync(scriptPath, scriptContent, Utf8WithBom, cancellationToken).ConfigureAwait(false);

            var requiresElevation = !CanWriteToDirectory(appDir);
            var startInfo = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{scriptPath}\"",
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };

            if (requiresElevation)
            {
                startInfo.Verb = "runas";
            }

            DebugLog.Info("AppUpdateService",
                $"启动自更新脚本: {scriptPath}（目标目录: {appDir}，提权: {requiresElevation}）");

            try
            {
                Process.Start(startInfo);
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
            {
                // 用户取消了 UAC 提权弹窗，清理本次暂存内容并通知上层未执行退出
                TryDeleteDirectory(sessionDir);
                TryDeleteFile(scriptPath);
                return false;
            }

            return true;
        }
        catch
        {
            TryDeleteDirectory(sessionDir);
            TryDeleteFile(scriptPath);
            throw;
        }
    }

    private async Task<string> FetchLatestReleaseJsonAsync(string mirrorPrefix, CancellationToken cancellationToken)
    {
        try
        {
            return await _apiHttpClient.GetStringAsync(ApiEndpoints.GitHubLatestReleaseApiUrl, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested && !string.IsNullOrWhiteSpace(mirrorPrefix))
        {
            // 直连 GitHub API 失败且用户配置了加速前缀时，尝试通过加速前缀回退查询一次
            var mirroredApiUrl = UpdateVersionHelper.BuildDownloadUrl(ApiEndpoints.GitHubLatestReleaseApiUrl, mirrorPrefix);
            DebugLog.Info("AppUpdateService", $"直连 GitHub API 失败（{ex.Message}），尝试镜像查询: {mirroredApiUrl}");
            return await _apiHttpClient.GetStringAsync(mirroredApiUrl, cancellationToken).ConfigureAwait(false);
        }
    }

    private static (string AssetName, string DownloadUrl, long SizeBytes) ExtractZipAsset(JsonElement root)
    {
        if (!root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
        {
            return (string.Empty, string.Empty, 0);
        }

        string fallbackName = string.Empty;
        string fallbackUrl = string.Empty;
        long fallbackSize = 0;

        foreach (var asset in assets.EnumerateArray())
        {
            var name = GetStringProperty(asset, "name");
            var url = GetStringProperty(asset, "browser_download_url");
            var size = asset.TryGetProperty("size", out var sizeEl) && sizeEl.TryGetInt64(out var parsedSize)
                ? parsedSize
                : 0L;

            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(url))
            {
                continue;
            }

            if (name.Equals(ApiEndpoints.ReleaseAssetName, StringComparison.OrdinalIgnoreCase))
            {
                return (name, url, size);
            }

            if (string.IsNullOrEmpty(fallbackUrl) && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                fallbackName = name;
                fallbackUrl = url;
                fallbackSize = size;
            }
        }

        return (fallbackName, fallbackUrl, fallbackSize);
    }

    /// <summary>
    /// 识别解压结果中的实际程序根目录，自动兼容单层子目录包裹或旧版双层嵌套 ZIP
    /// </summary>
    private static string ResolvePayloadDirectory(string extractDir, string sessionDir, CancellationToken cancellationToken)
    {
        if (File.Exists(Path.Combine(extractDir, "PlumTool.exe")))
        {
            return extractDir;
        }

        var topFiles = Directory.GetFiles(extractDir);
        var topDirs = Directory.GetDirectories(extractDir);

        // 兼容单层文件夹包裹（如 PlumTool-Portable\PlumTool.exe）
        if (topFiles.Length == 0 && topDirs.Length == 1)
        {
            var singleDir = topDirs[0];
            if (File.Exists(Path.Combine(singleDir, "PlumTool.exe")))
            {
                return singleDir;
            }
        }

        // 兼容旧版 GitHub Actions 下载下来的双层嵌套 ZIP（外层 ZIP 里只有一个内层 ZIP）
        if (topDirs.Length == 0 && topFiles.Length == 1 &&
            topFiles[0].EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var innerExtractDir = Path.Combine(sessionDir, "extract_inner");
            Directory.CreateDirectory(innerExtractDir);
            ZipFile.ExtractToDirectory(topFiles[0], innerExtractDir, overwriteFiles: true);

            if (File.Exists(Path.Combine(innerExtractDir, "PlumTool.exe")))
            {
                return innerExtractDir;
            }

            var innerDirs = Directory.GetDirectories(innerExtractDir);
            if (innerDirs.Length == 1 && File.Exists(Path.Combine(innerDirs[0], "PlumTool.exe")))
            {
                return innerDirs[0];
            }
        }

        return string.Empty;
    }

    /// <summary>
    /// 在暂存区中智能合并主插件 config.ini 并同步主插件禁用状态，同时不干扰用户的第三方插件目录
    /// </summary>
    private static void MergeMainPluginStateIntoStaging(string currentAppDir, string stagingPayloadDir)
    {
        var oldMainDir = Path.Combine(currentAppDir, "Plugins", PluginInjectionResolver.MainPluginFolderName);
        var newMainDir = Path.Combine(stagingPayloadDir, "Plugins", PluginInjectionResolver.MainPluginFolderName);

        if (!Directory.Exists(oldMainDir) || !Directory.Exists(newMainDir))
        {
            return;
        }

        // 1. 智能合并主插件 config.ini（以新版为结构模板，自动迁回旧版用户的非 [General] Value 设置）
        var oldConfigPath = FindExistingConfigIni(oldMainDir);
        var newConfigPath = FindExistingConfigIni(newMainDir);

        if (!string.IsNullOrEmpty(oldConfigPath) && !string.IsNullOrEmpty(newConfigPath))
        {
            PluginConfigMerger.MergeConfigFiles(newConfigPath, oldConfigPath);
            DebugLog.Info("AppUpdateService", "已完成主插件 config.ini 智能合并");
        }

        // 2. 同步主插件启停状态：兼容现行 .dll.disabled 与历史 .disabled 两种禁用文件名，
        //    若用户当前禁用了主插件（无 .dll），则将新版主插件重命名为对应的禁用文件名，避免更新后出现双文件冲突
        var oldDllPath = Path.Combine(oldMainDir, PluginInjectionResolver.MainPluginDllName);
        var oldDllDisabledPath = oldDllPath + ".disabled";
        var oldLegacyDisabledPath = Path.Combine(oldMainDir, PluginInjectionResolver.MainPluginDisabledName);
        var newDllPath = Path.Combine(newMainDir, PluginInjectionResolver.MainPluginDllName);

        if (!File.Exists(oldDllPath) && File.Exists(newDllPath))
        {
            string? targetDisabledName = null;
            if (File.Exists(oldDllDisabledPath))
            {
                targetDisabledName = PluginInjectionResolver.MainPluginDllName + ".disabled";
            }
            else if (File.Exists(oldLegacyDisabledPath))
            {
                targetDisabledName = PluginInjectionResolver.MainPluginDisabledName;
            }

            if (!string.IsNullOrEmpty(targetDisabledName))
            {
                var newDisabledPath = Path.Combine(newMainDir, targetDisabledName);
                File.Move(newDllPath, newDisabledPath, overwrite: true);
                DebugLog.Info("AppUpdateService", $"检测到主插件当前处于禁用状态，已将新版主插件同步保持为 {targetDisabledName}");
            }
        }
    }

    private static string FindExistingConfigIni(string pluginDir)
    {
        var lower = Path.Combine(pluginDir, "config.ini");
        if (File.Exists(lower)) return lower;

        var upper = Path.Combine(pluginDir, "Config.ini");
        if (File.Exists(upper)) return upper;

        return string.Empty;
    }

    private static string BuildUpdatePowerShellScript(
        int oldPid,
        string payloadDir,
        string targetDir,
        string appExePath,
        string sessionDir,
        string errorLogPath,
        string sourceZipToDelete)
    {
        static string EscapePsSingleQuoted(string value) => value.Replace("'", "''");

        var escapedPayload = EscapePsSingleQuoted(payloadDir);
        var escapedTarget = EscapePsSingleQuoted(targetDir);
        var escapedExe = EscapePsSingleQuoted(appExePath);
        var escapedSession = EscapePsSingleQuoted(sessionDir);
        var escapedLog = EscapePsSingleQuoted(errorLogPath);
        var escapedSourceZip = EscapePsSingleQuoted(sourceZipToDelete);

        return $$"""
$ErrorActionPreference = 'Stop'

$oldPid = {{oldPid}}
$sourceDir = '{{escapedPayload}}'
$targetDir = '{{escapedTarget}}'
$appExe = '{{escapedExe}}'
$sessionDir = '{{escapedSession}}'
$errorLog = '{{escapedLog}}'
$sourceZipToDelete = '{{escapedSourceZip}}'

try {
    # 等待旧版 PlumTool 进程完全退出（最多 15 秒）
    for ($i = 0; $i -lt 75; $i++) {
        $proc = Get-Process -Id $oldPid -ErrorAction SilentlyContinue
        if ($null -eq $proc) { break }
        Start-Sleep -Milliseconds 200
    }

    # 额外留出短暂缓冲时间，确保系统释放 DLL / WinAppSDK 文件句柄
    Start-Sleep -Milliseconds 450

    # 增量覆盖更新文件（绝不删除目标目录里用户已安装的第三方插件目录）
    $normalizedSource = [System.IO.Path]::GetFullPath($sourceDir).TrimEnd('\', '/')
    $files = Get-ChildItem -LiteralPath $normalizedSource -Recurse -File
    foreach ($file in $files) {
        $relativePath = $file.FullName.Substring($normalizedSource.Length).TrimStart('\', '/')
        $destPath = Join-Path $targetDir $relativePath
        $destParent = Split-Path -Path $destPath -Parent
        if (-not (Test-Path -LiteralPath $destParent)) {
            New-Item -ItemType Directory -Path $destParent -Force | Out-Null
        }

        $copied = $false
        $lastErr = $null
        for ($retry = 0; $retry -lt 12; $retry++) {
            try {
                Copy-Item -LiteralPath $file.FullName -Destination $destPath -Force
                $copied = $true
                break
            } catch {
                $lastErr = $_
                Start-Sleep -Milliseconds 400
            }
        }

        if (-not $copied) {
            throw "无法覆盖文件 '$destPath'：$lastErr"
        }
    }

    # 在线更新成功后立即清理缓存的下载压缩包（用户手动选择的本地 ZIP 传入为空，绝不误删）
    if (-not [string]::IsNullOrWhiteSpace($sourceZipToDelete) -and (Test-Path -LiteralPath $sourceZipToDelete)) {
        Remove-Item -LiteralPath $sourceZipToDelete -Force -ErrorAction SilentlyContinue
    }

    # 更新成功，传入 restart 参数启动新版 PlumTool（配合 Program.cs 单实例注销等待逻辑，避免偶发竞态）
    if (Test-Path -LiteralPath $appExe) {
        Start-Process -FilePath $appExe -ArgumentList 'restart' -WorkingDirectory $targetDir
    }
}
catch {
    $errText = "[$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')] 更新失败：$($_.Exception.Message)`r`n$($_.ScriptStackTrace)"
    try {
        [System.IO.File]::WriteAllText($errorLog, $errText, [System.Text.Encoding]::UTF8)
    } catch { }

    try {
        Add-Type -AssemblyName PresentationFramework
        [System.Windows.MessageBox]::Show(
            "PlumTool 自动更新未能完成：`r`n$($_.Exception.Message)`r`n`r`n详细日志已保存至：`r`n$errorLog",
            "PlumTool 更新失败",
            [System.Windows.MessageBoxButton]::OK,
            [System.Windows.MessageBoxImage]::Error
        ) | Out-Null
    } catch { }
}
finally {
    try {
        if (Test-Path -LiteralPath $sessionDir) {
            Remove-Item -LiteralPath $sessionDir -Recurse -Force -ErrorAction SilentlyContinue
        }
    } catch { }

    try {
        if (Test-Path -LiteralPath $PSCommandPath) {
            Remove-Item -LiteralPath $PSCommandPath -Force -ErrorAction SilentlyContinue
        }
    } catch { }
}
""";
    }

    private static bool CanWriteToDirectory(string directory)
    {
        try
        {
            var probe = Path.Combine(directory, $".plumtool_write_probe_{Guid.NewGuid():N}.tmp");
            using (File.Create(probe))
            {
            }

            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static void CleanupStaleStaging(string stagingRoot)
    {
        try
        {
            var cutoff = DateTime.UtcNow.AddDays(-1);
            foreach (var dir in Directory.EnumerateDirectories(stagingRoot))
            {
                try
                {
                    if (Directory.GetLastWriteTimeUtc(dir) < cutoff)
                    {
                        Directory.Delete(dir, recursive: true);
                    }
                }
                catch
                {
                }
            }

            foreach (var file in Directory.EnumerateFiles(stagingRoot, "apply_update_*.ps1"))
            {
                try
                {
                    if (File.GetLastWriteTimeUtc(file) < cutoff)
                    {
                        File.Delete(file);
                    }
                }
                catch
                {
                }
            }
        }
        catch
        {
        }
    }

    private static void CleanupStaleDownloads(string downloadsDir)
    {
        try
        {
            var cutoff = DateTime.UtcNow.AddDays(-1);
            foreach (var file in Directory.EnumerateFiles(downloadsDir))
            {
                try
                {
                    if (File.GetLastWriteTimeUtc(file) < cutoff)
                    {
                        File.Delete(file);
                    }
                }
                catch
                {
                }
            }
        }
        catch
        {
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch
        {
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
        }
    }

    private static void ConfigureDefaultHeaders(HttpClient client)
    {
        client.DefaultRequestHeaders.UserAgent.Clear();
        client.DefaultRequestHeaders.UserAgent.Add(
            new ProductInfoHeaderValue("PlumTool", AppVersionHelper.NumericVersion));
        client.DefaultRequestHeaders.Accept.Add(
            new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
    }

    private static string GetStringProperty(JsonElement element, string propertyName)
    {
        return element.TryGetProperty(propertyName, out var prop) && prop.ValueKind == JsonValueKind.String
            ? prop.GetString()?.Trim() ?? string.Empty
            : string.Empty;
    }

    private AppUpdateCheckResult StoreResult(AppUpdateCheckResult result)
    {
        LastCheckResult = result;
        return result;
    }

    private static AppUpdateCheckResult CreateFailure(string currentVersion, string errorMessage) =>
        new(
            Success: false,
            HasUpdate: false,
            CurrentVersion: currentVersion,
            LatestTag: string.Empty,
            ReleaseName: string.Empty,
            ReleaseNotes: string.Empty,
            ReleasePageUrl: ApiEndpoints.GitHubReleasesPageUrl,
            DownloadUrl: string.Empty,
            AssetName: string.Empty,
            AssetSizeBytes: 0,
            ErrorMessage: errorMessage);
}
