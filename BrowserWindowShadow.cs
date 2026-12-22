using System;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using Forms = System.Windows.Forms;

namespace TrayChrome
{
    internal sealed class BrowserWindowShadow : Forms.NativeWindow, IDisposable
    {
        private const int ShadowInset = 15;
        private const int LayeredAlpha = 2;
        private const int MoveOnly = 0x0015; // NOSIZE | NOZORDER | NOACTIVATE
        private const int ExtendedStyle = -20;
        private const int MouseTransparent = 0x20;
        private const int HitTestMessage = 0x0084;
        private const int NonClientButtonDown = 0x00A1;

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        private static extern int GetWindowLong(IntPtr hwnd, int index);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
        private static extern int SetWindowLong(IntPtr hwnd, int index, int value);

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct DIBHeader
        {
            public int Size, Width, Height;
            public short Planes, BitCount;
            public int Compression, ImageSize, XPixelsPerMeter, YPixelsPerMeter, ColorsUsed, ColorsImportant;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Blend
        {
            public byte Operation, Flags, ConstantAlpha, AlphaFormat;
        }

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern IntPtr CreateCompatibleDC(IntPtr dc);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr dc);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern IntPtr CreateDIBSection(IntPtr dc, ref DIBHeader header, uint usage,
            out IntPtr bits, IntPtr section, uint offset);

        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr dc, IntPtr bitmap);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr bitmap);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UpdateLayeredWindow(IntPtr window, IntPtr destinationDC, ref Point position,
            ref Size size, IntPtr sourceDC, ref Point source, uint colorKey, ref Blend blend, int flags);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, int flags);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr window, int command);

        private IntPtr dc;
        private readonly BrowserWindowHost host;
        private IntPtr bitmap;
        private IntPtr originalBitmap;
        private Rectangle shape;
        private double corner;
        private byte opacity;
        private bool visible;

        internal BrowserWindowShadow(BrowserWindowHost host)
        {
            this.host = host;
            const int popupStyle = unchecked((int)0x80000000);
            const int layered = 0x00080000;
            const int toolWindow = 0x80;
            const int noActivate = 0x08000000;
            CreateHandle(new Forms.CreateParams
            {
                Parent = host.Handle,
                Style = popupStyle,
                ExStyle = layered | toolWindow | noActivate | (host.InputLocked ? MouseTransparent : 0)
            });
            dc = CreateCompatibleDC(IntPtr.Zero);
            if (dc == IntPtr.Zero)
            {
                var error = new Win32Exception();
                DestroyHandle();
                throw error;
            }
        }

        internal void SetInputLocked(bool locked)
        {
            int style = GetWindowLong(Handle, ExtendedStyle);
            SetWindowLong(Handle, ExtendedStyle, locked ? style | MouseTransparent : style & ~MouseTransparent);
        }

        protected override void WndProc(ref Forms.Message message)
        {
            if (message.Msg == HitTestMessage)
            {
                // Native child windows fill the client area. The shadow provides a resize hit area outside it.
                int edge = host.GetResizeEdge(message.LParam);
                message.Result = new IntPtr(edge == 0 ? -1 : edge);
                return;
            }
            if (message.Msg == NonClientButtonDown && !host.InputLocked && message.WParam.ToInt64() is >= 10 and <= 17)
            {
                message.Result = SendMessage(host.Handle, message.Msg, message.WParam, message.LParam);
                return;
            }
            base.WndProc(ref message);
        }

        internal void Follow(BrowserWindowHost host, double radius)
        {
            double scale = host.DeviceDpi / 96.0;
            int inset = (int)Math.Round(ShadowInset * scale);
            var content = new Rectangle(inset, inset, host.Width, host.Height);
            double rounded = Math.Min(radius * scale, Math.Min(content.Width, content.Height) / 2.0);
            var destination = new Point(host.Left - inset, host.Top - inset);
            byte alpha = (byte)Math.Round(host.WindowOpacity * byte.MaxValue);
            bool rebuild = bitmap == IntPtr.Zero || shape != content || corner != rounded;
            if (rebuild)
            {
                RenderSilhouette(content, rounded);
                shape = content;
                corner = rounded;
            }

            if (rebuild || alpha != opacity)
            {
                var size = new Size(content.Width + inset * 2, content.Height + inset * 2);
                var source = Point.Empty;
                var blend = new Blend { ConstantAlpha = alpha, AlphaFormat = 1 };
                if (!UpdateLayeredWindow(Handle, IntPtr.Zero, ref destination,
                    ref size, dc, ref source, 0, ref blend, LayeredAlpha))
                    throw new Win32Exception();
                opacity = alpha;
            }
            else
            {
                SetWindowPos(Handle, IntPtr.Zero, destination.X, destination.Y, 0, 0, MoveOnly);
            }

            if (visible) return;
            ShowWindow(Handle, 4); // SW_SHOWNOACTIVATE
            visible = true;
        }

        private void RenderSilhouette(Rectangle content, double radius)
        {
            int inset = content.X;
            int width = content.Width + inset * 2;
            int height = content.Height + inset * 2;
            var header = new DIBHeader
            {
                Size = Marshal.SizeOf<DIBHeader>(),
                Width = width,
                Height = -height,
                Planes = 1,
                BitCount = 32
            };
            IntPtr next = CreateDIBSection(dc, ref header, 0, out IntPtr pixels, IntPtr.Zero, 0);
            if (next == IntPtr.Zero) throw new Win32Exception();

            var row = new int[width];
            double halfWidth = content.Width / 2.0;
            double halfHeight = content.Height / 2.0;
            double blur = Math.Max(1, inset / 3.0);
            for (int y = 0; y < height; y++)
            {
                Array.Clear(row);
                double dy = Math.Abs(y + 0.5 - inset - halfHeight) - (halfHeight - radius);
                int middleStart = inset + (int)Math.Ceiling(radius);
                for (int x = 0; x < width; x++)
                {
                    if (dy <= 0 && x == middleStart) x = width - middleStart;
                    if (x >= width) break;
                    double dx = Math.Abs(x + 0.5 - inset - halfWidth) - (halfWidth - radius);
                    if (dx <= 0 && dy <= 0) continue;
                    double horizontal = Math.Max(dx, 0);
                    double vertical = Math.Max(dy, 0);
                    double distance = Math.Sqrt(horizontal * horizontal + vertical * vertical) - radius;
                    if (distance >= 0)
                    {
                        int alpha = (int)Math.Round(77 * Math.Exp(-0.5 * distance * distance / (blur * blur)));
                        row[x] = alpha << 24;
                    }
                }
                Marshal.Copy(row, 0, pixels + y * width * 4, width);
            }

            IntPtr previous = SelectObject(dc, next);
            if (previous == IntPtr.Zero || previous == new IntPtr(-1))
            {
                DeleteObject(next);
                throw new Win32Exception();
            }
            if (bitmap == IntPtr.Zero) originalBitmap = previous;
            else DeleteObject(bitmap);
            bitmap = next;
        }

        internal void Hide()
        {
            if (!visible) return;
            ShowWindow(Handle, 0);
            visible = false;
        }

        public void Dispose()
        {
            if (Handle != IntPtr.Zero) DestroyHandle();
            if (bitmap != IntPtr.Zero)
            {
                SelectObject(dc, originalBitmap);
                DeleteObject(bitmap);
                bitmap = IntPtr.Zero;
            }
            if (dc != IntPtr.Zero)
            {
                DeleteDC(dc);
                dc = IntPtr.Zero;
            }
        }
    }
}
