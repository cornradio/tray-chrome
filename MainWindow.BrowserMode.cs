using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

namespace TrayChrome
{
    public partial class MainWindow
    {
        internal bool IsMobileMode => isMobileUA;
        internal bool IsTouchMode => isTouchModeEnabled;

        private static async Task ApplyTabBrowserModeAsync(BrowserTab tab, bool mobile)
        {
            var core = tab.View.CoreWebView2;
            var settings = core.Settings;
            tab.DesktopUserAgent ??= settings.UserAgent;

            if (mobile)
            {
                // Follow the WebView size. Mobile emulation uses its own page zoom.
                await core.CallDevToolsProtocolMethodAsync("Emulation.setDeviceMetricsOverride",
                    """{"width":0,"height":0,"deviceScaleFactor":0,"mobile":true}""");
            }
            else
            {
                await core.CallDevToolsProtocolMethodAsync("Emulation.clearDeviceMetricsOverride", "{}");
            }

            string userAgent = mobile ? MobileUA : tab.DesktopUserAgent;
            if (settings.UserAgent != userAgent) settings.UserAgent = userAgent;
            await ApplyMobilePageZoomAsync(tab, mobile);
        }

        private static async Task ApplyTabTouchModeAsync(BrowserTab tab, bool enabled)
        {
            var core = tab.View.CoreWebView2;
            if (enabled)
            {
                await core.CallDevToolsProtocolMethodAsync("Emulation.setTouchEmulationEnabled",
                    """{"enabled":true,"maxTouchPoints":1}""");
                await core.CallDevToolsProtocolMethodAsync("Emulation.setEmitTouchEventsForMouse",
                    """{"enabled":true,"configuration":"mobile"}""");
            }
            else
            {
                await core.CallDevToolsProtocolMethodAsync("Emulation.setEmitTouchEventsForMouse",
                    """{"enabled":false}""");
                await core.CallDevToolsProtocolMethodAsync("Emulation.setTouchEmulationEnabled",
                    """{"enabled":false}""");
            }
        }

        private async Task SetTouchModeAsync(bool enabled)
        {
            await browserInputLock.WaitAsync();
            try
            {
                if (enabled == isTouchModeEnabled) return;

                var updatedTabs = new List<BrowserTab>();
                try
                {
                    foreach (var tab in tabs.Where(tab => tab.View.CoreWebView2 != null).ToArray())
                    {
                        updatedTabs.Add(tab);
                        await ApplyTabTouchModeAsync(tab, enabled);
                    }
                }
                catch
                {
                    foreach (var tab in updatedTabs)
                    {
                        try { await ApplyTabTouchModeAsync(tab, isTouchModeEnabled); }
                        catch (Exception ex) { (Application.Current as App)?.WriteDiagnostic("Restoring touch mode failed", ex); }
                    }
                    throw;
                }

                isTouchModeEnabled = enabled;
                UpdateToolbarIcons();
            }
            finally
            {
                browserInputLock.Release();
            }
        }

        private async Task SetBrowserModeAsync(bool mobile)
        {
            await browserInputLock.WaitAsync();
            try
            {
                if (mobile == isMobileUA) return;

                var updatedTabs = new List<BrowserTab>();
                try
                {
                    foreach (var tab in tabs.Where(tab => tab.View.CoreWebView2 != null).ToArray())
                    {
                        updatedTabs.Add(tab);
                        await ApplyTabBrowserModeAsync(tab, mobile);
                    }
                }
                catch
                {
                    foreach (var tab in updatedTabs)
                    {
                        try { await ApplyTabBrowserModeAsync(tab, isMobileUA); }
                        catch (Exception ex) { (Application.Current as App)?.WriteDiagnostic("Restoring browser mode failed", ex); }
                    }
                    throw;
                }

                isMobileUA = mobile;
                UpdateToolbarIcons();
                if (activeTab?.HasContent == true || activeTab?.IsLoading == true)
                    webView.CoreWebView2.Reload();
            }
            finally
            {
                browserInputLock.Release();
            }
        }
    }
}
