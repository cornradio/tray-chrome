#nullable enable
using System;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace TrayChrome
{
    public partial class App
    {
        private GlobalHotKeyManager? windowLockHotkeyManager;
        private string? windowLockShortcut;
        private string? windowLockHotkeyPreference;

        private void InitializeWindowLockHotkey()
        {
            if (mainWindow == null || windowLockHotkeyManager != null || hotKeysSuspended) return;
            ReloadWindowLockHotkey(windowLockHotkeyPreference ?? appSettings.WindowLockHotkey);
        }

        internal void ReloadWindowLockHotkey(string? preference)
        {
            if (mainWindow == null || hotKeysSuspended) return;
            try
            {
                string shortcut = string.IsNullOrWhiteSpace(preference)
                    ? string.Empty : GlobalHotKeyManager.ParseHotkey(preference, out _, out _);
                if (windowLockHotkeyPreference == shortcut && windowLockHotkeyManager != null) return;
                windowLockHotkeyPreference = shortcut;
                if (TrySetWindowLockShortcut(shortcut)) return;

                if (shortcut == AppSettings.DefaultWindowLockHotkey)
                {
                    if (TrySetWindowLockShortcut("Ctrl + Alt + Shift + L")) return;
                    for (int number = 1; number <= 9; number++)
                        if (TrySetWindowLockShortcut($"Ctrl + Alt + Shift + {number}")) return;
                }
            }
            catch (Exception ex) when (ex is Win32Exception or ArgumentException)
            {
                WriteDiagnostic("Register window lock hotkey failed", ex);
            }
            ReleaseWindowLockHotkey();
            UpdateWindowLockShortcutDisplay();
        }

        internal bool TryApplyWindowLockHotkey(string shortcut)
        {
            if (hotKeysSuspended || !TrySetWindowLockShortcut(shortcut)) return false;
            windowLockHotkeyPreference = shortcut;
            return true;
        }

        private bool TrySetWindowLockShortcut(string shortcut)
        {
            if (mainWindow == null) return false;
            if (shortcut.Length == 0)
            {
                ReleaseWindowLockHotkey();
                UpdateWindowLockShortcutDisplay();
                return true;
            }
            if (shortcut == windowLockShortcut) return true;

            GlobalHotKeyManager.ParseHotkey(shortcut, out uint modifiers, out uint key);
            // Keep the current binding until Windows accepts the replacement.
            int id = windowLockHotkeyManager?.HotKeyId == 9001 ? 9002 : 9001;
            var manager = new GlobalHotKeyManager(mainWindow, id);
            if (!manager.RegisterHotKey(modifiers, key, ToggleWindowLock))
            {
                manager.Dispose();
                return false;
            }
            ReleaseWindowLockHotkey();
            windowLockHotkeyManager = manager;
            windowLockShortcut = shortcut;
            UpdateWindowLockShortcutDisplay();
            return true;
        }

        internal bool MatchesShowHideHotkey(AppSettings settings, string shortcut)
        {
            if (shortcut.Length == 0) return false;
            if (instanceHotkey != null) return shortcut == instanceHotkey;
            if (!settings.EnableGlobalHotKey) return false;
            GlobalHotKeyManager.ParseHotkey(shortcut, out uint modifiers, out uint key);
            return settings.HotKeyModifiers == modifiers && settings.HotKeyVirtualKey == key;
        }

        private void UpdateWindowLockShortcutDisplay()
        {
            mainWindow?.SetWindowLockShortcut(windowLockShortcut);
            UpdateWindowLockMenu();
        }

        private bool RegisterShowHideHotkey(GlobalHotKeyManager manager, uint modifiers, uint key)
        {
            if (windowLockShortcut != null)
            {
                GlobalHotKeyManager.ParseHotkey(windowLockShortcut, out uint lockModifiers, out uint lockKey);
                if (lockModifiers == modifiers && lockKey == key) ReleaseWindowLockHotkey();
            }
            try { return manager.RegisterHotKey(modifiers, key, ToggleMainWindow); }
            finally { InitializeWindowLockHotkey(); }
        }

        private void ReleaseWindowLockHotkey()
        {
            windowLockHotkeyManager?.Dispose();
            windowLockHotkeyManager = null;
            windowLockShortcut = null;
        }

        internal void ToggleWindowLock()
        {
            try { mainWindow?.ToggleWindowLock(); }
            catch (Win32Exception ex)
            {
                WriteDiagnostic("Changing window lock failed", ex);
                ShowTrayNotification("锁定模式切换失败", ex.Message);
            }
            UpdateWindowLockMenu();
        }

        private void WindowLockMenuItem_Click(object sender, RoutedEventArgs e) => ToggleWindowLock();

        private void UpdateWindowLockMenu()
        {
            var menu = trayIcon?.ContextMenu?.Items.OfType<MenuItem>()
                .FirstOrDefault(item => item.Name == "WindowLockMenuItem");
            if (menu == null) return;
            menu.IsChecked = mainWindow?.IsWindowLocked == true;
            menu.InputGestureText = windowLockShortcut ?? string.Empty;
        }
    }
}
