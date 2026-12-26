/*
 * 纯本地插件管理 ViewModel（支持扫描、本地导入 DLL/ZIP/7z/RAR、启停、重命名、删除、打开目录）
 */

using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using PlumTool.Helpers;
using PlumTool.Messages;
using PlumTool.Models;
using PlumTool.Services;
using Windows.Storage.Pickers;

namespace PlumTool.ViewModels;

public class PluginViewModel : INotifyPropertyChanged
{
    private readonly string _pluginsPath;
    private ObservableCollection<PluginItem> _plugins = new();
    private string _statusMessage = string.Empty;
    private bool _isLoading;
    private bool _isEmpty;

    public event EventHandler<string>? DuplicateDetected;

    public ObservableCollection<PluginItem> Plugins
    {
        get => _plugins;
        set
        {
            _plugins = value;
            OnPropertyChanged();
        }
    }

    public string StatusMessage
    {
        get => _statusMessage;
        set
        {
            _statusMessage = value;
            OnPropertyChanged();
        }
    }

    public bool IsLoading
    {
        get => _isLoading;
        set
        {
            _isLoading = value;
            OnPropertyChanged();
        }
    }

    public bool IsEmpty
    {
        get => _isEmpty;
        set
        {
            _isEmpty = value;
            OnPropertyChanged();
        }
    }

    public ICommand RefreshCommand { get; }
    public ICommand AddPluginCommand { get; }
    public ICommand ImportArchiveCommand { get; }
    public ICommand TogglePluginCommand { get; }
    public ICommand DeletePluginCommand { get; }
    public ICommand SortCommand { get; }
    public ICommand OpenFolderCommand { get; }

    public PluginViewModel()
    {
        _pluginsPath = AppPaths.PluginsDir;
        RefreshCommand = new RelayCommand(LoadPlugins);
        AddPluginCommand = new RelayCommand(AddPluginAsync);
        ImportArchiveCommand = new RelayCommand(ImportArchiveAsync);
        TogglePluginCommand = new RelayCommand<PluginItem>(TogglePlugin);
        DeletePluginCommand = new RelayCommand<PluginItem>(DeletePlugin);
        SortCommand = new RelayCommand<string>(SortPlugins);
        OpenFolderCommand = new RelayCommand(OpenPluginFolder);
    }

    private void EnsureDirectoryExists()
    {
        if (!Directory.Exists(_pluginsPath))
        {
            Directory.CreateDirectory(_pluginsPath);
        }
    }

    private void UpdateIsEmpty()
    {
        IsEmpty = Plugins == null || Plugins.Count == 0;
    }

    private static (string? Name, string? Developer, string? Description) GetPluginInfoFromConfig(string? configPath)
    {
        if (string.IsNullOrEmpty(configPath) || !File.Exists(configPath)) return (null, null, null);

        string? name = null;
        string? dev = null;
        string? desc = null;

        try
        {
            var lines = File.ReadAllLines(configPath);
            var inGeneralSection = false;

            foreach (var line in lines)
            {
                var trimmed = line.Trim();
                if (string.IsNullOrWhiteSpace(trimmed)) continue;

                if (trimmed.StartsWith("[") && trimmed.EndsWith("]"))
                {
                    inGeneralSection = trimmed.Equals("[General]", StringComparison.OrdinalIgnoreCase);
                    continue;
                }

                if (inGeneralSection)
                {
                    var parts = trimmed.Split('=', 2);
                    if (parts.Length == 2)
                    {
                        var key = parts[0].Trim();
                        var val = parts[1].Trim();

                        if (key.Equals("Name", StringComparison.OrdinalIgnoreCase)) name = val;
                        else if (key.Equals("Developer", StringComparison.OrdinalIgnoreCase)) dev = val;
                        else if (key.Equals("Description", StringComparison.OrdinalIgnoreCase)) desc = val;
                    }
                }
            }
        }
        catch
        {
        }

        return (name, dev, desc);
    }

