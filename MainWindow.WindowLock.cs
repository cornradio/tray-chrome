#nullable enable
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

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
            int style = GetExtendedWindowStyle(handle, GwlExStyle);
            int error = Marshal.GetLastWin32Error();
            if (style == 0 && error != 0) throw new Win32Exception(error);

            // AllowsTransparency gives the window WS_EX_LAYERED, so Windows forwards mouse input across processes.
            int updatedStyle = locked ? style | WsExTransparent : style & ~WsExTransparent;
            if (updatedStyle != style)
            {
                int previousStyle = SetExtendedWindowStyle(handle, GwlExStyle, updatedStyle);
                error = Marshal.GetLastWin32Error();
                if (previousStyle == 0 && error != 0) throw new Win32Exception(error);
            }

            IsWindowLocked = locked;
            if (locked)
            {
                isResizing = false;
                tabDragCandidate = null;
                ZoomPopup.IsOpen = false;
                OpacityPopup.IsOpen = false;
                SendMessage(handle, WmCancelMode, IntPtr.Zero, IntPtr.Zero);
                Mouse.Capture(null);
            }
            UpdateWindowLockAppearance();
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
