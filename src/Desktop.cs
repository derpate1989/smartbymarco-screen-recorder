using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace SmartByMarco
{
    static class Native
    {
        internal const int Layered = 0x80000, Transparent = 0x20, ToolWindow = 0x80, NoActivate = 0x08000000;
        internal const int Copy = 0x00CC0020;

        [StructLayout(LayoutKind.Sequential)] internal struct PointI { internal int X, Y; }
        [StructLayout(LayoutKind.Sequential)] internal struct SizeI { internal int Width, Height; }
        [StructLayout(LayoutKind.Sequential)] internal struct CursorInfo
        {
            internal int Size, Flags;
            internal IntPtr Cursor;
            internal PointI Position;
        }
        [StructLayout(LayoutKind.Sequential)] internal struct IconInfo
        {
            internal int IsIcon, X, Y;
            internal IntPtr Mask, Color;
        }
        [StructLayout(LayoutKind.Sequential)] internal struct BitmapInfo
        {
            internal int Size, Width, Height;
            internal short Planes, Bits;
            internal int Compression, ImageSize, X, Y, Used, Important;
        }
        [StructLayout(LayoutKind.Sequential)] internal struct Blend
        {
            internal byte Operation, Flags, Alpha, Format;
        }

        [DllImport("user32.dll", SetLastError = true)] internal static extern bool SetWindowDisplayAffinity(IntPtr window, int affinity);
        [DllImport("user32.dll")] internal static extern IntPtr GetDC(IntPtr window);
        [DllImport("user32.dll")] internal static extern int ReleaseDC(IntPtr window, IntPtr dc);
        [DllImport("user32.dll")] internal static extern bool GetCursorInfo(ref CursorInfo info);
        [DllImport("user32.dll")] internal static extern bool GetIconInfo(IntPtr cursor, out IconInfo info);
        [DllImport("user32.dll")] internal static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr icon, int w, int h, int step, IntPtr brush, int flags);
        [DllImport("user32.dll", SetLastError = true)]
        internal static extern bool UpdateLayeredWindow(IntPtr window, IntPtr screen, ref PointI position, ref SizeI size,
            IntPtr dc, ref PointI source, int color, ref Blend blend, int flags);

        [DllImport("gdi32.dll")] internal static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] internal static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] internal static extern bool DeleteObject(IntPtr handle);
        [DllImport("gdi32.dll")] internal static extern IntPtr SelectObject(IntPtr dc, IntPtr handle);
        [DllImport("gdi32.dll")] internal static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfo info, int usage, out IntPtr pixels, IntPtr section, int offset);
        [DllImport("gdi32.dll", SetLastError = true)] internal static extern bool BitBlt(IntPtr target, int x, int y, int w, int h, IntPtr source, int sx, int sy, int op);
        [DllImport("gdi32.dll", SetLastError = true)] internal static extern bool StretchBlt(IntPtr target, int x, int y, int w, int h,
            IntPtr source, int sx, int sy, int sw, int sh, int op);
        [DllImport("gdi32.dll")] internal static extern int SetStretchBltMode(IntPtr dc, int mode);
        [DllImport("gdi32.dll")] internal static extern bool SetBrushOrgEx(IntPtr dc, int x, int y, IntPtr previous);
        [DllImport("gdi32.dll")] internal static extern bool GdiFlush();
        [DllImport("dwmapi.dll")] internal static extern int DwmFlush();
    }

    sealed class Surface : IDisposable
    {
        internal readonly Size Size;
        internal readonly IntPtr Dc, Pixels;
        readonly IntPtr bitmap, previous;

        internal Surface(Size size)
        {
            Size = size;
            var info = new Native.BitmapInfo { Size = 40, Width = size.Width, Height = -size.Height, Planes = 1, Bits = 32 };
            Dc = Native.CreateCompatibleDC(IntPtr.Zero);
            if (Dc == IntPtr.Zero) throw new Win32Exception();
            bitmap = Native.CreateDIBSection(Dc, ref info, 0, out Pixels, IntPtr.Zero, 0);
            if (bitmap == IntPtr.Zero)
            {
                Native.DeleteDC(Dc);
                throw new Win32Exception();
            }
            previous = Native.SelectObject(Dc, bitmap);
            Native.SetStretchBltMode(Dc, 4);
            Native.SetBrushOrgEx(Dc, 0, 0, IntPtr.Zero);
        }

        internal Bitmap ImageWithAlpha()
        {
            return new Bitmap(Size.Width, Size.Height, Size.Width * 4, PixelFormat.Format32bppPArgb, Pixels);
        }

        public void Dispose()
        {
            Native.SelectObject(Dc, previous);
            Native.DeleteObject(bitmap);
            Native.DeleteDC(Dc);
        }
    }

    static class MarkPainter
    {
        internal static void Draw(Graphics g, CapturePlan plan, Rectangle destination, float opacity)
        {
            if (plan.Mark == null) return;
            Rectangle position = plan.MarkBounds(destination.Size);
            position.Offset(destination.Location);
            using (var attributes = new ImageAttributes())
            {
                attributes.SetColorMatrix(new ColorMatrix { Matrix33 = opacity });
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(plan.Mark, position, 0, 0, plan.Mark.Width, plan.Mark.Height, GraphicsUnit.Pixel, attributes);
            }
        }
    }

    sealed class DesktopFrames : IDisposable
    {
        readonly CapturePlan plan;
        readonly IntPtr desktop;
        readonly Surface source, output;
        readonly Graphics markGraphics;
        readonly Bitmap markImage;
        readonly Rectangle markBounds;
        IntPtr lastCursor;
        int hotX, hotY;

        internal DesktopFrames(CapturePlan plan)
        {
            this.plan = plan;
            desktop = Native.GetDC(IntPtr.Zero);
            if (desktop == IntPtr.Zero) throw new Win32Exception();
            try
            {
                source = new Surface(plan.Source.Size);
                output = plan.Source.Size == plan.Output ? source : new Surface(plan.Output);
                if (plan.Mark != null)
                {
                    markBounds = plan.MarkBounds(plan.Output);
                    markImage = new Bitmap(markBounds.Width, markBounds.Height, PixelFormat.Format32bppPArgb);
                    using (var graphics = Graphics.FromImage(markImage))
                    {
                        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        graphics.DrawImage(plan.Mark, new Rectangle(Point.Empty, markImage.Size));
                    }
                    markGraphics = Graphics.FromHdc(output.Dc);
                }
            }
            catch { Dispose(); throw; }
        }

        internal void Grab()
        {
            Rectangle r = plan.Source;
            // CAPTUREBLT may temporarily hide a software cursor on the live desktop.
            if (!Native.BitBlt(source.Dc, 0, 0, r.Width, r.Height, desktop, r.X, r.Y, Native.Copy))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            if (plan.Cursor) DrawCursor(r);
            if (output != source && !Native.StretchBlt(output.Dc, 0, 0, plan.Output.Width, plan.Output.Height,
                source.Dc, 0, 0, r.Width, r.Height, Native.Copy))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            if (markGraphics != null)
            {
                markGraphics.DrawImageUnscaled(markImage, markBounds.Location);
                markGraphics.Flush(FlushIntention.Sync);
            }
            Native.GdiFlush();
        }

        void DrawCursor(Rectangle r)
        {
            var info = new Native.CursorInfo { Size = Marshal.SizeOf(typeof(Native.CursorInfo)) };
            if (!Native.GetCursorInfo(ref info) || info.Flags != 1) return;
            Native.IconInfo icon;
            if (lastCursor != info.Cursor && Native.GetIconInfo(info.Cursor, out icon))
            {
                lastCursor = info.Cursor;
                hotX = icon.X;
                hotY = icon.Y;
                if (icon.Color != IntPtr.Zero) Native.DeleteObject(icon.Color);
                if (icon.Mask != IntPtr.Zero) Native.DeleteObject(icon.Mask);
            }
            Native.DrawIconEx(source.Dc, info.Position.X - r.X - hotX, info.Position.Y - r.Y - hotY,
                info.Cursor, 0, 0, 0, IntPtr.Zero, 3);
        }

        internal void CopyNv12(IntPtr destination)
        {
            int width = output.Size.Width, height = output.Size.Height;
            int blocks = Math.Min(8, Math.Min(Environment.ProcessorCount, height / 2));
            if (blocks <= 1 || width * height < 400000)
                Convert(output.Pixels, destination, width, height, 0, height / 2);
            else
                Parallel.For(0, blocks, i => Convert(output.Pixels, destination, width, height,
                    (height / 2) * i / blocks, (height / 2) * (i + 1) / blocks));
        }

        // Top-down BGRA into limited-range BT.709 NV12, with 2x2 chroma sampling.
        static unsafe void Convert(IntPtr pixels, IntPtr destination, int w, int h, int firstPair, int endPair)
        {
            byte* yPlane = (byte*)destination;
            byte* uvPlane = yPlane + w * h;
            for (int pair = firstPair; pair < endPair; pair++)
            {
                byte* a = (byte*)pixels + pair * w * 8;
                byte* b = a + w * 4;
                byte* y0 = yPlane + pair * w * 2;
                byte* y1 = y0 + w;
                byte* uv = uvPlane + pair * w;
                for (int x = 0; x < w; x += 2, a += 8, b += 8)
                {
                    y0[x] = Luma(a);
                    y0[x + 1] = Luma(a + 4);
                    y1[x] = Luma(b);
                    y1[x + 1] = Luma(b + 4);
                    int blue = a[0] + a[4] + b[0] + b[4];
                    int green = a[1] + a[5] + b[1] + b[5];
                    int red = a[2] + a[6] + b[2] + b[6];
                    uv[x] = (byte)((450 * blue - 347 * green - 103 * red + 2048 >> 12) + 128);
                    uv[x + 1] = (byte)((450 * red - 409 * green - 41 * blue + 2048 >> 12) + 128);
                }
            }
        }

        static unsafe byte Luma(byte* p) { return (byte)((63 * p[2] + 629 * p[1] + 188 * p[0] + 512 >> 10) + 16); }

        public void Dispose()
        {
            if (markGraphics != null) markGraphics.Dispose();
            if (markImage != null) markImage.Dispose();
            if (output != null && output != source) output.Dispose();
            if (source != null) source.Dispose();
            Native.ReleaseDC(IntPtr.Zero, desktop);
        }
    }
}
