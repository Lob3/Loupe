using System;
using System.IO;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Input;

namespace Loupe
{
    internal struct Shortcut
    {
        internal int Code;
        internal ModifierKeys Modifiers;
        internal Shortcut(Key key, ModifierKeys modifiers) { Code = KeyInterop.VirtualKeyFromKey(key); Modifiers = modifiers; }
        internal static Shortcut Default { get { return new Shortcut(Key.F8, ModifierKeys.None); } }
        internal bool Usable
        {
            get
            {
                // Never reserve bare typing keys or Windows shortcuts. F12 is
                // reserved by Windows. Modifier values match MOD_ALT/CONTROL/SHIFT.
                if (((int)Modifiers & ~7) != 0 || Code == 0x7b) return false;
                if (Code >= 0x70 && Code <= 0x87) return true;
                if ((Modifiers & (ModifierKeys.Control | ModifierKeys.Alt)) == 0) return false;
                return (Code >= 0x30 && Code <= 0x39) || (Code >= 0x41 && Code <= 0x5a) ||
                       (Code >= 0x60 && Code <= 0x69) || Code == 0x20 || Code == 0x2d || Code == 0x24 || Code == 0x23;
            }
        }
        public override string ToString()
        {
            return ((Modifiers & ModifierKeys.Control) != 0 ? "Ctrl + " : "") +
                   ((Modifiers & ModifierKeys.Alt) != 0 ? "Alt + " : "") +
                   ((Modifiers & ModifierKeys.Shift) != 0 ? "Shift + " : "") +
                   ((Code >= 0x30 && Code <= 0x39) ? ((char)Code).ToString() : KeyInterop.KeyFromVirtualKey(Code).ToString());
        }
    }

