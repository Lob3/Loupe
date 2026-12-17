using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using ScreenRect = System.Drawing.Rectangle;

namespace Loupe
{
    // All views share one MediaPlayer, including on a paused frame.
    internal sealed class Clip : Window
    {
        [DllImport("user32.dll", SetLastError = true)]
        static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);

        readonly MediaPlayer player = new MediaPlayer { ScrubbingEnabled = true };
        readonly ScreenRect screen;
        readonly Lens lens;
        Layout layout;
        readonly Shortcut shortcut;
        readonly Hold hold;
        readonly Video surface;
        readonly ScaleTransition motion;
        readonly int duration;
        bool paused, ended, closed;
        internal bool Magnified { get { return layout.Factor > 1; } }
        internal double CurrentScale { get { return layout.Factor; } }
        internal bool Ready { get; private set; }
        internal bool Adjusted { get; private set; }
        internal string Error { get; private set; }

        internal Clip(string path, ScreenRect monitor, Lens lens, Shortcut key, Hold control, int transitionMs)
        {
            screen = monitor;
            this.lens = lens;
            layout = lens.On(monitor,1);
            duration = transitionMs;
            motion = new ScaleTransition(SetScale);
            shortcut = key;
            hold = control;
            Title = "Loupe  /  Playback";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Topmost = true;
            Background = Brushes.Black;
            Cursor = Cursors.None;
            Width = Height = 1;
            Content = surface = new Video(this);
            hold.Attach(this);
            hold.Changed += ApplyHold;
            Deactivated += delegate { motion.Stop(); SetScale(1); };
            SourceInitialized += delegate { Position(); };
            Loaded += delegate
            {
                if (closed || Error != null) return;
                Position();
                if (Error != null) return;
                Activate();
                Focus();
                try
                {
                    player.Open(new Uri(Path.GetFullPath(path), UriKind.Absolute));
                    player.Play();
                }
                catch (Exception ex) { Fail(ex.Message); }
            };
            player.MediaOpened += delegate
            {
                if (closed) return;
                if (!player.HasVideo || player.NaturalVideoWidth < 1 || player.NaturalVideoHeight < 1)
                {
                    Fail("Windows could not decode this video. Try an H.264 MP4.");
                    return;
                }
                Ready = true;
                surface.InvalidateVisual();
            };
            player.MediaFailed += (sender, e) => Fail("Could not play this clip. " + e.ErrorException.Message);
            player.MediaEnded += delegate
            {
                if (closed || !Ready) return;
                ended = paused = true;
                player.Pause();
                if (player.NaturalDuration.HasTimeSpan) Seek(player.NaturalDuration.TimeSpan.TotalSeconds);
            };
            Closed += delegate { closed = true; hold.Changed -= ApplyHold; motion.Stop(); player.Close(); };
        }

        void ApplyHold()
        {
            motion.Move(hold.Requested,lens.Factor,hold.Enabled ? duration : 0);
        }

        void SetScale(double scale)
        {
            layout=lens.On(screen,scale);
            surface.InvalidateVisual();
        }

        void Position()
        {
            if (!SetWindowPos(new WindowInteropHelper(this).Handle, new IntPtr(-1),
                              screen.X, screen.Y, screen.Width, screen.Height, 0x10))
                Fail("Could not open playback on the selected display.");
        }

        void Fail(string message)
        {
            if (closed || Error != null) return;
            Error = message;
            Dispatcher.BeginInvoke(new Action(delegate { if (!closed) Close(); }));
        }

        void Seek(double seconds)
        {
            if (player.NaturalDuration.HasTimeSpan)
                seconds = Math.Min(seconds, player.NaturalDuration.TimeSpan.TotalSeconds - .035);
            player.Position = TimeSpan.FromSeconds(Math.Max(0, seconds));
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            base.OnPreviewKeyDown(e);
            Key k = e.Key == Key.System ? e.SystemKey : e.Key;
            if (k == Key.Escape) { e.Handled = true; Close(); return; }
            if (KeyInterop.VirtualKeyFromKey(k) == shortcut.Code && Keyboard.Modifiers == shortcut.Modifiers)
            {
                e.Handled = true;
                if (!e.IsRepeat) hold.SetEnabled(!hold.Enabled);
                return;
            }
            if (!Ready || Keyboard.Modifiers != ModifierKeys.None) return;
            if (k == Key.F && !lens.FullScreen)
            {
                e.Handled = true;
                if (e.IsRepeat) return;
                paused = true;
                player.Pause();
                hold.SetDown(false);
                motion.Stop();
                SetScale(1);
                if (IsMouseCaptured) ReleaseMouseCapture();
                if (Fit.Edit(screen,lens))
                {
                    layout=lens.On(screen,1);
                    Adjusted=true;
                }
                surface.InvalidateVisual();
                Activate();
                Focus();
            }
            else if (k == Key.Space)
            {
                e.Handled = true;
                if (e.IsRepeat) return;
                if (ended) { Seek(0); ended = false; }
                paused = !paused;
                if (paused) player.Pause(); else player.Play();
            }
            else if (k == Key.Left || k == Key.Right)
            {
                e.Handled = true;
                ended = false;
                Seek(player.Position.TotalSeconds + (k == Key.Left ? -5 : 5));
            }
        }

        sealed class Video : FrameworkElement
        {
            readonly Clip owner;
            internal Video(Clip clip) { owner = clip; }

            protected override void OnRender(DrawingContext dc)
            {
                base.OnRender(dc);
                if (!owner.Ready || ActualWidth <= 0 || ActualHeight <= 0) return;
                MediaPlayer p = owner.player;
                double w = p.NaturalVideoWidth, h = p.NaturalVideoHeight;
                if (w <= 0 || h <= 0) return;
                ScreenRect monitor = owner.screen;
                double fit = Math.Min(monitor.Width / w, monitor.Height / h);
                Rect video = new Rect((monitor.Width - w * fit) / 2, (monitor.Height - h * fit) / 2,
                                     w * fit, h * fit);
                // Work in physical display pixels, including letterboxed videos.
                dc.PushTransform(new ScaleTransform(ActualWidth / monitor.Width, ActualHeight / monitor.Height));
                if (!owner.Magnified)
                {
                    dc.DrawVideo(p, video);
                }
                else if (owner.lens.FullScreen)
                {
                    FullFrame.Draw(dc,owner.layout,new Rect(0,0,monitor.Width,monitor.Height),
                                   delegate { dc.DrawVideo(p,video); });
                }
                else
                {
                    dc.DrawVideo(p, video);
                    ScreenRect m = owner.layout.Mask;
                    Rect lens = new Rect(m.X - monitor.X, m.Y - monitor.Y, m.Width, m.Height);
                    double radius = owner.layout.Radius;
                    dc.PushClip(new RectangleGeometry(lens, radius, radius));
                    dc.PushTransform(new ScaleTransform(owner.layout.Factor, owner.layout.Factor, monitor.Width / 2, monitor.Height / 2));
                    dc.DrawVideo(p, video);
                    dc.Pop();
                    dc.Pop();
                }
                dc.Pop();
            }
        }
    }
}
