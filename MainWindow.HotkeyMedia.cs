using System;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Web.WebView2.Core;

namespace TrayChrome
{
    public partial class MainWindow
    {
        private const string PauseMediaScript = """
            (() => {
                function pauseMedia(root) {
                    for (const media of root.querySelectorAll('video, audio')) {
                        if (!media.paused) HTMLMediaElement.prototype.pause.call(media);
                    }
                    for (const element of root.querySelectorAll('*')) {
                        if (element.shadowRoot) pauseMedia(element.shadowRoot);
                    }
                }
                pauseMedia(document);
            })();
            """;

        private bool mediaMutedForHotkeyHide;

        internal void ApplySavedHotkeyMediaPreferences(bool mute, bool pause)
        {
            appSettings.MuteMediaOnHotkeyHide = mute;
            appSettings.PauseMediaOnHotkeyHide = pause;
        }

        internal void HideFromHotkey()
        {
            bool mute = appSettings.MuteMediaOnHotkeyHide && !mediaMutedForHotkeyHide;
            bool pause = appSettings.PauseMediaOnHotkeyHide;
            if (mute || pause)
            {
                if (mute) mediaMutedForHotkeyHide = true;
                foreach (var tab in tabs)
                {
                    if (tab.View.CoreWebView2 is not { } core) continue;
                    if (mute) MuteTabForHotkeyHide(tab, core);
                    if (pause)
                    {
                        _ = PauseMediaAsync(core.ExecuteScriptAsync);
                        foreach (var frame in tab.Frames) _ = PauseMediaAsync(frame.ExecuteScriptAsync);
                        foreach (var frame in tab.NestedMediaFrames) _ = PauseMediaAsync(frame.ExecuteScriptAsync);
                    }
                }
            }

            HideWithAnimation();
        }

        private static void MuteTabForHotkeyHide(BrowserTab tab, CoreWebView2 core)
        {
            try
            {
                tab.MutedBeforeHotkeyHide ??= core.IsMuted;
                core.IsMuted = true;
            }
            catch (Exception ex)
            {
                (Application.Current as App)?.WriteDiagnostic("Muting tab on hotkey hide failed", ex);
            }
        }

        private void RestoreHotkeyMediaMute()
        {
            if (!mediaMutedForHotkeyHide) return;
            mediaMutedForHotkeyHide = false;

            foreach (var tab in tabs)
            {
                if (tab.MutedBeforeHotkeyHide is not bool wasMuted) continue;
                tab.MutedBeforeHotkeyHide = null;
                try
                {
                    if (tab.View.CoreWebView2 is { } core) core.IsMuted = wasMuted;
                }
                catch (Exception ex)
                {
                    (Application.Current as App)?.WriteDiagnostic("Restoring tab mute state failed", ex);
                }
            }
        }

        private static async Task PauseMediaAsync(Func<string, Task<string>> executeScript)
        {
            try { await executeScript(PauseMediaScript); }
            catch (Exception ex) { (Application.Current as App)?.WriteDiagnostic("Pausing media on hotkey hide failed", ex); }
        }

        private static void TrackNestedMediaFrames(BrowserTab tab, CoreWebView2Frame parent)
        {
            try
            {
                parent.FrameCreated += (_, args) =>
                {
                    var frame = args.Frame;
                    tab.NestedMediaFrames.Add(frame);
                    frame.Destroyed += (_, _) => tab.NestedMediaFrames.Remove(frame);
                    TrackNestedMediaFrames(tab, frame);
                };
            }
            catch (NotImplementedException)
            {
                // Older WebView2 runtimes only expose top-level iframes.
            }
        }
    }
}
