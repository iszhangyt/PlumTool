/*
 * PlumTool 主窗口（4 页极简骨架：主页 / 注入设置 / 插件管理 / 设置）
 */

using CommunityToolkit.Mvvm.Messaging;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
using PlumTool.Contracts.Services;
using PlumTool.Helpers;
using PlumTool.Messages;
using PlumTool.Models;
using PlumTool.Services;
using PlumTool.Services.Background;
using PlumTool.Views;

namespace PlumTool;

public sealed partial class MainWindow : WindowEx
{
    public const string HomeNavTag = "PlumTool.ViewModels.MainViewModel";
    public const string PluginSettingsNavTag = "PlumTool.ViewModels.PluginSettingsViewModel";
    public const string PluginsNavTag = "PlumTool.ViewModels.PluginViewModel";
    public const string SettingsNavTag = "PlumTool.ViewModels.SettingsViewModel";

    private readonly ILocalSettingsService _localSettingsService;
    private readonly IBackgroundRenderer _backgroundRenderer;
    private readonly DispatcherQueue _dispatcherQueue;
    private CancellationTokenSource? _notificationCts;

    public MainWindow()
    {
        InitializeComponent();

        _localSettingsService = App.GetService<ILocalSettingsService>();
        _backgroundRenderer = App.GetService<IBackgroundRenderer>();
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();

        Title = "PlumTool";
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets/WindowIcon.ico"));
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        App.AppTitlebar = AppTitleBar;

        MinWidth = 880;
        MinHeight = 560;

        Closed += OnWindowClosed;

        WeakReferenceMessenger.Default.Register<NotificationMessage>(this, (_, m) =>
        {
            _dispatcherQueue.TryEnqueue(() => ShowNotification(m));
        });

        WeakReferenceMessenger.Default.Register<BackgroundRefreshMessage>(this, (_, _) =>
        {
            _dispatcherQueue.TryEnqueue(() => _ = LoadGlobalBackgroundAsync());
        });
    }

    public Task InitializeWindowSizeAsync()
    {
        Width = 1200;
        Height = 720;
        WindowManagerHelper.CenterWindowOnScreen(AppWindow, Width, Height);
        return Task.CompletedTask;
    }

    private async void NavigationView_Loaded(object sender, RoutedEventArgs e)
    {
        await LoadGlobalBackgroundAsync();
        NavigationView.SelectedItem = NavigationView.MenuItems[0];
        NavigateToPage(HomeNavTag);
    }

    private void NavigationView_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is NavigationViewItem item && item.Tag is string tag && !string.IsNullOrWhiteSpace(tag))
        {
            NavigateToPage(tag);
        }
    }

    public void NavigateToPage(string viewModelTag)
    {
        var pageType = viewModelTag switch
        {
            HomeNavTag => typeof(MainPage),
            PluginSettingsNavTag => typeof(PluginSettingsPage),
            PluginsNavTag => typeof(PluginPage),
            SettingsNavTag => typeof(SettingsPage),
            _ => null
        };

        if (pageType == null || ContentFrame.CurrentSourcePageType == pageType)
        {
            return;
        }

        ContentFrame.Navigate(pageType, null, new DrillInNavigationTransitionInfo());
        SyncPageBackdrop(pageType == typeof(MainPage));
        SyncNavSelection(viewModelTag);
    }

    public void NavigateToSettingsPage() => NavigateToPage(SettingsNavTag);

    private void SyncPageBackdrop(bool isHomePage)
    {
        // 主页保持纯净壁纸展示，其他功能页加柔和背景遮罩保证文字清晰
        PageContentBackdrop.Opacity = isHomePage ? 0.0 : 0.82;
    }

    private void SyncNavSelection(string tag)
    {
        var target = NavigationView.MenuItems
            .Concat(NavigationView.FooterMenuItems)
            .OfType<NavigationViewItem>()
            .FirstOrDefault(i => string.Equals(i.Tag?.ToString(), tag, StringComparison.Ordinal));

        if (target != null && !ReferenceEquals(NavigationView.SelectedItem, target))
        {
            NavigationView.SelectedItem = target;
        }
    }

    public async Task LoadGlobalBackgroundAsync()
    {
        try
        {
            var source = (await _localSettingsService.ReadSettingAsync(LocalSettingsService.BackgroundSourceKey))?.ToString() ?? "Official";
            BackgroundRenderResult result;

            if (string.Equals(source, "Custom", StringComparison.OrdinalIgnoreCase))
            {
                var customPath = (await _localSettingsService.ReadSettingAsync(LocalSettingsService.CustomBackgroundPathKey))?.ToString() ?? string.Empty;
                result = await _backgroundRenderer.GetCustomBackgroundAsync(customPath);
            }
            else
            {
                var serverRaw = (await _localSettingsService.ReadSettingAsync(LocalSettingsService.BackgroundServerKey))?.ToString();
                var server = string.Equals(serverRaw, "OS", StringComparison.OrdinalIgnoreCase)
                    ? ServerType.OS
                    : ServerType.CN;
                result = await _backgroundRenderer.GetOfficialBackgroundAsync(server);
            }

            if (result.ImageSource != null)
            {
                GlobalBackgroundImage.Source = result.ImageSource;
            }
        }
        catch (Exception ex)
        {
            DebugLog.Info("MainWindow", $"加载壁纸失败: {ex.Message}");
        }
    }

    public void ShowNotification(NotificationMessage message)
    {
        _notificationCts?.Cancel();
        _notificationCts = new CancellationTokenSource();
        var token = _notificationCts.Token;

        NotificationBar.Title = message.Title;
        NotificationBar.Message = message.Message;
        NotificationBar.Severity = message.Type switch
        {
            NotificationType.Success => InfoBarSeverity.Success,
            NotificationType.Warning => InfoBarSeverity.Warning,
            NotificationType.Error => InfoBarSeverity.Error,
            _ => InfoBarSeverity.Informational
        };
        NotificationBar.IsOpen = true;

        var durationMs = message.Duration > 0 ? message.Duration : 4000;
        _ = Task.Delay(durationMs, token).ContinueWith(t =>
        {
            if (t.IsCanceled) return;
            _dispatcherQueue.TryEnqueue(() => NotificationBar.IsOpen = false);
        });
    }

    private void OnWindowClosed(object sender, WindowEventArgs args)
    {
        // 移除系统托盘，点关闭直接干净退出
        WeakReferenceMessenger.Default.UnregisterAll(this);
        Environment.Exit(0);
    }
}
