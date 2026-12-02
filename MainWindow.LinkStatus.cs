using System.Windows;
using Microsoft.Web.WebView2.Wpf;

namespace TrayChrome
{
    public partial class MainWindow
    {
        private void TrackBrowserLinkStatus(WebView2CompositionControl view)
        {
            var core = view.CoreWebView2;
            core.Settings.IsStatusBarEnabled = false;
            core.StatusBarTextChanged += (_, _) =>
            {
                if (view == webView && view.IsVisible)
                    UpdateBrowserLinkStatus(core.StatusBarText);
            };

            void ClearIfActive()
            {
                if (view == webView) UpdateBrowserLinkStatus(string.Empty);
            }

            core.NavigationStarting += (_, _) => ClearIfActive();
            view.MouseLeave += (_, _) => ClearIfActive();
            view.IsVisibleChanged += (_, _) =>
            {
                if (!view.IsVisible) ClearIfActive();
            };
        }

        private void UpdateBrowserLinkStatus(string text)
        {
            BrowserLinkStatusText.Text = text;
            BrowserLinkStatus.Visibility = string.IsNullOrWhiteSpace(text)
                ? Visibility.Collapsed : Visibility.Visible;
        }
    }
}
