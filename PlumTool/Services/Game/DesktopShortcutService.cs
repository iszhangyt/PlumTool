/*
 * 桌面一键注入快捷方式与启动命令行生成服务
 */

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using PlumTool.Contracts.Services;
using PlumTool.Helpers;
using PlumTool.ViewModels;

namespace PlumTool.Services;

public interface IDesktopShortcutService
{
    Task ShowCreateShortcutDialogAsync(XamlRoot xamlRoot);
}

public class DesktopShortcutService : IDesktopShortcutService
{
    private readonly ILocalSettingsService _localSettings;

    public DesktopShortcutService(ILocalSettingsService localSettings)
    {
        _localSettings = localSettings;
    }

    public static string BuildElevatedShortcutArguments(
        string gameExePath,
        string? presetId = null,
        string? customLaunchParams = null) =>
        ShortcutArgumentBuilder.BuildElevatedShortcutArguments(gameExePath, presetId, customLaunchParams);

    public static string SanitizeShortcutFileName(string? name, string fallbackName = "原神一键注入启动") =>
        ShortcutArgumentBuilder.SanitizeShortcutFileName(name, fallbackName);

    public async Task ShowCreateShortcutDialogAsync(XamlRoot xamlRoot)
    {
        try
        {
            var rawPath = (await _localSettings.ReadSettingAsync(GameLauncherService.GamePathKey))?.ToString();
            if (string.IsNullOrWhiteSpace(rawPath))
            {
                await ShowMessageAsync(xamlRoot, "未配置游戏路径", "请先在“设置”页面选择或自动识别游戏安装路径。");
                return;
            }

            var finalExePath = rawPath;
            if (Directory.Exists(rawPath))
            {
                var exeNames = await GameExeManager.GetExeNamesAsync();
                var matched = exeNames
                    .Select(name => Path.Combine(rawPath, name))
                    .FirstOrDefault(File.Exists);

                if (string.IsNullOrEmpty(matched))
                {
                    await ShowMessageAsync(xamlRoot, "未找到游戏程序", $"在目录“{rawPath}”中未找到游戏可执行文件。");
                    return;
                }

                finalExePath = matched;
            }
            else if (!File.Exists(finalExePath))
            {
                await ShowMessageAsync(xamlRoot, "游戏路径无效", $"找不到游戏路径：{rawPath}");
                return;
            }

            var appPath = Environment.ProcessPath ?? string.Empty;

            var presets = await Task.Run(() =>
            {
                var primaryDir = PluginPresetStorage.GetDirectory();
                var loaded = PluginPresetStorage.ReadPresets(primaryDir, includeLegacyMain: true);
                if (loaded.Count > 0) return loaded;

                var fallbackDir = PluginPresetStorage.GetFallbackDirectory();
                return !string.Equals(primaryDir, fallbackDir, StringComparison.OrdinalIgnoreCase)
                    ? PluginPresetStorage.ReadPresets(fallbackDir, includeLegacyMain: true)
                    : loaded;
            });

            var presetComboBox = new ComboBox
            {
                ItemsSource = presets,
                DisplayMemberPath = "Name",
                PlaceholderText = "默认使用当前注入配置（不指定预设）",
                Width = 340,
                Margin = new Thickness(0, 6, 0, 0)
            };

            const string defaultShortcutName = "原神一键注入启动";
            var nameTextBox = new TextBox
            {
                Text = defaultShortcutName,
                PlaceholderText = "输入桌面快捷方式名称",
                Width = 340,
                Margin = new Thickness(0, 6, 0, 0)
            };

            var nameEdited = false;
            nameTextBox.TextChanged += (_, _) => nameEdited = true;
            presetComboBox.SelectionChanged += (_, _) =>
            {
                if (!nameEdited && presetComboBox.SelectedItem is PresetModel preset)
                {
                    nameTextBox.Text = string.IsNullOrWhiteSpace(preset.Name) ? defaultShortcutName : preset.Name;
                }
            };

            var isCustomParamsEnabledObj =
                await _localSettings.ReadSettingAsync(GameLauncherService.IsCustomLaunchParametersEnabledKey);
            var isCustomParamsEnabled = isCustomParamsEnabledObj != null && Convert.ToBoolean(isCustomParamsEnabledObj);

            var customLaunchParams = isCustomParamsEnabled
                ? (await _localSettings.ReadSettingAsync(GameLauncherService.CustomLaunchParametersKey))?.ToString()
                : null;

            var customParamsDisplay = string.IsNullOrWhiteSpace(customLaunchParams) ? "无" : customLaunchParams;

            var contentPanel = new StackPanel { Spacing = 8 };
            contentPanel.Children.Add(new TextBlock
            {
                Text = "生成的快捷方式将以管理员身份静默执行注入并直接启动游戏，无需打开主界面。",
                TextWrapping = TextWrapping.Wrap
            });
            contentPanel.Children.Add(new TextBlock
            {
                Text = $"将自动带入自定义启动参数：{customParamsDisplay}",
                Opacity = 0.75,
                TextWrapping = TextWrapping.Wrap
            });
            contentPanel.Children.Add(new TextBlock
            {
                Text = "指定注入预设（可选）：",
                Margin = new Thickness(0, 6, 0, 0)
            });
            contentPanel.Children.Add(presetComboBox);
            contentPanel.Children.Add(new TextBlock
            {
                Text = "快捷方式名称：",
                Margin = new Thickness(0, 6, 0, 0)
            });
            contentPanel.Children.Add(nameTextBox);

            var choiceDialog = new ContentDialog
            {
                Title = "生成桌面一键注入快捷方式",
                Content = contentPanel,
                PrimaryButtonText = "生成桌面快捷方式",
                SecondaryButtonText = "复制启动命令行",
                CloseButtonText = "取消",
                DefaultButton = ContentDialogButton.Primary,
                XamlRoot = xamlRoot
            };

            var choiceResult = await choiceDialog.ShowAsync();
            if (choiceResult == ContentDialogResult.None)
            {
                return;
            }

            var presetId = (presetComboBox.SelectedItem as PresetModel)?.Id;
            var argsOnly = BuildElevatedShortcutArguments(finalExePath, presetId, customLaunchParams);
            var fullCommandLine = $"{GameLauncherService.QuoteArgument(appPath)} {argsOnly}";

            if (choiceResult == ContentDialogResult.Primary)
            {
                var desktopPath = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                var shortcutName = SanitizeShortcutFileName(nameTextBox.Text, defaultShortcutName);
                var shortcutPath = Path.Combine(desktopPath, shortcutName);

                var shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null)
                {
                    await ShowMessageAsync(xamlRoot, "创建失败", "无法初始化 WScript.Shell 组件。");
                    return;
                }

                dynamic shell = Activator.CreateInstance(shellType)!;
                var shortcut = shell.CreateShortcut(shortcutPath);
                shortcut.TargetPath = appPath;
                shortcut.Arguments = argsOnly;
                shortcut.WorkingDirectory = AppContext.BaseDirectory;
                shortcut.IconLocation = finalExePath + ",0";
                shortcut.Description = "PlumTool 一键注入启动游戏";
                shortcut.Save();

                // 设置 LNK 文件头第 21 字节 RunAs 标志位，使双击时自动请求管理员权限
                using (var fs = new FileStream(shortcutPath, FileMode.Open, FileAccess.ReadWrite))
                {
                    fs.Seek(21, SeekOrigin.Begin);
                    var b = fs.ReadByte();
                    fs.Seek(21, SeekOrigin.Begin);
                    fs.WriteByte((byte)(b | 0x20));
                }

                await ShowMessageAsync(xamlRoot, "快捷方式已创建", $"已成功在桌面生成快捷方式：\n{shortcutPath}");
            }
            else if (choiceResult == ContentDialogResult.Secondary)
            {
                var argTextBox = new TextBox
                {
                    Text = fullCommandLine,
                    IsReadOnly = true,
                    TextWrapping = TextWrapping.Wrap,
                    Height = 100,
                    AcceptsReturn = true,
                    FontFamily = new FontFamily("Consolas, Courier New, Monospace")
                };

                var copyDialog = new ContentDialog
                {
                    Title = "完整一键注入启动命令行",
                    Content = new StackPanel
                    {
                        Spacing = 10,
                        Children =
                        {
                            new TextBlock
                            {
                                Text = "你可以将以下命令行用于第三方启动器、脚本或手动快捷方式：",
                                TextWrapping = TextWrapping.Wrap
                            },
                            argTextBox
                        }
                    },
                    PrimaryButtonText = "复制并关闭",
                    CloseButtonText = "关闭",
                    DefaultButton = ContentDialogButton.Primary,
                    XamlRoot = xamlRoot
                };

                if (await copyDialog.ShowAsync() == ContentDialogResult.Primary)
                {
                    var package = new Windows.ApplicationModel.DataTransfer.DataPackage();
                    package.SetText(fullCommandLine);
                    Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(package);
                }
            }
        }
        catch (Exception ex)
        {
            await ShowMessageAsync(xamlRoot, "操作失败", $"创建快捷方式时发生异常：{ex.Message}");
        }
    }

    private static async Task ShowMessageAsync(XamlRoot xamlRoot, string title, string content)
    {
        var dialog = new ContentDialog
        {
            Title = title,
            Content = content,
            CloseButtonText = "确定",
            XamlRoot = xamlRoot
        };
        await dialog.ShowAsync();
    }
}
