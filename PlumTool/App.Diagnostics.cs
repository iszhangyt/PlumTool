/*
 * PlumTool 本地异常处理与崩溃日志（已移除所有远程遥测/Sentry）
 */

using System.Net.Sockets;
using System.Runtime.InteropServices;
using PlumTool.Helpers;

namespace PlumTool;

public partial class App
{
    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    public static extern int MessageBox(IntPtr hWnd, string text, string caption, uint type);

    private const uint MB_OK = 0x00000000;
    private const uint MB_ICONERROR = 0x00000010;

    private void ShowCrashDialog(string source, Exception? ex)
    {
        if (ex == null) return;

        var message = $"程序在 {source} 阶段发生未处理异常：\n\n{ex.Message}\n\n{ex.StackTrace}";
        MessageBox(IntPtr.Zero, message, "PlumTool 发生错误", MB_OK | MB_ICONERROR);
    }

    private void TaskScheduler_UnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        e.SetObserved();

        var baseEx = e.Exception?.GetBaseException();
        if (baseEx is SocketException
            || baseEx is ObjectDisposedException
            || baseEx is OperationCanceledException)
        {
            DebugLog.Info("App.Diagnostics", $"忽略后台非致命异常: {baseEx.GetType().Name}: {baseEx.Message}");
            return;
        }

        LogException(e.Exception, "UnobservedTaskException");
    }

    private void App_UnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        LogException(e.Exception, "App_UnhandledException");

        if (e.Exception is InvalidCastException ||
            (e.Exception is COMException comEx && comEx.HResult == unchecked((int)0x80000019)))
        {
            DebugLog.Info("App.Diagnostics", $"忽略非致命 COM/类型转换异常: {e.Exception.Message}");
            return;
        }

        ShowCrashDialog("UI 线程未处理异常", e.Exception);
        Environment.Exit(-1);
    }

    private void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        var ex = e.ExceptionObject as Exception;
        LogException(ex, "CurrentDomain_UnhandledException");
        ShowCrashDialog("应用程序域致命异常", ex);
        Environment.Exit(-1);
    }

    private void LogException(Exception? ex, string source)
    {
        if (ex == null) return;

        try
        {
            var logPath = AppPaths.CrashLogFile;
            Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);

            var log = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {source}\n" +
                      $"Exception: {ex.GetType().Name}\n" +
                      $"Message: {ex.Message}\n" +
                      $"StackTrace: {ex.StackTrace}\n" +
                      new string('-', 80) + "\n";

            File.AppendAllText(logPath, log);
        }
        catch
        {
        }
    }
}
