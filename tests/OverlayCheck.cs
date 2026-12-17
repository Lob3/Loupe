using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Threading;
using Loupe;

// Standalone smoke test for an interactive Windows desktop. It samples only
// the small patch covered by the test card, never the surrounding desktop.
class OverlayCheck : Form
{
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point pt);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr window, uint flags);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("gdi32.dll", SetLastError=true)]
    static extern bool BitBlt(IntPtr to, int x, int y, int w, int h, IntPtr from, int sx, int sy, int op);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr w);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr w, IntPtr dc);
    protected override bool ShowWithoutActivation { get { return true; } }
    bool second, circlePattern, oldFrame, framePattern;
    static readonly Color paper = Color.FromArgb(25,31,44);
    static readonly Color ink = Color.FromArgb(181,236,112);
    static readonly Color alt = Color.FromArgb(98,169,228);
    protected override void OnPaint(PaintEventArgs e)
    {
        int x = Width / 2, y = Height / 2;
        e.Graphics.Clear(paper);
        if (framePattern)
        {
            // White marks the original edges. Cyan marks the 2.5x crop.
            e.Graphics.Clear(Color.White);
            int mx=(int)Math.Round(.3*Width), my=(int)Math.Round(.3*Height);
            using(var fill=new SolidBrush(paper))
            {
                e.Graphics.FillRectangle(fill,32,32,Width-64,Height-64);
                e.Graphics.FillRectangle(Brushes.Cyan,mx,my,Width-2*mx,Height-2*my);
                e.Graphics.FillRectangle(fill,mx+12,my+12,Width-2*mx-24,Height-2*my-24);
            }
        }
        if (oldFrame)
        {
            // The original magenta ring must disappear. A bright cyan background
            // makes any extra artwork outside the lens easy to detect.
            e.Graphics.Clear(Color.Cyan);
            e.Graphics.FillEllipse(Brushes.Magenta,x-252,y-252,504,504);
            using(var b = new SolidBrush(ink)) e.Graphics.FillEllipse(b,x-140,y-140,280,280);
            e.Graphics.FillRectangle(Brushes.White,x+438,y-12,24,24);
            return;
        }
        using (var b = new SolidBrush(second ? alt : ink))
        {
            if (circlePattern)
            {
                e.Graphics.FillRectangle(b,x-50,y-50,100,100);
                return;
            }
            e.Graphics.FillRectangle(b,x - 10,y - 10,20,20);
            e.Graphics.FillRectangle(b,x - 30,y - 27,60,4);
            e.Graphics.FillRectangle(b,x - 30,y + 19,60,4);
            e.Graphics.FillRectangle(b,x - 30,y - 27,4,50);
            e.Graphics.FillRectangle(b,x + 26,y - 27,4,50);
        }
        if (framePattern) return;
        using (var f = new Font("Segoe UI",16))
            e.Graphics.DrawString("Loupe    /    Display test", f, Brushes.White, 30, 30);
    }

    static void Pump(int ms)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while(watch.ElapsedMilliseconds < ms) { Application.DoEvents(); Thread.Sleep(2); }
    }
    static Bitmap Patch(Point pt, int halfWidth=140, int halfHeight=120)
    {
        Bitmap b = new Bitmap(2*halfWidth,2*halfHeight,PixelFormat.Format24bppRgb);
        using (Graphics g = Graphics.FromImage(b))
        {
            IntPtr dc = g.GetHdc(), screen = GetDC(IntPtr.Zero);
            bool done = BitBlt(dc,0,0,b.Width,b.Height,screen,pt.X-halfWidth,pt.Y-halfHeight,0x40CC0020);
            ReleaseDC(IntPtr.Zero,screen);
            g.ReleaseHdc(dc);
            if (!done) throw new Exception("Display capture failed");
        }
        return b;
    }
    static void Check(bool good, string what)
    {
        if (!good) throw new Exception("FAIL " + what);
        Console.WriteLine("PASS " + what);
    }
    static bool Matches(Color a, Color b)
    {
        // WPF video decoding can convert limited-range YUV to display RGB.
        return Distance(a,b) < 70;
    }
    static int Distance(Color a,Color b)
    {
        return Math.Abs(a.R-b.R)+Math.Abs(a.G-b.G)+Math.Abs(a.B-b.B);
    }
    internal static bool CheckPatch(Point pt, Color expected, int extent, IntPtr card)
    {
        if(GetAncestor(WindowFromPoint(pt),2) != card)
            throw new Exception("Test interrupted. A different window covered the pattern.");
        using(var b = Patch(pt))
        {
            int count = 0;
            // Measure the half-contrast width including the bilinear edge.
            Color high = b.GetPixel(140,120), low = b.GetPixel(14,120);
            Func<int,bool> stripe = x => Distance(b.GetPixel(x,120),high) < Distance(b.GetPixel(x,120),low);
            for(int x = 140; x < 220 && stripe(x); x++) count++;
            for(int x = 139; x >= 60 && stripe(x); x--) count++;
            Console.WriteLine("Centre stripe {0} px. Centre {1} edge {2}", count,b.GetPixel(140,120),b.GetPixel(28,120));
            return Math.Abs(count-extent) <= 3 && Matches(b.GetPixel(140,120),expected)
                && Matches(b.GetPixel(21,13),paper) && Matches(b.GetPixel(14,120),paper)
                && (extent != 80 || Matches(b.GetPixel(28,120),expected));
        }
    }
    static bool CheckCircle(Point pt, IntPtr card)
    {
        if (GetAncestor(WindowFromPoint(pt),2) != card)
            throw new Exception("Test interrupted. A different window covered the pattern.");
        using (Bitmap b = Patch(pt,160,160))
        {
            for (int i=0; i<64; i++)
            {
                double phi = i*Math.PI/32;
                foreach (int radius in new[] {132,148})
                {
                    int x = 160+(int)Math.Round(radius*Math.Cos(phi));
                    int y = 160+(int)Math.Round(radius*Math.Sin(phi));
                    if (!Matches(b.GetPixel(x,y),radius<140 ? alt : paper)) return false;
                }
            }
            return true;
        }
    }
    internal static bool CheckExpanded(Point pt, Color expected, IntPtr card)
    {
        foreach (int offset in new[]{ 0, 240, 338 })
            if (GetAncestor(WindowFromPoint(new Point(pt.X+offset,pt.Y)),2)!=card)
                throw new Exception("Test pattern covered or overlay intercepting mouse");
        using(var b=Patch(pt,360,315))
        {
            Color high=b.GetPixel(360,315), low=b.GetPixel(444,315);
            int width=0;
            for(int x=280;x<440;x++)
                if(Distance(b.GetPixel(x,315),high)<Distance(b.GetPixel(x,315),low)) width++;
            Console.WriteLine("Borderless centre stripe {0} px, outside {1}, corner {2}",width,b.GetPixel(360,30),b.GetPixel(600,75));
            return Math.Abs(width-80)<=3 && Matches(high,expected)
                && Matches(low,paper) && Matches(b.GetPixel(360,30),paper) && Matches(b.GetPixel(600,75),paper);
        }
    }
    internal static bool CheckEdges(Rectangle monitor,IntPtr card,bool keep)
    {
        Color expected = keep ? Color.White : Color.Cyan;
        // Include edge midpoints as well as all four corners. Only sample
        // small patches on the test window, checking click-through at each.
        foreach(int x in new[] { monitor.Left+7, monitor.Left+monitor.Width/2, monitor.Right-7 })
        foreach(int y in new[] { monitor.Top+7, monitor.Top+monitor.Height/2, monitor.Bottom-7 })
        {
            if (x==monitor.Left+monitor.Width/2 && y==monitor.Top+monitor.Height/2) continue;
            Point pt = new Point(x,y);
            if (GetAncestor(WindowFromPoint(pt),2)!=card)
                throw new Exception("Frame edge covered or blocking mouse at "+pt);
            using(var b=Patch(pt,3,3))
            {
                Color c = b.GetPixel(3,3);
                if (!Matches(c,expected))
                {
                    Console.WriteLine("Unexpected edge at {0}: {1}",pt,c);
                    return false;
                }
            }
        }
        // Cross every horizontal and vertical join on the solid frame.
        using (var row=Patch(new Point(monitor.Left+monitor.Width/2,monitor.Top+7),monitor.Width/2-7,1))
        using (var col=Patch(new Point(monitor.Left+7,monitor.Top+monitor.Height/2),1,monitor.Height/2-7))
        {
            for (int x=0; x<row.Width; x++) if (!Matches(row.GetPixel(x,1),expected)) return false;
            for (int y=0; y<col.Height; y++) if (!Matches(col.GetPixel(1,y),expected)) return false;
        }
        return true;
    }

    static bool Tiled(Rectangle bounds,FrameTile[] tiles,bool source)
    {
        long area=0;
        for(int i=0; i<tiles.Length; ++i)
        {
            var a=source ? tiles[i].Source : tiles[i].Destination;
            if (a.Width<=0 || a.Height<=0 || !bounds.Contains(a)) return false;
            for (int j=0; j<i; ++j)
                if (a.IntersectsWith(source ? tiles[j].Source : tiles[j].Destination)) return false;
            area+=(long)a.Width*a.Height;
        }
        return area==(long)bounds.Width*bounds.Height;
    }
    static void CheckFullFrame(Rectangle bounds)
    {
        bool valid=true;
        foreach(bool keep in new[] { false,true })
        for(int ticks=4; ticks<=32; ticks++)
        {
            var l=new Lens { FullScreen=true, KeepEdges=keep, Factor=ticks/4.0, X=48, Y=-48 }.On(bounds);
            var tiles=l.ScreenTiles;
            valid &= l.Mask==bounds && l.Radius==0 && bounds.Contains(l.Crop)
                && Tiled(bounds,tiles,false) && Tiled(l.Crop,tiles,true)
                && (keep ? l.Crop==bounds : tiles.Length==1)
                && (ticks!=4 || (tiles.Length==1 && l.Crop==bounds));
            var mid=Array.Find(tiles,t=>t.Destination.Contains(l.Centre));
            valid &= mid.Source.Left+mid.Source.Right==bounds.Left+bounds.Right
                && mid.Source.Top+mid.Source.Bottom==bounds.Top+bounds.Bottom
                && Math.Abs(mid.Source.Width-mid.Destination.Width/l.Factor)<=2
                && Math.Abs(mid.Source.Height-mid.Destination.Height/l.Factor)<=2;
        }
        Check(valid,"full screen coverage, centred magnification and gap-free edges at 29 levels "+bounds);
    }
    static bool CheckCoverage(Point pt,IntPtr card,bool magnified)
    {
        if(GetAncestor(WindowFromPoint(pt),2)!=card) throw new Exception("Test window is covered.");
        using(var b=Patch(pt,480,300))
        {
            if (!Matches(b.GetPixel(930,300), Color.White) || !Matches(b.GetPixel(910,300), Color.Cyan)) return false;
            for(int i=0;i<96;i++)
            {
                double a=i*Math.PI/48;
                // Allow six display pixels for the quantised DWM circle edge.
                // Every sample must still be a real pixel from the test card.
                foreach (int r in new[]{ 128, 145, 200, 248, 256, 260, 262, 264, 268, 284, 298 })
                {
                    Color c=b.GetPixel(480+(int)Math.Round(r*Math.Cos(a)),300+(int)Math.Round(r*Math.Sin(a)));
                    bool valid = magnified
                        ? (r<268 && Matches(c,ink)) || (r>256 && Matches(c,Color.Cyan))
                        : Matches(c,r<140 ? ink : r<252 ? Color.Magenta : Color.Cyan);
                    if (!valid)
                    {
                        Console.WriteLine("Unexpected colour at radius {0}, angle {1} degrees: {2}",r,i*3.75,c);
                        return false;
                    }
                }
            }
            return true;
        }
    }
    [STAThread]
    static int Main()
    {
        try
        {
            SetProcessDPIAware();
            var lens = new Lens();
            Layout refLayout = lens.On(new Rectangle(0,0,1920,1080));
            Check(refLayout.Mask == new Rectangle(840,432,240,200) && refLayout.Crop == new Rectangle(930,513,60,50), "reference geometry");
            var round = new Lens { Circle=true, Width=280, Height=280, X=0, Y=0, Radius=140 };
            var reference = new Rectangle(0,0,1920,1080);
            CheckFullFrame(new Rectangle(-1080,-420,1080,1920));
            CheckFullFrame(new Rectangle(0,0,3440,1440));
            Check(round.On(reference).Mask==new Rectangle(820,400,280,280)
                && round.On(reference).Radius==140, "circle geometry");
            foreach(var bounds in new[]{ reference, new Rectangle(-2560,8,2560,1440), new Rectangle(1920,-180,3840,2160), new Rectangle(0,0,1365,767) })
            {
                CheckFullFrame(bounds);
                bool ok=true;
                foreach (Lens candidate in new[]{ lens, round, Preferences.Expanded(), new Lens{Width=184,Height=256,X=24,Y=16} })
                {
                    Rectangle mask = candidate.On(bounds).Mask;
                    for (int ticks=4; ticks<=32; ticks++)
                    {
                        candidate.Factor=ticks/4.0;
                        Layout l=candidate.On(bounds);
                        ok &= l.Mask==mask && bounds.Contains(l.Mask) && l.Mask.Contains(l.Crop)
                            && l.Crop.Contains(l.Centre) && l.Project(l.Crop)==l.Mask
                            && Math.Abs(l.Crop.Width-l.Mask.Width/l.Factor)<=1.0001
                            && Math.Abs(l.Crop.Height-l.Mask.Height/l.Factor)<=1.0001;
                        if (candidate.Circle)
                            ok &= l.Crop.Left+l.Crop.Right==2*l.Centre.X && l.Crop.Top+l.Crop.Bottom==2*l.Centre.Y;
                    }
                    candidate.Factor=4;
                }
                Check(ok,"fixed aperture and centre across 29 scale settings "+bounds);
            }
            Rectangle monitor = Screen.PrimaryScreen.Bounds;
            Point center = new Point(monitor.X + monitor.Width/2,monitor.Y + monitor.Height/2);
            Layout layout = lens.On(new Rectangle(center.X-960,center.Y-540,1920,1080));
            var expanded=Preferences.Expanded().On(new Rectangle(center.X-960,center.Y-540,1920,1080));
            Check(expanded.Mask.Size==new Size(524,524) && expanded.Radius==262,"expanded circular opening");
            using(var card = new OverlayCheck { FormBorderStyle=FormBorderStyle.None, StartPosition=FormStartPosition.Manual,
                    ShowInTaskbar=false, TopMost=true, Bounds=monitor, BackColor=paper, DoubleBuffered=true })
            using(var overlay = new Overlay())
            {
                card.Show(); Pump(240);
                Check(WindowFromPoint(center) == card.Handle, "fullscreen target");
                Check(CheckPatch(center, ink, 20,card.Handle), "baseline");
                IntPtr focus = GetForegroundWindow();
                overlay.Enable(layout); Pump(340);
                Check(WindowFromPoint(center) == card.Handle, "mouse passes through");
                Check(GetForegroundWindow() == focus, "no focus change");
                bool magnified = CheckPatch(center, ink, 80,card.Handle);
                card.second = true; card.Refresh(); Pump(190);
                bool live = CheckPatch(center, alt, 80,card.Handle);
                overlay.Disable(); Pump(140);
                Check(CheckPatch(center,alt,20,card.Handle), "clean switch off");
                Check(magnified, "4x in display capture, rounded mask and unchanged surroundings");
                Check(live, "live change without feedback");
                overlay.Enable(layout); Pump(170);
                Check(CheckPatch(center,alt,80,card.Handle), "repeat activation");
                round.Factor=3.5;
                overlay.Enable(round.On(new Rectangle(center.X-960,center.Y-540,1920,1080))); Pump(170);
                Check(CheckPatch(center,alt,70,card.Handle),"3.5x circular magnification");
                card.circlePattern=true; card.Refresh(); Pump(150);
                Check(CheckCircle(center,card.Handle),"circle interior and surrounding 1x pixels");
                card.circlePattern=false;card.Refresh();
                overlay.Enable(expanded); Pump(160);
                Check(CheckExpanded(center,alt,card.Handle),"borderless live view, unchanged corners and click-through");
                overlay.Disable(); Pump(100);
                Check(CheckPatch(center,alt,20,card.Handle),"expanded release restores original");
                overlay.Enable(expanded); Pump(120);
                Check(CheckExpanded(center,alt,card.Handle),"repeated expanded activation");
                if(monitor.Width>=960 && monitor.Height>=600)
                {
                    card.oldFrame=true;card.Refresh(); Pump(160);
                    Check(CheckCoverage(center,card.Handle,true),"280 px rim covered, clear 524 px opening, surroundings preserved");
                    overlay.Disable(); Pump(120);
                    Check(CheckCoverage(center,card.Handle,false),"original rim visible again after release");
                }
                card.oldFrame=false;
                card.framePattern=true; card.Refresh(); Pump(160);
                var frame=new Lens {FullScreen=true, Factor=2.5};
                overlay.Enable(frame.On(monitor)); Pump(260);
                Check(CheckPatch(center,alt,50,card.Handle) && CheckEdges(monitor,card.Handle,false),
                      "uniform 2.5x covers every corner and edge, mouse passes through");
                card.second=false; card.Refresh(); Pump(160);
                Check(CheckPatch(center,ink,50,card.Handle),"full screen updates live");
                frame.KeepEdges=true;
                overlay.Enable(frame.On(monitor)); Pump(270);
                Check(CheckPatch(center,ink,50,card.Handle) && CheckEdges(monitor,card.Handle,true),
                      "keep edges retains all four sides and corners at 2.5x centre magnification");
                foreach (double factor in new[] { 2.0, 1.5, 1.25, 1.5, 2.0, 2.5 })
                {
                    overlay.Render(frame.On(monitor,factor)); Pump(85);
                    Check(CheckPatch(center,ink,(int)(20*factor),card.Handle) && CheckEdges(monitor,card.Handle,true),
                          "live scale "+factor+"× retains all four edges while changing direction");
                }
                overlay.Disable(); Pump(140);
                Check(CheckPatch(center,ink,20,card.Handle) && CheckEdges(monitor,card.Handle,true),"full display restored at 1x");
            }
            return 0;
        }
        catch(Exception e) { Console.WriteLine(e); return 1; }
    }
}

