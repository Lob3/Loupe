using System;
using System.Drawing;
using System.Windows.Media;
using Rect = System.Windows.Rect;

namespace Loupe
{
    internal struct FrameTile
    {
        internal readonly Rectangle Source, Destination;
        internal FrameTile(Rectangle source, Rectangle destination)
        {
            Source = source;
            Destination = destination;
        }
    }

    // The desktop, clip and preview use the same map in physical monitor pixels.
    internal static class FullFrame
    {
        static int Inset(int length, double factor)
        {
            // Equal margins keep the centre fixed, including on odd-sized displays.
            return Math.Min((length-1)/2, (int)Math.Round((length-length/factor)/2));
        }

        internal static Layout Create(Rectangle screen, double factor, bool keepEdges)
        {
            var layout = new Layout {
                Mask = screen, Centre = new Point(screen.Left+screen.Width/2,screen.Top+screen.Height/2),
                Factor = factor, Crop = screen
            };
            if (!keepEdges || factor == 1)
            {
                layout.Crop = Rectangle.Inflate(screen,-Inset(screen.Width,factor),-Inset(screen.Height,factor));
                layout.ScreenTiles = new[] { new FrameTile(layout.Crop,screen) };
                return layout;
            }

            int[] sx = Cuts(screen.Left,screen.Width,factor), sy = Cuts(screen.Top,screen.Height,factor);
            int[] dx = Cuts(screen.Left,screen.Width,1), dy = Cuts(screen.Top,screen.Height,1);
            var tiles = new FrameTile[(dx.Length-1)*(dy.Length-1)];
            int n = 0;
            for (int y=0; y<dy.Length-1; y++)
                for (int x=0; x<dx.Length-1; x++)
                    tiles[n++] = new FrameTile(Rectangle.FromLTRB(sx[x],sy[y],sx[x+1],sy[y+1]),
                                              Rectangle.FromLTRB(dx[x],dy[y],dx[x+1],dy[y+1]));
            layout.ScreenTiles = tiles;
            return layout;
        }

        // Keep the middle at the requested scale. A quadratic transition fits
        // the rest of each axis into the outer bands. Adjacent rectangles share
        // exact integer boundaries on both sides, so no strip gets skipped.
        static readonly double[] stops = { .48, .57, .74 };
        static int[] Cuts(int origin, int length, double factor)
        {
            if (length < 2*stops.Length+1) return new[] { origin,origin+length };
            int[] cuts = new int[2*stops.Length+2];
            int end = cuts.Length-1;
            cuts[0] = origin;
            cuts[end] = origin+length;
            int maxMargin=(length-1)/2;
            for (int i=0; i<stops.Length; i++)
            {
                double t = stops[i], u = (t-stops[0])/(1-stops[0]);
                double distance = t/factor + (1-1/factor)*u*u;
                int margin = Lens.Clamp((int)Math.Round((1-distance)*length/2),stops.Length-i,maxMargin);
                maxMargin = margin-1;
                cuts[stops.Length-i] = origin+margin;
                cuts[stops.Length+i+1] = origin+length-margin;
            }
            return cuts;
        }

        // paint draws the original picture from (0,0) to (width,height).
        // Round shared edges together when scaling down to the small preview.
        internal static void Draw(DrawingContext dc, Layout view, Rect viewport, Action paint)
        {
            Rectangle b = view.Mask;
            foreach (FrameTile tile in view.ScreenTiles)
            {
                Rectangle d = tile.Destination, s = tile.Source;
                double left = viewport.X + Math.Round((d.Left-b.Left)*viewport.Width/b.Width);
                double top = viewport.Y + Math.Round((d.Top-b.Top)*viewport.Height/b.Height);
                double right = viewport.X + Math.Round((d.Right-b.Left)*viewport.Width/b.Width);
                double bottom = viewport.Y + Math.Round((d.Bottom-b.Top)*viewport.Height/b.Height);
                if (right<=left || bottom<=top) continue;
                double x = (right-left)/s.Width, y = (bottom-top)/s.Height;
                dc.PushClip(new RectangleGeometry(new Rect(left,top,right-left,bottom-top)));
                dc.PushTransform(new MatrixTransform(x,0,0,y,left-(s.Left-b.Left)*x,top-(s.Top-b.Top)*y));
                paint();
                dc.Pop();
                dc.Pop();
            }
        }
    }
}
