using System;
using System.ComponentModel;
using System.Drawing;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Loupe
{
    // All saved dimensions are pixels at a reference height of 1080.
    internal sealed class Lens
    {
        internal int Width = 240, Height = 200, X = 0, Y = -8, Radius = 28;
        internal double Factor = 4;
        internal bool Circle = false;
        internal bool FullScreen, KeepEdges;
        // The larger preset has its own slider range, with the same borderless renderer.
        internal bool Large;
        internal const int LargeMin = 400, LargeMax = 800;

        internal Layout On(Rectangle screen)
        {
            return On(screen,Factor);
        }

        internal Layout On(Rectangle screen, double factor)
        {
            double scale = screen.Height / 1080.0;
            int cx = screen.Left + screen.Width / 2, cy = screen.Top + screen.Height / 2;
            factor = double.IsNaN(factor) ? 4 : Math.Max(1, Math.Min(8, factor));
            if (FullScreen) return FullFrame.Create(screen, factor, KeepEdges);
            int maxW = Math.Max(1, screen.Width / 2);
            int maxH = Math.Max(1, screen.Height / 2);
            // The outside edge is defined entirely by the fit, at any scale.
            int halfW = Clamp((int)Math.Round(Width * scale / 2), 1, maxW);
            int halfH = Clamp((int)Math.Round(Height * scale / 2), 1, maxH);
            if (Circle) halfH = halfW = Math.Min(halfW, maxH);
            int boundX = Math.Min(halfW - 1, maxW - halfW);
            int boundY = Math.Min(halfH - 1, maxH - halfH);
            int dx = Clamp((int)Math.Round(X * scale), -boundX, boundX);
            int dy = Clamp((int)Math.Round(Y * scale), -boundY, boundY);
            Rectangle mask = new Rectangle(cx+dx-halfW, cy+dy-halfH, 2*halfW, 2*halfH);
            int radius = Circle ? halfW : Clamp((int)Math.Round(Radius * scale), 0, Math.Min(halfW,halfH));
            var layout = new Layout { Mask = mask, Radius = radius, Factor = factor, Centre = new Point(cx,cy) };
            layout.Crop = layout.SourceFor(mask);
            return layout;
        }

        internal static int Clamp(int n, int min, int max) { return Math.Min(max, Math.Max(min, n)); }
    }

    internal struct Layout
    {
        internal Rectangle Mask, Crop;
        internal int Radius;
        internal double Factor;
        internal Point Centre;
        internal FrameTile[] ScreenTiles;

        // DWM rectangles use integer pixels. Round about the centre instead
        // of the top left to keep symmetrical crops centred at fractional magnification.
        static int Snap(double value) { return (int)Math.Round(value,MidpointRounding.AwayFromZero); }
        internal Rectangle SourceFor(Rectangle dest)
        {
            return Rectangle.FromLTRB(Centre.X + Snap((dest.Left-Centre.X)/Factor),
                                      Centre.Y + Snap((dest.Top-Centre.Y)/Factor),
                                      Centre.X + Snap((dest.Right-Centre.X)/Factor),
                                      Centre.Y + Snap((dest.Bottom-Centre.Y)/Factor));
        }
        internal Rectangle Project(Rectangle source)
        {
            // Project each shared source edge only one way. Only the outer
            // edges absorb rounding when the diameter isn't divisible by the scale factor.
            return Rectangle.FromLTRB(
                source.Left == Crop.Left ? Mask.Left : Centre.X + Snap((source.Left-Centre.X)*Factor),
                source.Top == Crop.Top ? Mask.Top : Centre.Y + Snap((source.Top-Centre.Y)*Factor),
                source.Right == Crop.Right ? Mask.Right : Centre.X + Snap((source.Right-Centre.X)*Factor),
                source.Bottom == Crop.Bottom ? Mask.Bottom : Centre.Y + Snap((source.Bottom-Centre.Y)*Factor));
        }
    }
    // A live DWM thumbnail copies a crop of the window under the lens.
    // There is no frame readback, game integration or recursive screen capture.
    internal sealed class Overlay : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Rect
        {
            internal int Left, Top, Right, Bottom;
            internal Rect(Rectangle r) { Left = r.Left; Top = r.Top; Right = r.Right; Bottom = r.Bottom; }
            internal Rectangle Bounds { get { return Rectangle.FromLTRB(Left,Top,Right,Bottom); } }
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Thumbnail
        {
            internal uint Flags;
            internal Rect Destination, Source;
            internal byte Alpha;
            internal int Visible, ClientOnly;
        }
        [DllImport("dwmapi.dll")] static extern int DwmRegisterThumbnail(IntPtr dest, IntPtr src, out IntPtr thumb);
        [DllImport("dwmapi.dll")] static extern int DwmUnregisterThumbnail(IntPtr thumb);
        [DllImport("dwmapi.dll")] static extern int DwmUpdateThumbnailProperties(IntPtr thumb, ref Thumbnail props);
        [DllImport("dwmapi.dll")] static extern int DwmQueryThumbnailSourceSize(IntPtr thumb, out Size size);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr target, uint flags);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr target, out Rect rect);
        [DllImport("user32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
        static extern IntPtr CreateWindowEx(uint ex, string name, string title, uint style, int x, int y, int w, int h,
                                             IntPtr parent, IntPtr menu, IntPtr module, IntPtr data);
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode)] static extern IntPtr GetModuleHandle(string module);
        [DllImport("user32.dll", SetLastError=true)] static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint color, byte opacity, uint flags);
        [DllImport("user32.dll", SetLastError=true)] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hwnd, int show);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr hwnd);
        [DllImport("user32.dll", SetLastError=true)] static extern int SetWindowRgn(IntPtr hwnd, IntPtr region, bool redraw);
        [DllImport("gdi32.dll", SetLastError=true)] static extern IntPtr CreateRectRgn(int l, int t, int r, int b);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        const uint NoActivate = 0x10, Show = 0x40, NoMove = 2, NoSize = 1;
        const uint ExLayered = 0x80000, ExTransparent = 0x20, ExNoActivate = 0x08000000,
                   ExToolWindow = 0x80, ExTopmost = 8;
        static readonly IntPtr Topmost = new IntPtr(-1);
        static readonly IntPtr Zero = IntPtr.Zero;
        readonly Timer timer = new Timer { Interval = 120 };
        IntPtr host, target;
        readonly List<IntPtr> thumbs = new List<IntPtr>();
        FrameTile[] panels;
        Layout current;
        Rectangle targetBounds;
        bool shown;
        internal bool Active { get; private set; }
        internal double Scale { get { return Active ? current.Factor : 1; } }
        internal event Action<string> Failed;
        internal Overlay() { timer.Tick += Refresh; }
        static void Require(bool ok, string operation)
        {
            if (ok) return;
            int code = Marshal.GetLastWin32Error();
            throw new InvalidOperationException(operation + (code == 0 ? " failed." : " failed. " + new Win32Exception(code).Message));
        }
        static IntPtr Under(Layout layout)
        {
            return GetAncestor(WindowFromPoint(layout.Centre),2);
        }
        internal void Enable(Layout layout)
        {
            try
            {
                Disable();
                current = layout;
                Rectangle r = layout.Mask;
                target = Under(layout);
                if (target == Zero) throw new InvalidOperationException("Open the video at the centre of your display first.");
                host = CreateWindowEx(ExLayered | ExTransparent | ExNoActivate | ExToolWindow | ExTopmost,
                    "STATIC", "", 0x80000000, r.X, r.Y, r.Width, r.Height, Zero, Zero, GetModuleHandle(null), Zero);
                Require(host != Zero, "Overlay creation");
                Require(SetLayeredWindowAttributes(host, 0, 255, 2), "Overlay transparency");
                // Keep the host's background strictly inside the visible lens,
                // including when the corners are set to a full semicircle.
                int inset = Math.Min(layout.Radius, r.Height / 2 - 1);
                IntPtr region = CreateRectRgn(layout.Radius/2, inset, r.Width-layout.Radius/2, r.Height-inset);
                Require(region != Zero, "Lens shape");
                if (SetWindowRgn(host, region, false) == 0)
                {
                    DeleteObject(region);
                    throw new InvalidOperationException("Windows could not apply the lens shape.");
                }
                SetPanels(layout);
                Rect rect;
                Require(GetWindowRect(target, out rect), "Window bounds");
                Update(rect.Bounds);
                Active = true;
                timer.Start();
            }
            catch { Disable(); throw; }
        }
        internal void Render(Layout layout)
        {
            if (!Active || layout.Mask!=current.Mask || layout.Radius!=current.Radius)
            {
                Enable(layout);
                return;
            }
            // Keep the same window and live video source throughout the move.
            current = layout;
            SetPanels(layout);
            if (shown) Update(targetBounds);
        }

        void SetPanels(Layout layout)
        {
            int previous = panels==null ? 0 : panels.Length;
            panels = layout.ScreenTiles ?? BuildPanels(layout);
            while (thumbs.Count < panels.Length)
            {
                IntPtr thumb;
                Marshal.ThrowExceptionForHR(DwmRegisterThumbnail(host,target,out thumb));
                thumbs.Add(thumb);
            }
            // A curved edge can take fewer rectangles at a different scale.
            // Hide unused thumbnails until needed again or the hold ends.
            for (int i=panels.Length; i<previous; i++)
            {
                Thumbnail hidden = new Thumbnail { Flags=8, Visible=0 };
                Marshal.ThrowExceptionForHR(DwmUpdateThumbnailProperties(thumbs[i],ref hidden));
            }
        }
        // DWM composites thumbnails above a window's region. Construct the
        // rounded mask from overlapping rectangles on the source pixel grid.
        // Sample the arc at equal angles, limiting compositor work at high DPI.
        static FrameTile[] BuildPanels(Layout layout)
        {
            int r = layout.Radius;
            if (r == 0 || layout.Factor == 1) return new[] { new FrameTile(layout.Crop,layout.Mask) };
            var panels = new List<Rectangle>();
            int steps = Math.Max(2, Math.Min(40, (int)Math.Ceiling(Math.PI*r/(2*layout.Factor))));
            for (int i=0; i<steps; ++i)
            {
                double angle = (i+.5) * Math.PI / (2*steps);
                int insetX = (int)Math.Round(r*(1-Math.Sin(angle)));
                int insetY = (int)Math.Round(r*(1-Math.Cos(angle)));
                Rectangle box = Rectangle.Inflate(layout.Mask,-insetX,-insetY);
                Rectangle source = layout.SourceFor(box);
                if (source.Width <= 0 || source.Height <= 0) continue;
                // Suppress any panel completely covered by the next or last one.
                int last = panels.Count-1;
                if (last >= 0 && panels[last].Contains(source)) continue;
                if (last >= 0 && source.Contains(panels[last])) panels.RemoveAt(last);
                panels.Add(source);
            }
            if (panels.Count == 0) panels.Add(layout.Crop);
            // Prefer large, untrimmed panels in the middle of the lens.
            panels.Sort(delegate(Rectangle a, Rectangle b) { return (a.Width*a.Height).CompareTo(b.Width*b.Height); });
            return panels.ConvertAll(a => new FrameTile(a,layout.Project(a))).ToArray();
        }
        void Update(Rectangle bounds)
        {
            Size size;
            Marshal.ThrowExceptionForHR(DwmQueryThumbnailSourceSize(thumbs[0], out size));
            Rectangle crop = current.Crop;
            crop.Offset(-bounds.X, -bounds.Y);
            if (size.Width != bounds.Width || size.Height != bounds.Height)
                crop.Offset((size.Width-bounds.Width)/2, (size.Height-bounds.Height)/2);
            if (!new Rectangle(Point.Empty,size).Contains(crop))
                throw new InvalidOperationException(current.ScreenTiles != null
                    ? "Open the video in borderless fullscreen on the selected display."
                    : "Position your video over the centre of the display.");
            for (int i=0; i<panels.Length; ++i)
            {
                Rectangle a = panels[i].Source;
                Rectangle dest = panels[i].Destination;
                dest.Offset(-current.Mask.Left,-current.Mask.Top);
                a.Offset(crop.Left-current.Crop.Left,crop.Top-current.Crop.Top);
                Thumbnail p = new Thumbnail { Flags = 31, Alpha = 255, Visible = 1,
                    Destination = new Rect(dest), Source = new Rect(a) };
                Marshal.ThrowExceptionForHR(DwmUpdateThumbnailProperties(thumbs[i], ref p));
            }
            if (!shown)
                Require(SetWindowPos(host, Topmost, 0, 0, 0, 0, NoActivate | NoMove | NoSize | Show), "Showing the overlay");
            shown = true;
            targetBounds = bounds;
        }
        void Refresh(object sender, EventArgs e)
        {
            if (!Active) return;
            try
            {
                Rect rect;
                if (!GetWindowRect(target, out rect))
                {
                    Disable();
                    if (Failed != null) Failed("Source window closed. Release the right button and hold it again.");
                    return;
                }
                if (Under(current) != target)
                {
                    if (shown) ShowWindow(host, 0);
                    shown = false;
                    return;
                }
                if (!shown || rect.Bounds != targetBounds) Update(rect.Bounds);
            }
            catch(Exception ex)
            {
                Disable();
                if (Failed != null) Failed(ex.Message);
            }
        }
        internal void Disable()
        {
            timer.Stop();
            Active = shown = false;
            if (host != Zero) ShowWindow(host, 0);
            foreach(IntPtr thumb in thumbs) DwmUnregisterThumbnail(thumb);
            thumbs.Clear();
            panels = null;
            if (host != Zero) DestroyWindow(host);
            host = target = Zero;
        }
        public void Dispose() { Disable(); timer.Dispose(); }
    }
}
