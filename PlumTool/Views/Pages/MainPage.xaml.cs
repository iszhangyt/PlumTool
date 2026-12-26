/*
 * 极简主页代码后置
 */

using CommunityToolkit.Mvvm.Messaging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PlumTool.Messages;
using PlumTool.Services;
using PlumTool.ViewModels;

namespace PlumTool.Views;

public sealed partial class MainPage : Page
{
    public MainViewModel ViewModel { get; }
    private readonly IDesktopShortcutService _shortcutService;

    public MainPage()
    {
        ViewModel = App.GetService<MainViewModel>();
        _shortcutService = App.GetService<IDesktopShortcutService>();
        InitializeComponent();
        Unloaded += (_, _) => ViewModel.LaunchCompleted -= OnLaunchCompleted;
    }

    private async void OnPageLoaded(object sender, RoutedEventArgs e)
    {
        ViewModel.LaunchCompleted -= OnLaunchCompleted;
        ViewModel.LaunchCompleted += OnLaunchCompleted;
        await ViewModel.RefreshStateAsync();
    }

    private async void OnCreateShortcutClick(object sender, RoutedEventArgs e)
    {
        if (XamlRoot == null) return;
        await _shortcutService.ShowCreateShortcutDialogAsync(XamlRoot);
    }

    private void OnGoToSettingsClick(object sender, RoutedEventArgs e)
    {
        (App.MainWindow as MainWindow)?.NavigateToSettingsPage();
    }

    private async void OnLaunchCompleted(object? sender, LaunchResult result)
    {
        if (result.Success)
        {
            WeakReferenceMessenger.Default.Send(new NotificationMessage(
                "启动成功",
                "已拉起游戏进程。",
                NotificationType.Success,
                3000));
            return;
        }

        if (result.Cancelled) return;

        if (result.PluginDllConflicts.Count > 0 && XamlRoot != null)
        {
            await PluginDllConflictDialog.ShowAsync(result.PluginDllConflicts);
            return;
        }

        WeakReferenceMessenger.Default.Send(new NotificationMessage(
            "启动失败",
            result.ErrorMessage,
            NotificationType.Error,
            6000));
    }
}
