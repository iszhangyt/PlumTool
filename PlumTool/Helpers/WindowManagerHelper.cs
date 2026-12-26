/*
Copyright (c) PlumTool Dev Team. All rights reserved.
Licensed under the MIT License.
*/

using System;
using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Windows.Graphics;
using WinRT.Interop;

namespace PlumTool.Helpers
{
    public static class WindowManagerHelper
    {
        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr hwnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool BringWindowToTop(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, [MarshalAs(UnmanagedType.Bool)] bool fAttach);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

        private static readonly IntPtr HWND_TOPMOST = new(-1);
        private static readonly IntPtr HWND_NOTOPMOST = new(-2);
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_SHOWWINDOW = 0x0040;

        private const int SW_SHOW = 5;
        private const int SW_RESTORE = 9;

        /// <summary>
        /// 将已运行的窗口从最小化或被遮挡状态可靠唤醒并置前显示
        /// </summary>
        public static void BringWindowToForeground(Microsoft.UI.Xaml.Window? window)
        {
            if (window == null) return;

            try
            {
                var hwnd = WindowNative.GetWindowHandle(window);
                if (hwnd == IntPtr.Zero)
                {
                    window.Activate();
                    return;
                }

                // 若窗口处于最小化状态则先还原，否则确保可见
                ShowWindow(hwnd, IsIconic(hwnd) ? SW_RESTORE : SW_SHOW);

                if (SetForegroundWindow(hwnd) && GetForegroundWindow() == hwnd)
                {
                    BringWindowToTop(hwnd);
                    window.Activate();
                    return;
                }

                // 当 Windows 前台锁拦截后台进程置前时，临时附着前台线程输入队列并瞬时提升 Z-order 复位，确保穿透遮挡浮到最前
                var foregroundHwnd = GetForegroundWindow();
                var foregroundThread = foregroundHwnd != IntPtr.Zero
                    ? GetWindowThreadProcessId(foregroundHwnd, out _)
                    : 0;
                var currentThread = GetCurrentThreadId();

                var attached = foregroundThread != 0 &&
                               foregroundThread != currentThread &&
                               AttachThreadInput(foregroundThread, currentThread, true);
                try
                {
                    SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
                    SetWindowPos(hwnd, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
                    BringWindowToTop(hwnd);
                    SetForegroundWindow(hwnd);
                }
                finally
                {
                    if (attached)
                    {
                        AttachThreadInput(foregroundThread, currentThread, false);
                    }
                }

                window.Activate();
            }
            catch
            {
                try { window.Activate(); } catch { }
            }
        }

        public static double GetScaleFactor(Microsoft.UI.Xaml.Window window)
        {
            var hwnd = WindowNative.GetWindowHandle(window);
            var dpi = GetDpiForWindow(hwnd);
            return dpi / 96.0;
        }

        public static void ResizeWithDpi(AppWindow appWindow, Microsoft.UI.Xaml.Window window, int logicalWidth,
            int logicalHeight)
        {
            var hwnd = WindowNative.GetWindowHandle(window);
            var dpi = GetDpiForWindow(hwnd);
            var scale = dpi / 96.0;
            var physicalWidth = (int)Math.Round(logicalWidth * scale);
            var physicalHeight = (int)Math.Round(logicalHeight * scale);
            appWindow.Resize(new SizeInt32(physicalWidth, physicalHeight));
        }

        public static void CenterWindowOnScreen(AppWindow appWindow, double currentWidth, double currentHeight)
        {
            try
            {
                var displayArea = DisplayArea.GetFromWindowId(appWindow.Id, DisplayAreaFallback.Primary);
                if (displayArea == null) return;

                var workArea = displayArea.WorkArea;
                var currentSize = appWindow.Size;

                if (currentSize.Width <= 0 || currentSize.Height <= 0)
                {
                    currentSize = new SizeInt32((int)Math.Round(currentWidth), (int)Math.Round(currentHeight));
                }

                var targetX = workArea.X + Math.Max(0, (workArea.Width - currentSize.Width) / 2);
                var targetY = workArea.Y + Math.Max(0, (workArea.Height - currentSize.Height) / 2);

                appWindow.Move(new PointInt32(targetX, targetY));
            }
            catch
            {
            }
        }
    }
}