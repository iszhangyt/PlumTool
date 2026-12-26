/*
 * 插件管理页：全局注入总开关
 */

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace PlumTool.Views;

public sealed partial class PluginPage
{
    private void OnInjectionToggled(object sender, RoutedEventArgs e)
    {
        if (sender is ToggleSwitch toggleSwitch && toggleSwitch.IsOn != MainViewModel.UseInjection)
        {
            MainViewModel.UseInjection = toggleSwitch.IsOn;
        }
    }
}
