using System;
using System.Diagnostics;
using System.Windows.Threading;

namespace Loupe
{
    // Use elapsed time, even when the controls are minimised and WPF is
    // not presenting frames. The timer only runs while the scale is changing.
    internal sealed class ScaleTransition
    {
        readonly DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Render)
            { Interval = TimeSpan.FromMilliseconds(8) };
        readonly Stopwatch clock = new Stopwatch();
        readonly Action<double> draw;
        double position, start, factor;
        int duration;
        bool forward;

        internal ScaleTransition(Action<double> draw)
        {
            this.draw = draw;
            timer.Tick += Tick;
        }

        internal void Stop()
        {
            timer.Stop();
            clock.Reset();
            position = 0;
        }

        internal void Move(bool magnify, double scale, int milliseconds)
        {
            forward = magnify && scale > 1;
            factor = scale;
            duration = milliseconds;
            // Reverse from the last displayed frame, even for a very short tap.
            start = position;
            if (milliseconds <= 0 || scale <= 1 || position == (forward ? 1 : 0))
            {
                Finish();
                return;
            }
            clock.Restart();
            timer.Start();
        }

        void Finish()
        {
            Stop();
            position = forward ? 1 : 0;
            draw(forward ? factor : 1);
        }

        internal static double ScaleAt(double phase, double factor)
        {
            // Smoothstep eases both ends. Interpolating the ratio keeps
            // each doubling equally fast, including at high magnification.
            return Math.Pow(factor,phase*phase*(3-2*phase));
        }

        void Tick(object sender, EventArgs e)
        {
            double distance = clock.Elapsed.TotalMilliseconds / duration;
            position = start + (forward ? distance : -distance);
            if (position <= 0 || position >= 1) Finish();
            else draw(ScaleAt(position,factor));
        }
    }
}
