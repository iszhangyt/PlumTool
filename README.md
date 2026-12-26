# PlumTool

基于 WinUI 3 (.NET 8) 的极简、纯本地离线版《原神》插件注入与启动工具。

## 核心功能

- **极简主页**：自动同步米哈游 / HoYoVerse 官方最新静态壁纸（或使用本地静态图片），提供一键注入启动、普通启动与桌面一键注入快捷方式入口。
- **注入设置**：可视化编辑主插件 `Plugins\FuFuPlugin\config.ini` 分组选项，支持注入预设保存/切换管理与自定义启动参数（窗口模式、分辨率、目标显示器、自定义命令行）。
- **本地插件管理**：纯本地扫描与管理 `Plugins\` 目录，支持本地导入 `.dll` / `.zip` / `.7z` / `.rar`、启用/禁用、重命名、删除及通用 INI 配置编辑。
- **应用内无损自更新**：支持启动时后台静默检测（可关闭）、在「设置」页一键从 GitHub Releases 在线下载更新（支持自定义加速镜像前缀）或选择本地 `PlumTool-Portable.zip` 离线更新；更新时完整保留所有第三方插件、全局设置与预设，并智能合并主插件 `Plugins\FuFuPlugin\config.ini`。
- **桌面一键注入快捷方式**：支持指定注入预设并带入自定义启动参数，一键在桌面生成自动管理员提权的 `.lnk` 快捷方式（支持 DLL / EXE 两种注入模式）或复制完整启动命令行。
- **零外部依赖**：完全离线优先，纯 JSON 存储配置（`%LocalAppData%\PlumTool\Data\settings.json`），无任何第三方服务器连接、遥测上报或签名拦截；仅保留简体中文资源与纯本地同名插件 DLL 冲突检测。

## 目录结构

- `PlumTool/`：主客户端（WinUI 3 / .NET 8，Windows 10/11 x64）
- `PlumTool.Tests/`：核心逻辑单元测试（xUnit）
- `.github/workflows/dotnet-desktop.yml`：GitHub Actions 自动构建流水线（联合编译 `LOKOP10/FufuLauncher.UnlockerIsland-Lite` 并输出 `PlumTool-Portable.zip`）

## 本地编译与测试

需要安装 **.NET 8.0 SDK**（Windows 10/11）：

```powershell
# 运行单元测试
dotnet test PlumTool.Tests\PlumTool.Tests.csproj -c Release

# 编译 Release x64 主程序
dotnet build PlumTool\PlumTool.csproj -c Release -p:Platform=x64
```

本地测试实际注入时，将注入器与主插件放入构建输出目录对应位置即可（或在 GitHub Actions 触发工作流直接下载完整整合后的 `PlumTool-Portable.zip`）：

- `Launcher.dll` / `Launcher_2.exe` -> 程序根目录
- `FufuLauncher.UnlockerIsland.dll` -> `Plugins\FuFuPlugin\`
