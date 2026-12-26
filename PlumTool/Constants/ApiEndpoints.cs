/*
 * PlumTool 核心接口常量（米哈游 / HoYoVerse 官方壁纸接口与项目 GitHub Releases 更新源）
 */

namespace PlumTool.Constants;

public static class ApiEndpoints
{
    public const string BackgroundCnApi =
        "https://hyp-api.mihoyo.com/hyp/hyp-connect/api/getAllGameBasicInfo?launcher_id=jGHBHlcOq1&language=zh-cn&game_id=1Z8W5NHUQb";

    public const string BackgroundOsApi =
        "https://sg-hyp-api.hoyoverse.com/hyp/hyp-connect/api/getAllGameBasicInfo?launcher_id=VYTpXlbWo8&game_id=gopR6Cufr3&language=zh-cn";

    // 应用内自更新源（项目公开仓库 GitHub Releases）
    public const string GitHubRepoOwner = "iszhangyt";
    public const string GitHubRepoName = "PlumTool";

    public const string GitHubLatestReleaseApiUrl =
        $"https://api.github.com/repos/{GitHubRepoOwner}/{GitHubRepoName}/releases/latest";

    public const string GitHubReleasesPageUrl =
        $"https://github.com/{GitHubRepoOwner}/{GitHubRepoName}/releases";

    public const string ReleaseAssetName = "PlumTool-Portable.zip";
}
