#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace TrayChrome
{
    public partial class MainWindow
    {
        private const int GwlExStyle = -20;
        private const int WsExTransparent = 0x20;
        private const int WmCancelMode = 0x001F;
        private const int WmSysCommand = 0x0112;
        private const int ScSize = 0xF000;
        private const int ScMove = 0xF010;

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW", SetLastError = true)]
        private static extern int GetExtendedWindowStyle(IntPtr window, int index);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
        private static extern int SetExtendedWindowStyle(IntPtr window, int index, int style);

        private string? windowLockShortcut;
        private readonly Dictionary<IntPtr, uint> lockedBrowserInputWindows = new();
        private DispatcherTimer? browserInputLockTimer;
        internal bool IsWindowLocked { get; private set; }

        internal void ApplySavedWindowLockHotkey(string shortcut) => appSettings.WindowLockHotkey = shortcut;

        internal void SetWindowLockShortcut(string? shortcut)
        {
            windowLockShortcut = shortcut;
            UpdateWindowLockAppearance();
        }

        internal void ToggleWindowLock()
        {
            bool locked = !IsWindowLocked;
            var handle = new WindowInteropHelper(this).EnsureHandle();
            // AllowsTransparency gives the window WS_EX_LAYERED, so Windows forwards mouse input across processes.
            SetMousePassThrough(handle, locked);

            IsWindowLocked = locked;
            BrowserHost.IsHitTestVisible = !locked;
            BrowserHost.IsEnabled = !locked;
            if (locked)
            {
                isResizing = false;
                tabDragCandidate = null;
                ZoomPopup.IsOpen = false;
                OpacityPopup.IsOpen = false;
                SendMessage(handle, WmCancelMode, IntPtr.Zero, IntPtr.Zero);
                Mouse.Capture(null);
                WindowZOrder.DismissOwnedBrowserPopups(handle);
                RefreshBrowserInputWindowLock();
                browserInputLockTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(150), DispatcherPriority.Background,
                    (_, _) => RefreshBrowserInputWindowLock(), Dispatcher);
                browserInputLockTimer.Start();
            }
            else
            {
                RestoreBrowserInputWindowStyles();
            }
            UpdateWindowLockAppearance();
        }

        private static bool SetMousePassThrough(IntPtr hwnd, bool enabled)
        {
            int style = GetExtendedWindowStyle(hwnd, GwlExStyle);
            int error = Marshal.GetLastWin32Error();
            if (style == 0 && error != 0) throw new Win32Exception(error);

            int updatedStyle = enabled ? style | WsExTransparent : style & ~WsExTransparent;
            if (updatedStyle == style) return false;
            int previousStyle = SetExtendedWindowStyle(hwnd, GwlExStyle, updatedStyle);
            error = Marshal.GetLastWin32Error();
            if (previousStyle == 0 && error != 0) throw new Win32Exception(error);
            return true;
        }

        private void RefreshBrowserInputWindowLock()
        {
            if (!IsWindowLocked || !IsVisible || webView?.IsVisible != true
                || webView.CoreWebView2 is not { } core || PresentationSource.FromVisual(webView) == null) return;

            try
            {
                var origin = webView.PointToScreen(new Point(0, 0));
                var end = webView.PointToScreen(new Point(webView.ActualWidth, webView.ActualHeight));
                uint browserPid = core.BrowserProcessId;
                IntPtr hwnd = WindowZOrder.FindBrowserInputSurface(browserPid, new Rect(origin, end));
                if (hwnd != IntPtr.Zero && SetMousePassThrough(hwnd, true))
                    lockedBrowserInputWindows[hwnd] = browserPid;
            }
            catch (Exception ex) when (ex is COMException or InvalidOperationException or Win32Exception)
            {
                System.Diagnostics.Debug.WriteLine($"Updating browser input lock failed: {ex.Message}");
            }
        }

        private void RestoreBrowserInputWindowStyles()
        {
            browserInputLockTimer?.Stop();
            foreach (var (hwnd, processId) in lockedBrowserInputWindows)
            {
                if (!WindowZOrder.IsBrowserWindow(hwnd, processId)) continue;
                try { SetMousePassThrough(hwnd, false); }
                catch (Win32Exception ex) { (Application.Current as App)?.WriteDiagnostic("Restoring browser input failed", ex); }
            }
            lockedBrowserInputWindows.Clear();
        }

        private void UpdateWindowLockAppearance()
        {
            LockModeIcon.Data = Geometry.Parse(IsWindowLocked
                ? "M 3,7 H 13 V 14 H 3 Z M 5,7 V 5 A 3,3 0 0 1 11,5 V 7"
                : "M 3,7 H 13 V 14 H 3 Z M 5,7 V 5 A 3,3 0 0 1 11,5");
            LockModeButton.Foreground = IsWindowLocked ? Brushes.DodgerBlue : CloseButton.Foreground;
            LockModeButton.ToolTip = IsWindowLocked
                ? $"窗口已锁定 · {windowLockShortcut ?? "从托盘菜单解除"}"
                : $"锁定窗口并让鼠标穿透{(windowLockShortcut == null ? "" : $" ({windowLockShortcut})")}";
        }

        private void LockModeButton_Click(object sender, RoutedEventArgs e) =>
            (Application.Current as App)?.ToggleWindowLock();
    }
}