    public void LoadPlugins()
    {
        try
        {
            IsLoading = true;
            EnsureDirectoryExists();
            Plugins.Clear();

            var rootDir = new DirectoryInfo(_pluginsPath);
            var subDirs = rootDir.GetDirectories();
            var nameConflictTracker = new Dictionary<string, List<string>>();

            foreach (var dir in subDirs)
            {
                var iniFile = dir.GetFiles("config.ini").FirstOrDefault()
                              ?? dir.GetFiles("*.ini").FirstOrDefault();

                var dllFile = dir.GetFiles("*.dll").FirstOrDefault();
                var disabledFile = dir.GetFiles("*.dll.disabled").FirstOrDefault()
                                   ?? dir.GetFiles("*.disabled").FirstOrDefault();

                var targetFile = dllFile ?? disabledFile;
                if (targetFile == null) continue;

                var isEnabled = dllFile != null;

                if (iniFile == null)
                {
                    var newConfigPath = Path.Combine(dir.FullName, "config.ini");
                    var configContent =
                        $"[General]\r\nFile = {targetFile.Name}\r\nName = {dir.Name}\r\nDescription = 自动生成的插件配置\r\n";
                    File.WriteAllText(newConfigPath, configContent, Encoding.UTF8);
                    iniFile = new FileInfo(newConfigPath);
                }

                var displayName = targetFile.Name;
                var developer = string.Empty;
                var description = string.Empty;

                var info = GetPluginInfoFromConfig(iniFile.FullName);
                if (!string.IsNullOrEmpty(info.Name)) displayName = info.Name;
                if (!string.IsNullOrEmpty(info.Developer)) developer = info.Developer;
                if (!string.IsNullOrEmpty(info.Description)) description = info.Description;

                if (!nameConflictTracker.ContainsKey(displayName))
                {
                    nameConflictTracker[displayName] = new List<string>();
                }
                nameConflictTracker[displayName].Add(dir.Name);

                var pluginItem = new PluginItem
                {
                    FileName = targetFile.Name,
                    DisplayName = displayName,
                    Developer = developer,
                    Description = description,
                    FullPath = targetFile.FullName,
                    DirectoryPath = dir.FullName,
                    ConfigFilePath = iniFile.FullName,
                    IsEnabled = isEnabled,
                    FileSize = targetFile.Length,
                    DateModified = targetFile.LastWriteTime,
                    IsVersionBlocked = false,
                    VersionBlockMessage = string.Empty,
                    GameVersionText = string.Empty
                };

                Plugins.Add(pluginItem);
            }

            StatusMessage = $"已加载 {Plugins.Count} 个本地插件";
            CheckForDuplicates(nameConflictTracker);
        }
        catch (Exception ex)
        {
            StatusMessage = $"加载插件列表失败：{ex.Message}";
            DebugLog.Info("PluginViewModel", $"Load Error: {ex}");
        }
        finally
        {
            IsLoading = false;
            UpdateIsEmpty();
        }
    }

    private void CheckForDuplicates(Dictionary<string, List<string>> tracker)
    {
        var duplicates = tracker.Where(kv => kv.Value.Count > 1).ToList();
        if (!duplicates.Any()) return;

        var sb = new StringBuilder();
        sb.AppendLine("检测到多个目录存在相同名称的插件：");
        sb.AppendLine();

        foreach (var item in duplicates)
        {
            sb.AppendLine($"插件名称：{item.Key}");
            foreach (var folder in item.Value)
            {
                sb.AppendLine($"  - 目录：{folder}");
            }
            sb.AppendLine();
        }

        sb.AppendLine("建议移除或禁用重复插件以避免冲突。");
        DuplicateDetected?.Invoke(this, sb.ToString());
    }

