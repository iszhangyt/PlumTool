/*
 * 注入设置页主代码后置（已移除轻量化/FPS插件/签名/快速热键耦合）
 */

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PlumTool.Helpers;
using PlumTool.ViewModels;

namespace PlumTool.Views;

public sealed partial class PluginSettingsPage : Page
{
    public PluginSettingsViewModel ViewModel { get; }
    public MainViewModel MainVM { get; }

    private bool _isInitializing = true;

    public PluginSettingsPage()
    {
        ViewModel = new PluginSettingsViewModel(deferConfigurationLoading: true);
        MainVM = App.GetService<MainViewModel>();
        InitializeComponent();
        ViewModel.Settings.CollectionChanged += OnSettingItemsChanged;
        ViewModel.PinnedSettings.CollectionChanged += OnSettingItemsChanged;
        SettingsViewSource.Source = ViewModel.SettingGroups;
        Loaded += PluginSettingsPage_Loaded;
        Unloaded += PluginSettingsPage_Unloaded;
        ViewModel.PropertyChanged += ViewModel_PropertyChanged;
    }

    private async void PluginSettingsPage_Loaded(object sender, RoutedEventArgs e)
    {
        _isInitializing = true;
        EntranceStoryboard.Begin();
        ResetSettingEntranceAnimations(true);
        InitializeConfigurationChrome();
        ViewModel.RefreshAvailablePlugins();
        ViewModel.ActivateConfigurationLoading();
        StartMainPluginWatcher();

        if (ViewModel.IsPluginCorrupted())
        {
            var dialog = new ContentDialog
            {
                Title = "主插件文件可能损坏",
                Content = "检测到主插件 DLL 文件大小异常，建议重新放入完整的 FufuLauncher.UnlockerIsland.dll。",
                PrimaryButtonText = "知道了",
                DefaultButton = ContentDialogButton.Primary,
                XamlRoot = XamlRoot
            };
            await dialog.ShowAsync();
            if (!IsLoaded) return;
        }

        if (ViewModel.SettingsOverlayVisibility == Visibility.Visible)
        {
            SettingsOverlay.Visibility = Visibility.Visible;
            SettingsOverlay.Opacity = 1;
        }

        _isInitializing = false;
    }

    private void PluginSettingsPage_Unloaded(object sender, RoutedEventArgs e)
    {
        _settingDisableWarningDialog?.Hide();
        StopConfigurationChrome();
        ViewModel.SuspendConfigurationLoading();
        ResetSettingEntranceAnimations(false);
        ResetSettingsSelection();
        _mainPluginWatcher?.Dispose();
        _mainPluginWatcher = null;
    }

    protected override void OnNavigatedFrom(Microsoft.UI.Xaml.Navigation.NavigationEventArgs e)
    {
        StopConfigurationChrome();
        ViewModel.SuspendConfigurationLoading();
        ResetSettingEntranceAnimations(false);
        base.OnNavigatedFrom(e);
    }

    private void ViewModel_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ViewModel.IsLoadingConfiguration)
            or nameof(ViewModel.LoadedSettingCount)
            or nameof(ViewModel.TotalSettingCount))
        {
            UpdateConfigurationLoadingPresentation();
            if (ViewModel.IsLoadingConfiguration)
            {
                ResetSettingsSelection();
            }
        }

        if (_isInitializing || !IsLoaded) return;

        if (e.PropertyName == nameof(ViewModel.SettingsOverlayVisibility))
        {
            if (ViewModel.SettingsOverlayVisibility == Visibility.Visible)
            {
                SettingsOverlay.Visibility = Visibility.Visible;
                OverlayFadeIn.Begin();
            }
            else if (SettingsOverlay.Visibility == Visibility.Visible)
            {
                OverlayFadeOut.Begin();
            }
        }
        else if (e.PropertyName == nameof(ViewModel.SelectionBarVisibility))
        {
            UpdateBatchBarVisibility();
        }
        else if (e.PropertyName == nameof(ViewModel.SelectedPlugin))
        {
            RestartMainPluginWatcher();
        }
    }

    private void OverlayFadeOut_Completed(object sender, object e)
    {
        if (ViewModel.SettingsOverlayVisibility == Visibility.Collapsed)
        {
            SettingsOverlay.Visibility = Visibility.Collapsed;
        }
    }

    public bool InvertBool(bool value) => !value;

    private void OnRetryConfigurationClick(object sender, RoutedEventArgs e)
    {
        if (IsLoaded)
        {
            ViewModel.RetryConfigurationLoad();
        }
    }

    private async void OnPinSettingClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button button && button.Tag is PluginSettingItem item)
        {
            await AnimateSettingPinAsync(new[] { item }, !item.IsPinned);
        }
    }
}
