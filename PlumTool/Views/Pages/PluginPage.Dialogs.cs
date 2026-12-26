/*
 * 插件管理页弹窗交互（同名插件重复提示）
 */

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PlumTool.Helpers;

namespace PlumTool.Views;

public sealed partial class PluginPage
{
    private async void ViewModel_DuplicateDetected(object? sender, string message)
    {
        await Task.Delay(1000);

        DispatcherQueue.TryEnqueue(async () =>
        {
            if (XamlRoot == null || !IsLoaded) return;
            await ShowDuplicateDialog(message);
        });
    }

    private async Task ShowDuplicateDialog(string message)
    {
        if (XamlRoot == null) return;

        var dialog = new ContentDialog
        {
            Title = "PluginPage_DuplicateTitle".GetLocalized(),
            Content = new ScrollViewer
            {
                Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
                MaxHeight = 300
            },
            PrimaryButtonText = "PluginPage_OpenPluginFolderBtn".GetLocalized(),
            CloseButtonText = "PluginPage_IgnoreBtn".GetLocalized(),
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            ViewModel.OpenFolderCommand.Execute(null);
        }
    }
}
