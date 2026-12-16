using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;

namespace Loupe
{
    // One master switch is shared by the desktop, test chart and clip player.
    // No input is generated, redirected or suppressed in other applications.
    internal sealed class Hold
    {
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vKey);

        internal bool Enabled { get; private set; }
        internal bool Down { get; private set; }
        internal bool Requested { get { return Enabled && Down; } }
        internal event Action Changed;

        internal void SetEnabled(bool on)
        {
            if (Enabled == on) return;
            Enabled = on;
            if (Changed != null) Changed();
        }

        internal void SetDown(bool down)
        {
            if (Down == down) return;
            Down = down;
            if (Enabled && Changed != null) Changed();
        }

        // While the foreground app owns input, sample only the current
        // physical right-button state. No application or keyboard hooks.
        internal static bool PhysicalRightButton()
        {
            return (GetAsyncKeyState(0x02) & 0x8000) != 0;
        }

        // The built-in player and test chart use their own WPF mouse events.
        internal void Attach(Window window)
        {
            window.PreviewMouseDown += delegate(object sender, MouseButtonEventArgs e)
            {
                if (e.ChangedButton != MouseButton.Right) return;
                e.Handled=true;
                window.CaptureMouse();
                SetDown(true);
            };
            window.PreviewMouseUp += delegate(object sender, MouseButtonEventArgs e)
            {
                if (e.ChangedButton != MouseButton.Right) return;
                e.Handled=true;
                SetDown(false);
                if (window.IsMouseCaptured) window.ReleaseMouseCapture();
            };
            window.LostMouseCapture += delegate { SetDown(false); };
            window.Deactivated += delegate { SetDown(false); };
            window.Closed += delegate { SetDown(false); };
        }
    }
}
