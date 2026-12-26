/*
 * 精简设置页代码后置
 */

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PlumTool.Services;
using PlumTool.ViewModels;
using Windows.Storage.Pickers;

namespace PlumTool.Views;

public sealed partial class SettingsPage : Page
{
    public SettingsViewModel ViewModel { get; }
    private readonly IDesktopShortcutService _shortcutService;

    public SettingsPage()
    {
        ViewModel = App.GetService<SettingsViewModel>();
        _shortcutService = App.GetService<IDesktopShortcutService>();
        InitializeComponent();
    }

    private async void OnPageLoaded(object sender, RoutedEventArgs e)
    {
        await ViewModel.LoadAsync();
    }

    private async void OnCreateShortcutClick(object sender, RoutedEventArgs e)
    {
        if (XamlRoot == null) return;
        await _shortcutService.ShowCreateShortcutDialogAsync(XamlRoot);
    }

    private async void OnDownloadAndApplyUpdateClick(object sender, RoutedEventArgs e)
    {
        if (XamlRoot == null || ViewModel.IsUpdateBusy) return;

        var dialog = new ContentDialog
        {
            Title = $"确认更新至 {ViewModel.LatestTagText}",
            Content =
                "更新流程将自动执行以下操作：\n" +
                "1. 下载新版 PlumTool-Portable.zip 并智能合并主插件 config.ini（保留你的现有配置并吸收新版配置项）；\n" +
                "2. 完整保留你自行导入的第三方插件目录及所有全局设置、预设；\n" +
                "3. 临时关闭当前窗口，替换核心文件后自动重新启动新版 PlumTool。\n\n" +
                "确认立即开始下载并更新吗？",
            PrimaryButtonText = "立即更新",
            CloseButtonText = "取消",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };

        var result = await dialog.ShowAsync();
        if (result == ContentDialogResult.Primary)
        {
            await ViewModel.DownloadAndApplyUpdateAsync();
        }
    }

    private async void OnPickLocalZipUpdateClick(object sender, RoutedEventArgs e)
    {
        if (XamlRoot == null || ViewModel.IsUpdateBusy) return;

        var zipPath = await FilePickerService.PickOpenFileAsync(
            null,
            new[] { ("PlumTool 便携版更新包", new[] { ".zip" }) },
            PickerLocationId.Downloads);

        if (string.IsNullOrWhiteSpace(zipPath)) return;

        var fileName = Path.GetFileName(zipPath);
        var dialog = new ContentDialog
        {
            Title = "确认从本地压缩包无损更新",
            Content =
                $"已选择更新包：{fileName}\n\n" +
                "软件将校验包内 PlumTool.exe、智能合并主插件 config.ini、完整保留你的第三方插件与全局预设，随后短暂重启完成更新。\n\n" +
                "确定继续吗？",
            PrimaryButtonText = "开始更新",
            CloseButtonText = "取消",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };

        var result = await dialog.ShowAsync();
        if (result == ContentDialogResult.Primary)
        {
            await ViewModel.ApplyLocalZipUpdateAsync(zipPath);
        }
    }
}
