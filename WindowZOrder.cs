#nullable enable
using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;

namespace TrayChrome
{
    internal static class WindowZOrder
    {
        private const uint GW_HWNDPREV = 3;
        private const uint GW_OWNER = 4;
        private const int GWL_STYLE = -16;
        private const int GWL_EXSTYLE = -20;
        private const long WS_POPUP = 0x80000000;
        private const long WS_EX_TRANSPARENT = 0x20;
        private const long WS_EX_TOOLWINDOW = 0x80;
        private const long WS_EX_LAYERED = 0x80000;
        private const long WS_EX_NOACTIVATE = 0x08000000;
        private const uint LWA_ALPHA = 0x2;
        private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
        private const int DWMWA_CLOAKED = 14;
        private const uint WM_CLOSE = 0x0010;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left, Top, Right, Bottom;
        }

        private delegate bool EnumWindowCallback(IntPtr hwnd, IntPtr parameter);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowCallback callback, IntPtr parameter);

        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool GetLayeredWindowAttributes(IntPtr hwnd, out uint colorKey, out byte alpha, out uint flags);

        [DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
        private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int index);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder className, int maxCount);

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hWnd, int attribute, out RECT value, int size);

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hWnd, int attribute, out int value, int size);

        // 判断窗口是否被其他程序的可见窗口遮挡（自身进程的设置窗口、菜单等不算）
        public static bool IsCoveredByOtherWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return false;
            if (GetForegroundWindow() == hwnd) return false;
            if (!TryGetBounds(hwnd, out RECT self)) return false;

            uint selfProcess = (uint)Environment.ProcessId;
            for (IntPtr other = GetWindow(hwnd, GW_HWNDPREV); other != IntPtr.Zero; other = GetWindow(other, GW_HWNDPREV))
            {
                if (!IsWindowVisible(other) || IsIconic(other)) continue;
                GetWindowThreadProcessId(other, out uint processId);
                if (processId == selfProcess) continue;
                if (IsIgnored(other)) continue;
                if (!TryGetBounds(other, out RECT rect)) continue;
                if (rect.Left < self.Right && rect.Right > self.Left && rect.Top < self.Bottom && rect.Bottom > self.Top)
                    return true;
            }
            return false;
        }

        internal static void DismissOwnedBrowserPopups(IntPtr owner)
        {
            // WebView2 dropdowns and context menus use separate HWNDs that can still receive mouse input.
            EnumWindows((hwnd, _) =>
            {
                if (GetWindow(hwnd, GW_OWNER) != owner || !IsWindowVisible(hwnd)) return true;
                GetWindowThreadProcessId(hwnd, out uint processId);
                if (processId == (uint)Environment.ProcessId
                    && (GetWindowLongPtr(hwnd, GWL_STYLE).ToInt64() & WS_POPUP) != 0
                    && GetClass(hwnd).StartsWith("Chrome_WidgetWin_", StringComparison.Ordinal))
                    PostMessage(hwnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                return true;
            }, IntPtr.Zero);
        }

        internal static IntPtr FindBrowserInputSurface(uint browserProcessId, Rect viewport)
        {
            IntPtr match = IntPtr.Zero;
            // The fully transparent WebView2 input surface is independent of the WPF HWND.
            EnumWindows((hwnd, parameter) =>
            {
                if (!IsWindowVisible(hwnd) || !GetWindowRect(hwnd, out var bounds)
                    || Math.Abs(bounds.Left - viewport.Left) > 2 || Math.Abs(bounds.Top - viewport.Top) > 2
                    || Math.Abs(bounds.Right - viewport.Right) > 2 || Math.Abs(bounds.Bottom - viewport.Bottom) > 2
                    || !IsBrowserWindow(hwnd, browserProcessId)) return true;

                const long expectedStyle = WS_EX_TOOLWINDOW | WS_EX_LAYERED | WS_EX_NOACTIVATE;
                if ((GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64() & expectedStyle) != expectedStyle
                    || !GetLayeredWindowAttributes(hwnd, out _, out byte alpha, out uint flags)
                    || alpha != 0 || (flags & LWA_ALPHA) == 0) return true;

                // Shared browser processes can host overlapping views. Only modify an unambiguous match.
                if (match != IntPtr.Zero)
                {
                    match = IntPtr.Zero;
                    return false;
                }
                match = hwnd;
                return true;
            }, IntPtr.Zero);
            return match;
        }

        internal static bool IsBrowserWindow(IntPtr hwnd, uint browserProcessId) =>
            GetWindowThreadProcessId(hwnd, out uint processId) != 0 && processId == browserProcessId
            && GetClass(hwnd).StartsWith("Chrome_WidgetWin_", StringComparison.Ordinal);

        private static bool IsIgnored(IntPtr hwnd)
        {
            long exStyle = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
            if ((exStyle & (WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE)) != 0) return true;
            if (DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return true;

            string className = GetClass(hwnd);
            return className is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Progman" or "WorkerW";
        }

        private static bool TryGetBounds(IntPtr hwnd, out RECT rect)
        {
            // 扩展边框范围不含 Win10/11 窗口四周不可见的调整大小边框，避免把相邻窗口误判为遮挡
            if (DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out rect, Marshal.SizeOf<RECT>()) != 0
                && !GetWindowRect(hwnd, out rect))
                return false;
            return rect.Right > rect.Left && rect.Bottom > rect.Top;
        }

        private static string GetClass(IntPtr hwnd)
        {
            var builder = new StringBuilder(256);
            GetClassName(hwnd, builder, builder.Capacity);
            return builder.ToString();
        }
    }
}
