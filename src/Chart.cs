using System;
using System.Windows;
using System.Windows.Media;

namespace Loupe
{
    /// <summary>Resolution chart in screen-centred, 1080p reference coordinates.</summary>
    public sealed class Chart : FrameworkElement
    {
        private static readonly Brush Paper = Ink(0xEBF0E9);
        private static readonly Brush Lime = Ink(0xC4F870);
        private static readonly Brush Quiet = Ink(0x798580);
        private static readonly Brush Dark = Ink(0x111518);
        private static readonly DrawingGroup Plate = BuildPlate();

        private bool magnified, full, large;
        private Layout? frameView;
        internal Layout? FrameView
        {
            get { return frameView; }
            set { frameView = value; InvalidateVisual(); }
        }
        public bool Large { get { return large; } set { Change(ref large,value); } }
        private double width = 240, height = 200, x, y = -8, radius = 28, factor = 4;

        public bool Magnified { get { return magnified; } set { Change(ref magnified, value); } }
        public bool Full { get { return full; } set { Change(ref full, value); } }
        public double LensWidth { get { return width; } set { Change(ref width, value); } }
        public double LensHeight { get { return height; } set { Change(ref height, value); } }
        public double OffsetX { get { return x; } set { Change(ref x, value); } }
        public double OffsetY { get { return y; } set { Change(ref y, value); } }
        public double Radius { get { return radius; } set { Change(ref radius, value); } }
        public double Factor { get { return factor; } set { Change(ref factor, value); } }

        private void Change<T>(ref T field, T value) where T : IEquatable<T>
        {
            if (field.Equals(value)) return;
            field = value;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            if (ActualWidth <= 0 || ActualHeight <= 0) return;
            if (frameView.HasValue)
            {
                DrawFrame(dc,frameView.Value);
                return;
            }
            double scale = full ? ActualHeight / 1080.0 : large ? ActualHeight / Math.Max(690, height + 2*Math.Abs(y) + 56) :
                Math.Min(ActualWidth / 700.0, ActualHeight / 436.0);
            Rect viewport = new Rect(RenderSize);
            dc.PushClip(new RectangleGeometry(viewport));
            dc.DrawRectangle(Dark, null, viewport);
            dc.PushTransform(new MatrixTransform(scale, 0, 0, scale, ActualWidth / 2, ActualHeight / 2));
            dc.DrawDrawing(Plate);

            if (magnified && width > 0 && height > 0 && factor > 1)
            {
                Rect mask = new Rect(x - width / 2, y - height / 2, width, height);
                double r = Math.Min(Math.Max(0, radius), Math.Min(width, height) / 2);
                Geometry lens = new RectangleGeometry(mask, r, r);
                dc.PushClip(lens);
                // Only the aperture moves. Both copies share the same optical centre.
                dc.PushTransform(new ScaleTransform(factor, factor));
                dc.DrawDrawing(Plate);
                dc.Pop();
                dc.Pop();
            }
            dc.Pop();
            dc.Pop();
        }

        private void DrawFrame(DrawingContext dc, Layout view)
        {
            // Fit the selected monitor's entire aspect ratio into the preview.
            var b = view.Mask;
            double fit = Math.Min(ActualWidth/b.Width,ActualHeight/b.Height);
            double w = Math.Round(b.Width*fit), h = Math.Round(b.Height*fit);
            Rect viewport = new Rect(Math.Round((ActualWidth-w)/2),Math.Round((ActualHeight-h)/2),w,h);
            dc.DrawRectangle(Dark,null,new Rect(RenderSize));
            if (!magnified && view.Factor>1) view = FullFrame.Create(b,1,false);
            var marker = new Pen(Lime,b.Height/108.0);
            marker.Freeze();
            FullFrame.Draw(dc,view,viewport,delegate
            {
                double scale = b.Height/1080.0;
                dc.PushTransform(new MatrixTransform(scale,0,0,scale,b.Width/2.0,b.Height/2.0));
                dc.DrawDrawing(Plate);
                dc.Pop();
                // Reference marks on the test pattern show which edges survive the zoom.
                foreach (double side in new[] { .05, .95 })
                {
                    dc.DrawLine(marker,new Point(b.Width*side,b.Height*.46),new Point(b.Width*side,b.Height*.54));
                    dc.DrawLine(marker,new Point(b.Width*.48,b.Height*side),new Point(b.Width*.52,b.Height*side));
                }
            });
        }

