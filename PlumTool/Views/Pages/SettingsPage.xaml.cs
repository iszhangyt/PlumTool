/*
 * 精简设置页代码后置
 */

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PlumTool.Services;
using PlumTool.ViewModels;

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
}