    internal sealed class Preferences
    {
        internal static Lens Round()
        {
            return new Lens { Width=280, Height=280, Radius=140, Circle=true, X=0, Y=0 };
        }
        internal static Lens Expanded()
        {
            return new Lens { Width=524, Height=524, Radius=262, Circle=true, Large=true, X=0, Y=0 };
        }
        internal Lens Circular = Round(), Rectangular = new Lens(), Large = Expanded();
        internal readonly Lens Full = new Lens { FullScreen=true };
        internal const int FullPreset = 3;
        internal const int DefaultTransitionMs = 350;
        internal int TransitionMs = DefaultTransitionMs;
        internal int Preset = FullPreset;
        internal bool UseCircle { get { return Preset==1; } }
        internal Lens Lens { get { return Preset==FullPreset ? Full : Preset==2 ? Large : UseCircle ? Circular : Rectangular; } }
        internal double Magnification
        {
            get { return Lens.Factor; }
            set { Full.Factor=Large.Factor=Circular.Factor=Rectangular.Factor=Math.Round(Math.Min(8,Math.Max(1,value))*4)/4; }
        }
        internal void ResetFit()
        {
            double factor=Magnification;
            if (Preset==FullPreset) return;
            if (Preset==2) Large=Expanded();
            else if (UseCircle) Circular=Round();
            else Rectangular=new Lens();
            Magnification=factor;
        }
        internal Shortcut Hotkey = Shortcut.Default;
        internal string DisplayName = "";
        readonly string file;
        internal Preferences(string directory)
        {
            file = Path.Combine(directory, "settings.ini");
            if (!File.Exists(file)) return;
            try
            {
                var s = File.ReadAllLines(file);
                bool legacy = s.Length == 9 && s[0] == "Loupe 1";
                bool prior = s.Length==14 && s[0]=="Loupe 2";
                bool previous = s.Length==17 && s[0]=="Loupe 3";
                bool hasFullScreen = s.Length==18 && s[0]=="Loupe 4";
                bool hasTransition = s.Length==19 && s[0]=="Loupe 5";
                if (!legacy && !prior && !previous && !hasFullScreen && !hasTransition) return;
                int[] n = new int[s.Length-2];
                for (int i=0; i<n.Length; i++) if (!int.TryParse(s[i+1], NumberStyles.Integer, CultureInfo.InvariantCulture, out n[i])) return;
                Rectangular.Width = Lens.Clamp(n[0],80,480) / 8 * 8;
                Rectangular.Height = Lens.Clamp(n[1],80,400) / 8 * 8;
                Rectangular.X = Lens.Clamp(n[2],-96,96) / 4 * 4;
                Rectangular.Y = Lens.Clamp(n[3],-96,96) / 4 * 4;
                Rectangular.Radius = Lens.Clamp(n[4],0,80);
                var key = new Shortcut { Code = n[5], Modifiers = (ModifierKeys)n[6] };
                if (key.Usable) Hotkey = key;
                DisplayName = s[s.Length-1];
                if (!legacy)
                {
                    Circular.Width=Circular.Height=Lens.Clamp(n[8],80,400)/8*8;
                    Circular.Radius=Circular.Width/2;
                    Circular.X=Lens.Clamp(n[9],-96,96)/4*4;
                    Circular.Y=Lens.Clamp(n[10],-96,96)/4*4;
                    Magnification=n[11]/4.0;
                    if (!prior)
                    {
                        Large.Width=Large.Height=Lens.Clamp(n[12],Lens.LargeMin,Lens.LargeMax)/4*4;
                        Large.Radius=Large.Width/2;
                        Large.X=Lens.Clamp(n[13],-96,96)/4*4;
                        Large.Y=Lens.Clamp(n[14],-96,96)/4*4;
                        // Start older installations in full screen once. Keep
                        // every saved fit, shortcut, monitor and magnification.
                        if (hasFullScreen || hasTransition)
                        {
                            Preset=Lens.Clamp(n[7],0,FullPreset);
                            Full.KeepEdges=n[15]==1;
                            if (hasTransition) TransitionMs=Lens.Clamp(n[16],0,1000)/50*50;
                        }
                    }
                }
            }
            catch(IOException) { }
            catch(UnauthorizedAccessException) { }
        }
        internal bool Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                int[] n = { Rectangular.Width, Rectangular.Height, Rectangular.X, Rectangular.Y, Rectangular.Radius,
                    Hotkey.Code, (int)Hotkey.Modifiers, Preset, Circular.Width, Circular.X, Circular.Y, (int)Math.Round(Magnification*4),
                    Large.Width,Large.X,Large.Y,Full.KeepEdges ? 1 : 0,TransitionMs };
                string[] lines = new string[n.Length+2];
                lines[0]="Loupe 5";
                lines[lines.Length-1]=DisplayName;
                for(int i=0; i<n.Length; i++) lines[i+1] = n[i].ToString(CultureInfo.InvariantCulture);
                File.WriteAllLines(file + ".tmp",lines);
                if (File.Exists(file)) File.Replace(file + ".tmp",file,null);
                else File.Move(file + ".tmp",file);
                return true;
            }
            catch(IOException) { return false; }
            catch(UnauthorizedAccessException) { return false; }
        }
    }

    internal sealed class GlobalKey : IDisposable
    {
        [DllImport("user32.dll", SetLastError=true)] static extern bool RegisterHotKey(IntPtr hwnd, int id, uint mods, uint code);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        internal const int Id = 0x4c50;
        readonly IntPtr window;
        internal bool Registered {get; private set;}
        internal int Error {get; private set;}
        internal bool LocalOnly {get { return Error == 5; }}
        internal GlobalKey(IntPtr window) { this.window = window; }
        internal bool Attach(Shortcut key)
        {
            Dispose();
            Registered = key.Usable && RegisterHotKey(window, Id, (uint)key.Modifiers | 0x4000, (uint)key.Code);
            Error = Registered ? 0 : (key.Usable ? Marshal.GetLastWin32Error() : 87);
            return Registered;
        }
        public void Dispose()
        {
            if (Registered) UnregisterHotKey(window,Id);
            Registered = false;
        }
    }
}
