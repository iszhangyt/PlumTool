/*
 * 插件管理页：跳转插件配置页
 */

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using PlumTool.Helpers;
using PlumTool.Models;

namespace PlumTool.Views;

public sealed partial class PluginPage
{
    private bool _isConfigNavigating;

    private async void OnConfigClick(object sender, RoutedEventArgs e)
    {
        if (_isConfigNavigating || sender is not Button { Tag: PluginItem item } || !item.HasConfig)
        {
            return;
        }

        var frame = Frame;
        if (frame == null || !ReferenceEquals(frame.Content, this))
        {
            return;
        }

        _isConfigNavigating = true;
        try
        {
            var folderName = new DirectoryInfo(item.DirectoryPath).Name;
            var isMainPlugin = folderName.Equals(PluginInjectionResolver.MainPluginFolderName,
                StringComparison.OrdinalIgnoreCase);
            var navView = isMainPlugin ? FindParentNavigationView(this) : null;
            var pageType = isMainPlugin ? typeof(PluginSettingsPage) : typeof(PluginConfigPage);

            ExitStoryboard.Begin();
            await Task.Delay(250);
            if (!ReferenceEquals(frame.Content, this))
            {
                return;
            }

            if (!frame.Navigate(pageType, item,
                    new Microsoft.UI.Xaml.Media.Animation.SuppressNavigationTransitionInfo()))
            {
                ExitStoryboard.Stop();
                EntranceStoryboard.Begin();
                return;
            }

            if (navView != null)
            {
                foreach (var menuItem in navView.MenuItems)
                {
                    if (menuItem is NavigationViewItem navItem &&
                        navItem.Tag?.ToString() == MainWindow.PluginSettingsNavTag)
                    {
                        navView.SelectedItem = navItem;
                        break;
                    }
                }
            }
        }
        finally
        {
            _isConfigNavigating = false;
        }
    }

    private static NavigationView? FindParentNavigationView(DependencyObject child)
    {
        var parentObject = VisualTreeHelper.GetParent(child);
        if (parentObject == null) return null;
        if (parentObject is NavigationView parent) return parent;
        return FindParentNavigationView(parentObject);
    }
}