        private static Brush Ink(int rgb, byte alpha = 255)
        {
            Brush brush = new SolidColorBrush(Color.FromArgb(alpha,
                (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
            brush.Freeze();
            return brush;
        }

        private static Point Polar(double distance, double angle)
        {
            double a = angle * Math.PI / 180;
            return new Point(distance * Math.Cos(a), distance * Math.Sin(a));
        }

        private static void Ring(DrawingContext dc, double r, Brush ink, double thickness)
        {
            dc.DrawEllipse(null, new Pen(ink, thickness), new Point(), r, r);
        }

        private static void Sector(DrawingContext dc, Brush ink, double inner, double outer,
                                   double start, double end)
        {
            StreamGeometry band = new StreamGeometry();
            using (StreamGeometryContext g = band.Open())
            {
                g.BeginFigure(Polar(inner, start), true, true);
                g.LineTo(Polar(outer, start), true, false);
                g.ArcTo(Polar(outer, end), new Size(outer, outer), 0, false,
                    SweepDirection.Clockwise, true, false);
                g.LineTo(Polar(inner, end), true, false);
                g.ArcTo(Polar(inner, start), new Size(inner, inner), 0, false,
                    SweepDirection.Counterclockwise, true, false);
            }
            band.Freeze();
            dc.DrawGeometry(ink, null, band);
        }

        // The pair of converging line fans tests fine horizontal resolution.
        private static void Fan(DrawingContext dc)
        {
            Brush lines = Ink(0xBEC8C3);
            for (int i = -5; i <= 5; ++i)
            {
                StreamGeometry stripe = new StreamGeometry();
                using (StreamGeometryContext g = stripe.Open())
                {
                    g.BeginFigure(new Point(211, (i - .24) * 2.8), true, true);
                    g.LineTo(new Point(303, (i - .24) * 8.6), true, false);
                    g.LineTo(new Point(303, (i + .24) * 8.6), true, false);
                    g.LineTo(new Point(211, (i + .24) * 2.8), true, false);
                }
                dc.DrawGeometry(lines, null, stripe);
            }

            for (int i = 0; i < 6; ++i)
            {
                Brush value = Ink(0xEEF4ED, (byte)(30 + i * 38));
                dc.DrawRectangle(value, null, new Rect(217 + i * 14, 72, 12, 8));
                dc.DrawRectangle(value, null, new Rect(217 + i * 14, -80, 12, 8));
            }
        }

        private static DrawingGroup BuildPlate()
        {
            DrawingGroup plate = new DrawingGroup();
            using (DrawingContext dc = plate.Open())
            {
                RadialGradientBrush halo = new RadialGradientBrush(
                    Color.FromRgb(43, 52, 51), Color.FromRgb(17, 21, 24));
                dc.DrawEllipse(halo, null, new Point(), 484, 420);
                Pen minor = new Pen(Ink(0xDCEBE0, 12), .85);
                Pen major = new Pen(Ink(0xDCEBE0, 24), 1);
                for (int n = -100; n <= 100; ++n)
                {
                    Pen grid = n % 4 == 0 ? major : minor;
                    double p = n * 24;
                    dc.DrawLine(grid, new Point(p, -576), new Point(p, 576));
                    if (Math.Abs(p) <= 576)
                        dc.DrawLine(grid, new Point(-2400, p), new Point(2400, p));
                }
                Brush trace = Ink(0x56625D);
                Ring(dc, 369, Ink(0x8A9D93, 40), 1);
                Ring(dc, 192, trace, 1);
                Fan(dc);
                dc.PushTransform(new ScaleTransform(-1, 1));
                Fan(dc);
                dc.Pop();

                // The outer scale stays legible around the enlarged inset.
                dc.DrawEllipse(Dark, null, new Point(), 156, 156);
                Ring(dc, 156, Quiet, 1);
                Ring(dc, 148, trace, 1);
                Pen thin = new Pen(Quiet, 1.4);
                Pen medium = new Pen(Paper, 2.2);
                Pen heavy = new Pen(Lime, 4);
                for (int i = 0; i < 120; ++i)
                {
                    bool quarter = i % 30 == 0;
                    bool mark = i % 5 == 0;
                    dc.DrawLine(quarter ? heavy : mark ? medium : thin,
                        Polar(162, i * 3), Polar(quarter ? 186 : mark ? 179 : 170, i * 3));
                }
                for (int i = 0; i < 4; ++i)
                {
                    int a = i * 90;
                    Sector(dc, i % 2 == 0 ? Lime : Paper, 144, 149, a + 7, a + 44);
                    Sector(dc, trace, 144, 149, a + 47, a + 83);
                    Sector(dc, Quiet, 112, 114, a + 5, a + 85);
                }

                // Nested Siemens stars keep identifiable detail at either scale.
                Ring(dc, 94, trace, 1);
                Ring(dc, 86, Paper, 1.4);
                for (int i = 0; i < 32; ++i)
                {
                    double a = i * 11.25;
                    Sector(dc, Paper, 31, 80, a, a + 5.625);
                }
                Ring(dc, 26.5, Quiet, .6);
                Ring(dc, 20.5, Lime, 1.4);
                for (int i = 0; i < 16; ++i)
                {
                    double a = i * 22.5;
                    Sector(dc, Paper, 5.5, 17, a, a + 11.25);
                }
                Ring(dc, 4.2, Paper, .4);
                dc.DrawEllipse(Lime, null, new Point(), 2.5, 2.5);
            }
            plate.Freeze();
            return plate;
        }
    }
}
