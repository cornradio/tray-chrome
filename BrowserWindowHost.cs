using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Controls;
using Forms = System.Windows.Forms;
using System.Windows.Forms.Integration;

namespace TrayChrome
{
    internal sealed class BrowserWindowHost : Forms.Form
    {
        private const int HitTestMessage = 0x0084;
        private const int CalculateClientAreaMessage = 0x0083;
        private const int PaintFrameMessage = 0x0085;
        private const int ActivateFrameMessage = 0x0086;
        private const int SystemCommandMessage = 0x0112;
        private const int SizingFrameStyle = 0x00040000;
        private const int MoveCommand = 0xF010;
        private const int SizeCommand = 0xF000;
        private const int ResizeMargin = 10;
        private const int LayeredStyle = 0x00080000;
        private const int TransparentStyle = 0x20;
        private const uint UseConstantAlpha = 2;

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint colorKey, byte alpha, uint flags);

        private double cornerRadius = 8;
        private bool inputLocked;
        private double windowOpacity = 1;
        private BrowserWindowShadow shadow;
        private bool shadowUnavailable;
        private bool closing;

        internal BrowserWindowHost(UserControl content)
        {
            AutoScaleMode = Forms.AutoScaleMode.None;
            FormBorderStyle = Forms.FormBorderStyle.None;
            StartPosition = Forms.FormStartPosition.Manual;
            ShowInTaskbar = false;
            BackColor = Color.FromArgb(45, 45, 48);
            Text = "Tray Chrome";
            Controls.Add(new ElementHost { Dock = Forms.DockStyle.Fill, Child = content });
            UpdateDpiLayout();
            Move += (_, _) => UpdateShadow();
            VisibleChanged += (_, _) => UpdateShadow();
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal bool ShowWithoutActivationOnce { private get; set; }
        protected override bool ShowWithoutActivation => ShowWithoutActivationOnce;
        internal double WindowOpacity => windowOpacity;
        internal bool InputLocked => inputLocked;

        protected override Forms.CreateParams CreateParams
        {
            get
            {
                var parameters = base.CreateParams;
                parameters.Style |= SizingFrameStyle;
                // Keeping the redirected surface at 100% also keeps the native WebView child visible.
                parameters.ExStyle |= LayeredStyle;
                if (inputLocked) parameters.ExStyle |= TransparentStyle;
                return parameters;
            }
        }

        internal void SetCornerRadius(double value)
        {
            if (cornerRadius == value) return;
            cornerRadius = value;
            ApplyRegion();
            UpdateShadow();
        }

        internal void SetOpacity(double opacity)
        {
            if (windowOpacity == opacity) return;
            ApplyOpacity(opacity);
            windowOpacity = opacity;
            UpdateShadow();
        }

        internal void SetInputLocked(bool locked)
        {
            inputLocked = locked;
            UpdateStyles();
            ApplyOpacity(windowOpacity);
            shadow?.SetInputLocked(locked);
        }

        private void ApplyOpacity(double opacity)
        {
            byte alpha = (byte)Math.Round(opacity * byte.MaxValue);
            if (IsHandleCreated && !SetLayeredWindowAttributes(Handle, 0, alpha, UseConstantAlpha))
                throw new Win32Exception();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            UpdateDpiLayout();
            ApplyOpacity(windowOpacity);
        }

        protected override void OnDpiChanged(Forms.DpiChangedEventArgs e)
        {
            base.OnDpiChanged(e);
            UpdateDpiLayout();
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            ApplyRegion();
            UpdateShadow();
        }

        protected override void OnFormClosing(Forms.FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (e.Cancel) return;
            closing = true;
            shadow?.Dispose();
        }

        private void UpdateShadow()
        {
            if (closing || shadowUnavailable) return;
            if (!Visible || !IsHandleCreated || WindowState != Forms.FormWindowState.Normal || windowOpacity == 0)
            {
                shadow?.Hide();
                return;
            }

            try
            {
                shadow ??= new BrowserWindowShadow(this);
                shadow.Follow(this, cornerRadius);
            }
            catch (Exception ex) when (ex is Win32Exception or OutOfMemoryException)
            {
                shadow?.Dispose();
                shadow = null;
                shadowUnavailable = true;
                (System.Windows.Application.Current as App)?.WriteDiagnostic("Drawing the window shadow failed", ex);
            }
        }

        private void UpdateDpiLayout()
        {
            MinimumSize = new Size(Scale(200), Scale(150));
            ApplyRegion();
        }

        private int Scale(double value) => (int)Math.Round(value * DeviceDpi / 96.0);

        private void ApplyRegion()
        {
            if (!IsHandleCreated) return;
            var previous = Region;
            Region = CreateRoundedRegion();
            previous?.Dispose();
        }

        private Region CreateRoundedRegion()
        {
            int diameter = Math.Min(Scale(cornerRadius * 2), Math.Min(Width, Height));
            if (diameter <= 0 || WindowState != Forms.FormWindowState.Normal) return null;

            using var path = new GraphicsPath();
            path.AddArc(0, 0, diameter, diameter, 180, 90);
            path.AddArc(Width - diameter, 0, diameter, diameter, 270, 90);
            path.AddArc(Width - diameter, Height - diameter, diameter, diameter, 0, 90);
            path.AddArc(0, Height - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return new Region(path);
        }

        protected override void WndProc(ref Forms.Message message)
        {
            if (message.Msg is CalculateClientAreaMessage or PaintFrameMessage)
            {
                message.Result = IntPtr.Zero;
                return;
            }

            // Keep native activation and resizing while preventing Windows from repainting the frame.
            if (message.Msg == ActivateFrameMessage) message.LParam = new IntPtr(-1);

            if (inputLocked && message.Msg == SystemCommandMessage
                && (message.WParam.ToInt64() & 0xFFF0) is MoveCommand or SizeCommand)
            {
                message.Result = IntPtr.Zero;
                return;
            }

            base.WndProc(ref message);
            if (message.Msg == HitTestMessage)
            {
                int edge = GetResizeEdge(message.LParam);
                if (edge != 0) message.Result = new IntPtr(edge);
            }
        }

        internal int GetResizeEdge(IntPtr screenCoordinates)
        {
            if (inputLocked || WindowState != Forms.FormWindowState.Normal) return 0;
            long coordinates = screenCoordinates.ToInt64();
            var point = PointToClient(new Point(unchecked((short)coordinates), unchecked((short)(coordinates >> 16))));
            int margin = Scale(ResizeMargin);
            if (point.X < -margin || point.X >= ClientSize.Width + margin
                || point.Y < -margin || point.Y >= ClientSize.Height + margin) return 0;
            int corner = margin + Scale(16);
            bool left = point.X < margin;
            bool right = point.X >= ClientSize.Width - margin;
            bool top = point.Y < margin;
            bool bottom = point.Y >= ClientSize.Height - margin;
            if ((top && point.X < corner) || (left && point.Y < corner)) return 13;
            if ((top && point.X >= ClientSize.Width - corner) || (right && point.Y < corner)) return 14;
            if ((bottom && point.X < corner) || (left && point.Y >= ClientSize.Height - corner)) return 16;
            if ((bottom && point.X >= ClientSize.Width - corner) || (right && point.Y >= ClientSize.Height - corner)) return 17;
            if (top) return 12;
            if (bottom) return 15;
            if (left) return 10;
            if (right) return 11;
            return 0;
        }
    }
}