    private async void AddPluginAsync()
    {
        try
        {
            var path = await FilePickerService.PickOpenFileAsync(
                null,
                new[] { ("插件文件 (DLL / ZIP / 7z / RAR)", new[] { ".dll", ".zip", ".7z", ".rar" }) },
                PickerLocationId.ComputerFolder,
                msg => StatusMessage = msg);

            if (string.IsNullOrEmpty(path)) return;

            var ext = Path.GetExtension(path);
            if (ext.Equals(".dll", StringComparison.OrdinalIgnoreCase))
            {
                ImportDllFile(path);
            }
            else
            {
                await ImportArchiveFileAsync(path);
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"导入插件失败：{ex.Message}";
        }
    }

    private async void ImportArchiveAsync()
    {
        try
        {
            var path = await FilePickerService.PickOpenFileAsync(
                null,
                new[] { ("插件压缩包 (ZIP / 7z / RAR)", new[] { ".zip", ".7z", ".rar" }) },
                PickerLocationId.Downloads,
                msg => StatusMessage = msg);

            if (!string.IsNullOrEmpty(path))
            {
                await ImportArchiveFileAsync(path);
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"导入压缩包失败：{ex.Message}";
        }
    }

    private void ImportDllFile(string path)
    {
        EnsureDirectoryExists();
        var fileName = Path.GetFileName(path);
        var folderName = Path.GetFileNameWithoutExtension(fileName);
        var destFolderPath = Path.Combine(_pluginsPath, folderName);

        Directory.CreateDirectory(destFolderPath);
        var destPath = Path.Combine(destFolderPath, fileName);
        File.Copy(path, destPath, true);

        var configPath = Path.Combine(destFolderPath, "config.ini");
        if (!File.Exists(configPath))
        {
            var configContent =
                $"[General]\r\nFile = {fileName}\r\nName = {folderName}\r\nDescription = 本地导入插件\r\n";
            File.WriteAllText(configPath, configContent, Encoding.UTF8);
        }

        StatusMessage = $"已导入插件：{folderName}";
        LoadPlugins();
    }

    private async Task ImportArchiveFileAsync(string archivePath)
    {
        EnsureDirectoryExists();
        var tempExtractDir = Directory.CreateTempSubdirectory("PlumTool-PluginImport-").FullName;

        try
        {
            var extractor = new PluginArchiveExtractor();
            await extractor.ExtractAsync(archivePath, tempExtractDir);

            // 若压缩包顶层只有一个子目录，直接将其作为目标插件目录；否则以压缩包名新建目录
            var topDirs = Directory.GetDirectories(tempExtractDir);
            var topFiles = Directory.GetFiles(tempExtractDir);

            string sourceDir;
            string targetFolderName;
            if (topDirs.Length == 1 && topFiles.Length == 0)
            {
                sourceDir = topDirs[0];
                targetFolderName = Path.GetFileName(sourceDir);
            }
            else
            {
                sourceDir = tempExtractDir;
                targetFolderName = Path.GetFileNameWithoutExtension(archivePath);
            }

            // 如果解压后含主插件 DLL，自动落到 FuFuPlugin 目录
            if (Directory.GetFiles(sourceDir, PluginInjectionResolver.MainPluginDllName, SearchOption.TopDirectoryOnly).Length > 0)
            {
                targetFolderName = PluginInjectionResolver.MainPluginFolderName;
            }

            var destDir = Path.Combine(_pluginsPath, targetFolderName);
            Directory.CreateDirectory(destDir);
            CopyDirectoryRecursive(sourceDir, destDir);

            StatusMessage = $"已从压缩包导入插件：{targetFolderName}";
            LoadPlugins();
        }
        finally
        {
            try { Directory.Delete(tempExtractDir, true); } catch { }
        }
    }

    private static void CopyDirectoryRecursive(string sourceDir, string destDir)
    {
        Directory.CreateDirectory(destDir);
        foreach (var file in Directory.GetFiles(sourceDir))
        {
            var destFile = Path.Combine(destDir, Path.GetFileName(file));
            File.Copy(file, destFile, overwrite: true);
        }

        foreach (var dir in Directory.GetDirectories(sourceDir))
        {
            CopyDirectoryRecursive(dir, Path.Combine(destDir, Path.GetFileName(dir)));
        }
    }

    private void TogglePlugin(PluginItem? item)
    {
        if (item == null || !File.Exists(item.FullPath)) return;

        var newPath = string.Empty;
        try
        {
            bool targetState;
            if (item.FullPath.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase))
            {
                newPath = item.FullPath[..^".disabled".Length];
                targetState = true;
            }
            else
            {
                if (!item.FullPath.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                {
                    StatusMessage = "无法识别的插件文件扩展名。";
                    return;
                }

                newPath = item.FullPath + ".disabled";
                targetState = false;
            }

            if (File.Exists(newPath))
            {
                StatusMessage = "目标状态对应的文件已存在，无法切换。";
                item.RefreshState();
                return;
            }

            File.Move(item.FullPath, newPath);
            item.FullPath = newPath;
            item.FileName = Path.GetFileName(newPath);
            item.IsEnabled = targetState;

            StatusMessage = $"已{(targetState ? "启用" : "禁用")}插件：{item.DisplayName}";
        }
        catch (Exception ex)
        {
            var lockedFile = FileLockHelper.FindLockedFile(item.FullPath, newPath);
            if (lockedFile != null)
            {
                StatusMessage = FileLockHelper.GetLockedFileMessage(lockedFile);
                NotifyPluginLockedFile(lockedFile);
                item.RefreshState();
                return;
            }

            StatusMessage = $"切换插件状态失败：{ex.Message}";
            item.RefreshState();
        }
    }

    private static void NotifyPluginLockedFile(string lockedFilePath)
    {
        WeakReferenceMessenger.Default.Send(new NotificationMessage(
            FileLockHelper.GetLockedFileTitle(),
            FileLockHelper.GetLockedFileMessage(lockedFilePath),
            NotificationType.Error,
            8000));
    }

    private void DeletePlugin(PluginItem? item)
    {
        if (item == null) return;

        if (Directory.Exists(item.DirectoryPath))
        {
            var lockedFile = FileLockHelper.FindLockedFileInDirectory(item.DirectoryPath);
            if (lockedFile != null)
            {
                StatusMessage = FileLockHelper.GetLockedFileMessage(lockedFile);
                NotifyPluginLockedFile(lockedFile);
                return;
            }
        }

        try
        {
            if (Directory.Exists(item.DirectoryPath))
            {
                Directory.Delete(item.DirectoryPath, true);
                Plugins.Remove(item);
                UpdateIsEmpty();
                StatusMessage = $"已删除插件：{item.DisplayName}";
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"删除插件失败：{ex.Message}";
        }
    }

    public void PerformRename(PluginItem item, string newName)
    {
        try
        {
            var oldDir = item.DirectoryPath;
            var parentDir = Directory.GetParent(oldDir)?.FullName;
            if (parentDir == null) return;

            var newDir = Path.Combine(parentDir, newName);
            if (string.Equals(oldDir, newDir, StringComparison.OrdinalIgnoreCase)) return;

            if (Directory.Exists(newDir))
            {
                StatusMessage = "同名文件夹已存在。";
                return;
            }

            Directory.Move(oldDir, newDir);
            item.DirectoryPath = newDir;
            item.FullPath = Path.Combine(newDir, Path.GetFileName(item.FullPath));
            if (item.HasConfig)
            {
                item.ConfigFilePath = Path.Combine(newDir, Path.GetFileName(item.ConfigFilePath));
            }

            StatusMessage = "重命名成功。";
        }
        catch (Exception ex)
        {
            StatusMessage = $"重命名失败：{ex.Message}";
        }
    }

    private void SortPlugins(string? sortType)
    {
        if (string.IsNullOrEmpty(sortType)) return;

        var sorted = sortType switch
        {
            "Name" => Plugins.OrderBy(x => x.DisplayName),
            "Size" => Plugins.OrderByDescending(x => x.FileSize),
            "Date" => Plugins.OrderByDescending(x => x.DateModified),
            "Status" => Plugins.OrderByDescending(x => x.IsEnabled),
            _ => Plugins.OrderBy(x => x.DisplayName)
        };

        var list = sorted.ToList();
        Plugins.Clear();
        foreach (var item in list) Plugins.Add(item);

        StatusMessage = "列表已重新排序。";
    }

    private void OpenPluginFolder()
    {
        try
        {
            EnsureDirectoryExists();
            Process.Start(new ProcessStartInfo
            {
                FileName = _pluginsPath,
                UseShellExecute = true,
                Verb = "open"
            });
        }
        catch
        {
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
