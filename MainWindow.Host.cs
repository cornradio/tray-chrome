#nullable enable
using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using Forms = System.Windows.Forms;

namespace TrayChrome
{
    public partial class MainWindow
    {
        private readonly BrowserWindowHost host;
        private bool closingFromApp;
        private bool hostClosed;
        private bool hasNativeLeft;
        private bool hasNativeTop;
        private System.Drawing.Icon? hostIcon;

        private static readonly DependencyProperty AnimatedTopProperty = DependencyProperty.Register(
            "AnimatedTop", typeof(double), typeof(MainWindow),
            new PropertyMetadata(double.NaN, (owner, args) =>
            {
                if (double.IsFinite((double)args.NewValue))
                    ((MainWindow)owner).Top = (double)args.NewValue;
            }));

        internal IntPtr Handle => host.Handle;
        public new bool IsVisible => host.Visible;
        public WindowState WindowState
        {
            get => (WindowState)(int)host.WindowState;
            set => host.WindowState = (Forms.FormWindowState)(int)value;
        }

        private double DpiScale => host.DeviceDpi / 96.0;
        private int ToPixels(double value) => (int)Math.Round(value * DpiScale);

        private bool Topmost
        {
            set => host.TopMost = value;
        }

        internal double HostOpacity
        {
            get => host.WindowOpacity;
            private set
            {
                host.SetOpacity(value);
                BrowserLinkStatusSurface.Opacity = value;
            }
        }

        private double Left
        {
            get => hasNativeLeft ? host.Left / DpiScale : double.NaN;
            set
            {
                hasNativeLeft = double.IsFinite(value);
                if (hasNativeLeft) host.Left = ToPixels(value);
            }
        }

        private double Top
        {
            get => hasNativeTop ? host.Top / DpiScale : double.NaN;
            set
            {
                hasNativeTop = double.IsFinite(value);
                if (hasNativeTop) host.Top = ToPixels(value);
            }
        }

        private new double Width
        {
            get => host.Width / DpiScale;
            set => host.Width = ToPixels(value);
        }

        private new double Height
        {
            get => host.Height / DpiScale;
            set => host.Height = ToPixels(value);
        }

        private Rect RestoreBounds
        {
            get
            {
                var bounds = host.RestoreBounds;
                return new Rect(bounds.Left / DpiScale, bounds.Top / DpiScale,
                    bounds.Width / DpiScale, bounds.Height / DpiScale);
            }
        }

        public void Show() => host.Show();
        public void Hide() => host.Hide();
        public void Activate() => host.Activate();

        internal void CloseHost()
        {
            if (hostClosed || host.IsDisposed || host.Disposing) return;
            closingFromApp = true;
            host.Close();
        }

        internal void OwnDialog(Window dialog) => new WindowInteropHelper(dialog).Owner = Handle;

        internal void SetHostIcon(System.Drawing.Icon icon)
        {
            var previous = hostIcon;
            hostIcon = (System.Drawing.Icon)icon.Clone();
            host.Icon = hostIcon;
            previous?.Dispose();
        }

        private void StopPositionAnimation() => BeginAnimation(AnimatedTopProperty, null);

        private void DragMove()
        {
            ReleaseCapture();
            SendMessage(Handle, WM_NCLBUTTONDOWN, new IntPtr(HTCAPTION), IntPtr.Zero);
        }

        private Rect GetCurrentScreenWorkingAreaInWpfUnits()
        {
            var area = hasNativeLeft && hasNativeTop
                ? Forms.Screen.FromHandle(Handle).WorkingArea
                : Forms.Screen.FromPoint(Forms.Cursor.Position).WorkingArea;
            return new Rect(area.Left / DpiScale, area.Top / DpiScale, area.Width / DpiScale, area.Height / DpiScale);
        }
    }
}
