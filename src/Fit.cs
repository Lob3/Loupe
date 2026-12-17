using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using ScreenRect = System.Drawing.Rectangle;

namespace Loupe
{
    // The fitting window edits a private copy. Even closing it with Alt+F4
    // cannot change the saved aperture until the user confirms the fit.
    internal sealed class Fit : Window
    {
        [DllImport("user32.dll", SetLastError = true)]
        static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

        readonly ScreenRect screen;
        readonly Lens draft;
        int ResizeStep { get { return draft.Large ? 4 : 8; } }
        readonly Aperture surface;
        readonly TextBlock readout = new TextBlock();
        static readonly Brush Lime = Ink(196, 248, 112);
        static readonly Brush Graphite = Ink(23, 28, 31);
        static readonly Brush White = Ink(242, 246, 242);

        internal static bool Edit(ScreenRect monitor, Lens lens)
        {
            var fit = new Fit(monitor, lens);
            if (fit.ShowDialog() != true) return false;
            lens.Width = fit.draft.Width;
            lens.Height = fit.draft.Height;
            lens.X = fit.draft.X;
            lens.Y = fit.draft.Y;
            lens.Radius = fit.draft.Radius;
            return true;
        }

        static Brush Ink(byte r, byte g, byte b, byte a = 255)
        {
            var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
            brush.Freeze();
            return brush;
        }

        Fit(ScreenRect monitor, Lens lens)
        {
            screen = monitor;
            draft = new Lens { Width = lens.Width, Height = lens.Height,
                               X = lens.X, Y = lens.Y, Radius = lens.Radius,
                               Circle = lens.Circle, Large = lens.Large, Factor = lens.Factor };
            Title = "Loupe  ·  Fit lens";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.Manual;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            Topmost = true;
            FontFamily = new FontFamily("Segoe UI");
            // Locate the HWND in physical pixels. ActualWidth/Height on the
            // surface then provide the correct DIP conversion on this monitor.
            Width = Height = 1;
            SourceInitialized += delegate { Position(); };
            Loaded += delegate { Position(); Activate(); Focus(); };

            surface = new Aperture(this);
            var root = new Grid();
            root.Children.Add(surface);
            root.Children.Add(Controls());
            Content = root;
            UpdateFit(draft.Width, draft.Height, draft.X, draft.Y);
        }

        void Position()
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (!SetWindowPos(hwnd, new IntPtr(-1), screen.X, screen.Y, screen.Width, screen.Height, 0x0010))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }

