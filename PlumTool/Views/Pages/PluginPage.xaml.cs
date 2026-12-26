/*
 * 插件管理页代码后置
 */

using Microsoft.UI.Xaml.Controls;
using PlumTool.ViewModels;

namespace PlumTool.Views;

public sealed partial class PluginPage : Page
{
    public PluginViewModel ViewModel { get; }
    public MainViewModel MainViewModel { get; }

    public PluginPage()
    {
        ViewModel = App.GetService<PluginViewModel>();
        MainViewModel = App.GetService<MainViewModel>();

        InitializeComponent();

        ViewModel.DuplicateDetected += ViewModel_DuplicateDetected;
    }
}
