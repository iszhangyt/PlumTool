/*
 * 启动参数配置面板代码后置
 */

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PlumTool.ViewModels;

namespace PlumTool.Views.Controls;

public sealed partial class LaunchConfigurationPanel : UserControl
{
    public LaunchConfigurationViewModel ViewModel { get; }

    public LaunchConfigurationPanel()
    {
        ViewModel = App.GetService<LaunchConfigurationViewModel>();
        DataContext = ViewModel;
        InitializeComponent();
    }

    public async Task LoadAsync()
    {
        LoadError.IsOpen = false;
        try
        {
            await ViewModel.LoadAsync();
        }
        catch (Exception ex)
        {
            LoadError.Message = ex.Message;
            LoadError.IsOpen = true;
        }
    }

    private async void OnRetryClick(object sender, RoutedEventArgs e) => await LoadAsync();

    private void OnResolutionPresetChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is not ComboBox { SelectedItem: ComboBoxItem { Tag: string resolution } } combo) return;
        ViewModel.SetResolutionPresetCommand.Execute(resolution);
        combo.SelectedIndex = -1;
    }

    private void OnIdentifyMonitorsClick(object sender, RoutedEventArgs e) => Helpers.MonitorHelper.IdentifyAll();
}