        Button ActionButton(string text, bool accept)
        {
            var button = new Button
            {
                Content = text, FontSize = 14, FontWeight = FontWeights.SemiBold,
                Foreground = accept ? Graphite : White,
                Background = accept ? Lime : Ink(52, 60, 65),
                Width = 96, Height = 40, Margin = new Thickness(9, 0, 0, 0),
                Cursor = Cursors.Hand
            };
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(BackgroundProperty));
            var label = new FrameworkElementFactory(typeof(ContentPresenter));
            label.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
            label.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(label);
            button.Template = new ControlTemplate(typeof(Button)) { VisualTree = border };
            button.MouseEnter += delegate { button.Background = accept ? Ink(217, 255, 155) : Ink(72, 82, 88); };
            button.MouseLeave += delegate { button.Background = accept ? Lime : Ink(52, 60, 65); };
            button.Click += delegate { DialogResult = accept; };
            return button;
        }

        UIElement Controls()
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            info.Children.Add(new TextBlock
            {
                Text = draft.Large ? "Loupe enlarges the area inside the circle. Drag the rim to resize it."
                     : draft.Circle ? "Drag inside to move the lens. Pull the rim to resize it."
                                    : "Drag the lens to move it. Pull a handle to resize it.",
                FontWeight = FontWeights.SemiBold, FontSize = 15, Foreground = White
            });
            info.Children.Add(new TextBlock
            {
                Text = "Arrows move   ·   Shift + arrows resize   ·   Enter saves   ·   Esc cancels",
                FontSize = 12.5, Foreground = Ink(174, 186, 190), Margin = new Thickness(0, 4, 0, 0)
            });
            row.Children.Add(info);
            readout.VerticalAlignment = VerticalAlignment.Center;
            readout.Width = 140;
            readout.TextAlignment = TextAlignment.Center;
            readout.Foreground = Lime;
            readout.FontSize = 14;
            readout.FontFamily = new FontFamily("Consolas");
            row.Children.Add(readout);
            row.Children.Add(ActionButton("Cancel", false));
            row.Children.Add(ActionButton("Apply", true));
            var panel = new Border
            {
                Background = Graphite, BorderBrush = Ink(81, 90, 94), BorderThickness = new Thickness(1),
                Padding = new Thickness(22, 16, 16, 16), CornerRadius = new CornerRadius(14), Child = row
            };
            return new Viewbox
            {
                Child = panel, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly,
                Margin = new Thickness(16, 0, 16, 22),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom
            };
        }

        static int Limit(int offset, int size)
        {
            int max = Math.Min(96, size / 2 - 4);
            return Lens.Clamp(offset, -max, max);
        }

        void UpdateFit(int width, int height, int x, int y)
        {
            if (draft.Circle)
            {
                int diameter = (int)Math.Round(width / (double)ResizeStep) * ResizeStep;
                draft.Width = draft.Height = draft.Large
                    ? Lens.Clamp(diameter, Lens.LargeMin, Lens.LargeMax)
                    : Lens.Clamp(diameter, 80, 400);
                draft.Radius = draft.Width / 2;
            }
            else
            {
                draft.Width = Lens.Clamp(width, 80, 480);
                draft.Height = Lens.Clamp(height, 80, 400);
            }
            draft.X = Limit(x, draft.Width);
            draft.Y = Limit(y, draft.Height);
            ScreenRect mask = draft.On(screen).Mask;
            readout.Text = mask.Width + " × " + mask.Height + " px";
            surface.InvalidateVisual();
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            base.OnPreviewKeyDown(e);
            if (e.Key == Key.Escape || e.Key == Key.Enter)
            {
                e.Handled = true;
                DialogResult = e.Key == Key.Enter;
                return;
            }
            int dx = e.Key == Key.Left ? -1 : e.Key == Key.Right ? 1 : 0;
            int dy = e.Key == Key.Up ? -1 : e.Key == Key.Down ? 1 : 0;
            if (dx == 0 && dy == 0) return;
            e.Handled = true;
            if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
            {
                int horizontal = draft.Circle ? dx - dy : dx;
                UpdateFit(draft.Width + horizontal * ResizeStep, draft.Height + dy * ResizeStep, draft.X, draft.Y);
            }
            else
                UpdateFit(draft.Width, draft.Height, draft.X + dx * 4, draft.Y + dy * 4);
        }

        sealed class Aperture : FrameworkElement
        {
            readonly Fit owner;
            static readonly Brush Outside = Ink(4, 8, 11, 95);
            // Alpha 1 keeps the interior draggable on a layered WPF window.
            static readonly Brush Interior = Ink(0, 0, 0, 1);
            static readonly Pen Shadow = new Pen(Ink(8, 12, 14, 190), 4);
            static readonly Pen Stroke = new Pen(Lime, 1.5);
            static readonly Pen Rim = new Pen(Graphite, 1.5);
            Point start, circleCentre;
            int sx, sy, x, y, width, height;

            internal Aperture(Fit owner) { this.owner = owner; }

            Rect Box()
            {
                ScreenRect monitor = owner.screen;
                ScreenRect m = owner.draft.On(monitor).Mask;
                double rx = ActualWidth / monitor.Width, ry = ActualHeight / monitor.Height;
                return new Rect((m.X - monitor.X) * rx, (m.Y - monitor.Y) * ry, m.Width * rx, m.Height * ry);
            }

            protected override void OnRender(DrawingContext dc)
            {
                base.OnRender(dc);
                Rect box = Box();
                double radius = owner.draft.On(owner.screen).Radius * ActualHeight / owner.screen.Height;
                var window = new RectangleGeometry(box, radius, radius);
                var shade = new GeometryGroup { FillRule = FillRule.EvenOdd };
                shade.Children.Add(new RectangleGeometry(new Rect(RenderSize)));
                shade.Children.Add(window);
                dc.DrawGeometry(Outside, null, shade);
                dc.DrawGeometry(Interior, Shadow, window);
                dc.DrawGeometry(null, Stroke, window);
                for (int i = -1; i <= 1; ++i)
                    for (int j = -1; j <= 1; ++j)
                    {
                        if (i == 0 && j == 0) continue;
                        double divisor = owner.draft.Circle ? Math.Sqrt(i*i + j*j) : 1;
                        double px = box.X + (1 + i / divisor) * box.Width / 2;
                        double py = box.Y + (1 + j / divisor) * box.Height / 2;
                        dc.DrawRoundedRectangle(Lime, Rim, new Rect(px - 5, py - 5, 10, 10), 2.5, 2.5);
                    }
            }

            bool Locate(Point p)
            {
                Rect box = Box();
                double hit = Math.Min(11, Math.Min(box.Width, box.Height) * .25);
                if (owner.draft.Circle)
                {
                    circleCentre = new Point(box.X + box.Width / 2, box.Y + box.Height / 2);
                    Vector radial = p - circleCentre;
                    double distance = radial.Length;
                    if (distance > box.Width / 2 + hit) { Cursor = Cursors.Arrow; return false; }
                    sx = sy = 0;
                    if (distance > 0 && distance >= box.Width / 2 - hit)
                    {
                        // Split the rim into eight equal cursor sectors.
                        double minComponent = distance * Math.Sin(Math.PI / 8);
                        if (Math.Abs(radial.X) >= minComponent) sx = Math.Sign(radial.X);
                        if (Math.Abs(radial.Y) >= minComponent) sy = Math.Sign(radial.Y);
                    }
                }
                else
                {
                    sx = Math.Abs(p.X - box.Left) <= hit ? -1 : Math.Abs(p.X - box.Right) <= hit ? 1 : 0;
                    sy = Math.Abs(p.Y - box.Top) <= hit ? -1 : Math.Abs(p.Y - box.Bottom) <= hit ? 1 : 0;
                    box.Inflate(hit, hit);
                    if (!box.Contains(p)) { Cursor = Cursors.Arrow; return false; }
                }
                Cursor = sx != 0 && sy != 0 ? (sx == sy ? Cursors.SizeNWSE : Cursors.SizeNESW)
                    : sx != 0 ? Cursors.SizeWE : sy != 0 ? Cursors.SizeNS : Cursors.SizeAll;
                return true;
            }

            protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
            {
                base.OnMouseLeftButtonDown(e);
                start = e.GetPosition(this);
                if (!Locate(start)) return;
                Lens d = owner.draft;
                x = d.X; y = d.Y; width = d.Width; height = d.Height;
                e.Handled = CaptureMouse();
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                Point point = e.GetPosition(this);
                if (!IsMouseCaptured) { Locate(point); return; }
                if (e.LeftButton != MouseButtonState.Pressed) { ReleaseMouseCapture(); return; }
                if (ActualHeight <= 0) return;
                Vector delta = (point - start) * (1080.0 / ActualHeight);
                if (sx == 0 && sy == 0)
                {
                    owner.UpdateFit(width, height, x + (int)Math.Round(delta.X / 4) * 4,
                                                   y + (int)Math.Round(delta.Y / 4) * 4);
                    return;
                }
                if (owner.draft.Circle)
                {
                    // Keep the centre fixed when the rim moves. Use the change
                    // in radius so clicking near a handle never causes a jump.
                    double dr = ((point-circleCentre).Length - (start-circleCentre).Length) * (1080.0 / ActualHeight);
                    int diameter = width + (int)Math.Round(2 * dr / owner.ResizeStep) * owner.ResizeStep;
                    owner.UpdateFit(diameter, diameter, x, y);
                    return;
                }
                int w = Lens.Clamp(width + sx * (int)Math.Round(delta.X / 8) * 8, 80, 480);
                int h = Lens.Clamp(height + sy * (int)Math.Round(delta.Y / 8) * 8, 80, 400);
                owner.UpdateFit(w, h, x + sx * (w - width) / 2, y + sy * (h - height) / 2);
            }

            protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
            {
                base.OnMouseLeftButtonUp(e);
                if (!IsMouseCaptured) return;
                ReleaseMouseCapture();
                Locate(e.GetPosition(this));
                e.Handled = true;
            }
        }
    }
}
