using System;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Input;
using System.Runtime.InteropServices;
using System.Linq;
using Loupe;
using Screen = System.Windows.Forms.Screen;

class AppCheck
{
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr wnd, int msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr window, int id, uint mods, uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr window, int id);

    static void Check(bool ok,string name)
    {
        if (!ok) throw new Exception("FAIL "+name);
        Console.WriteLine("PASS "+name);
    }
    static void Pump(int ms)
    {
        DispatcherFrame frame = new DispatcherFrame();
        DispatcherTimer delay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        delay.Tick += delegate { delay.Stop(); frame.Continue=false; };
        delay.Start(); Dispatcher.PushFrame(frame);
    }
    static void Render(FrameworkElement panel,string name)
    {
        panel.UpdateLayout();
        var b = new RenderTargetBitmap((int)panel.ActualWidth,(int)panel.ActualHeight,96,96,PixelFormats.Pbgra32);
        b.Render(panel);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(b));
        using(var file = File.Create("build\\"+name+".png")) encoder.Save(file);
    }
    static void Click(App app,string name)
    {
        app.Get<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
    static void Press(Window window,Key key)
    {
        var args = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window), Environment.TickCount, key);
        args.RoutedEvent = Keyboard.PreviewKeyDownEvent;
        window.RaiseEvent(args);
    }
    static void HoldMouse(Window window,bool down)
    {
        var args = new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Right);
        args.RoutedEvent = down ? UIElement.PreviewMouseDownEvent : UIElement.PreviewMouseUpEvent;
        window.RaiseEvent(args);
    }

    [STAThread]
    public static int Main(string[] args)
    {
        try
        {
            var ui = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            bool smooth=ScaleTransition.ScaleAt(0,4)==1 && ScaleTransition.ScaleAt(.5,4)==2
                && ScaleTransition.ScaleAt(1,4)==4;
            for (int tick=1;tick<=100;tick++)
            {
                double t=tick/100.0;
                double value=ScaleTransition.ScaleAt(t,8);
                smooth &= value>ScaleTransition.ScaleAt(t-.01,8)
                    && Math.Abs(value*ScaleTransition.ScaleAt(1-t,8)-8)<.000001;
            }
            Check(smooth,"smooth monotone scale, symmetric motion and exact endpoints");
            var dir = Path.Combine(Directory.GetCurrentDirectory(),"build",Guid.NewGuid().ToString("N"));
            string old = Path.Combine(dir,"legacy");
            Directory.CreateDirectory(old);
            File.WriteAllLines(Path.Combine(old,"settings.ini"),new[]{"Loupe 1","264","224","4","-8","28","119","0",""});
            var migration=new Preferences(old);
            Check(migration.Lens.FullScreen && migration.Magnification==4 && migration.Rectangular.Width==264 &&
                  migration.Rectangular.Height==224 && migration.Rectangular.X==4,"preserves earlier rectangle fit");
            File.WriteAllLines(Path.Combine(old,"settings.ini"),new[]{"Loupe 2","264","224","4","-8","28","119","0","1","296","8","-12","11",""});
            migration=new Preferences(old);
            Check(migration.Lens.FullScreen && migration.Magnification==2.75 && migration.Circular.Width==296 && migration.Circular.Y==-12,"v1.1 fits and scale restored");
            File.WriteAllLines(Path.Combine(old,"settings.ini"),new[]{"Loupe 3","264","224","4","-8","28","119","0","1","296","8","-12","10","600","-8","4","Display2"});
            migration=new Preferences(old);
            Check(migration.Lens.FullScreen && !migration.Full.KeepEdges && migration.Magnification==2.5 && migration.DisplayName=="Display2"
                  && migration.Hotkey.Code==119 && migration.Large.Width==600 && migration.Large.X==-8 && migration.Circular.Y==-12
                  && migration.Rectangular.X==4,"v1.3 starts in full screen and keeps earlier fits, display, scale and key");
            File.WriteAllLines(Path.Combine(old,"settings.ini"),new[]{"Loupe 4","240","200","0","-8","28","119","0","3","280","0","0","8","524","0","0","1","Display5"});
            migration=new Preferences(old);
            Check(migration.Lens.KeepEdges && migration.Magnification==2 && migration.DisplayName=="Display5"
                  && migration.TransitionMs==350,"v1.4 keeps settings and gains the default transition");
            bool rightHeld = false;
            var app = new App(dir,delegate { return rightHeld; });
            var w = app.MainWindow;
            w.ShowActivated = false;
            w.Show(); Pump(220);
            IntPtr hwnd = new WindowInteropHelper(w).Handle;
            Console.WriteLine("Dimensions {0} × {1} at {2}",w.ActualWidth,w.ActualHeight, Screen.PrimaryScreen.Bounds);
            Render((FrameworkElement)w.Content,"Controls");
            var scaleSlider=app.Get<Slider>("Magnification");
            var duration=app.Get<Slider>("Transition");
            Check(duration.Value==350 && app.Get<TextBlock>("TransitionValue").Text=="350 ms","default transition readout");
            Check(System.Windows.Automation.AutomationProperties.GetName(scaleSlider)=="Scale"
                  && System.Windows.Automation.AutomationProperties.GetName(app.Get<RadioButton>("Uniform"))=="Uniform scale"
                  && app.Get<TextBlock>("Status").Text=="Loupe off","initial labels and accessible controls");
            Check(app.Options.Lens.FullScreen && !app.Options.Lens.KeepEdges && app.Preview.FrameView.HasValue
                  && app.Get<RadioButton>("Uniform").IsChecked==true && app.Get<Panel>("Sliders").Visibility==Visibility.Collapsed
                  && app.Get<Button>("Fit").Visibility==Visibility.Collapsed,"full screen replaces the inset by default");
            scaleSlider.Value=2.5;
            Check(app.Get<TextBlock>("ScaleValue").Text==2.5.ToString("0.##")+"×"
                  && app.Get<Button>("MagnifiedPreview").Content.ToString()==app.Get<TextBlock>("ScaleValue").Text,
                  "scale readout and preview agree");
            Render((FrameworkElement)w.Content,"Uniform");
            app.Get<RadioButton>("KeepEdges").IsChecked=true;
            Check(app.Options.Full.KeepEdges && app.Preview.FrameView.Value.ScreenTiles.Length>1,"keep edges control changes preview");
            Render((FrameworkElement)w.Content,"KeepEdges");
            duration.Value=450;
            Check(app.Options.Save(),"save full screen");
            var edges=new Preferences(dir);
            Check(edges.Lens.FullScreen && edges.Lens.KeepEdges && edges.Magnification==2.5,"full screen choice and scale restored");
            Check(edges.TransitionMs==450 && app.Get<TextBlock>("TransitionValue").Text=="450 ms","transition time saved and restored");
            app.Get<RadioButton>("Uniform").IsChecked=true;
            Check(!app.Options.Full.KeepEdges && app.Preview.FrameView.Value.ScreenTiles.Length==1,"back to uniform scale");
            foreach(bool keep in new[]{false,true})
            {
                var preview = new Chart { Magnified=true, FrameView=FullFrame.Create(new System.Drawing.Rectangle(0,0,1920,1080),2.5,keep) };
                preview.Measure(new Size(1920,1080)); preview.Arrange(new Rect(0,0,1920,1080));
                Render(preview,keep ? "EdgesPreview" : "UniformPreview");
            }
            var visual=new Chart { Full=true, Magnified=true, Large=true, LensWidth=524, LensHeight=524, OffsetY=0, Radius=262, Factor=4 };
            visual.Measure(new Size(1920,1080)); visual.Arrange(new Rect(0,0,1920,1080));
            Render(visual,"PixelTest");
            if(args.Length>0 && args[0]=="render") { w.Close(); return 0; }
            bool system = app.ShortcutKey.Registered;
            if (system) Check(!RegisterHotKey(hwnd,918,0,(uint)app.Options.Hotkey.Code),"hotkey reserved");
            else
            {
                Console.WriteLine("SKIP system-wide registration, Windows error " + app.ShortcutKey.Error);
                Check(app.ShortcutKey.LocalOnly && app.Get<Button>("Power").IsEnabled,"local test fallback");
            }
            Check(!app.Control.Enabled && !app.Live.Active,"master off at launch");
            Click(app,"Normal"); Pump(140);
            Check(app.Preview.Factor>1 && app.Preview.Factor<2.5,"preview passes through an intermediate scale");
            Pump(400); Check(!app.Preview.Magnified,"normal preview");
            duration.Value=0;
            Click(app,"MagnifiedPreview");
            Check(app.Preview.Magnified && app.Preview.Factor==2.5 && app.Get<TextBlock>("TransitionValue").Text=="Instant","instant option");
            duration.Value=450;
            scaleSlider.Value=2.75;
            Check(app.Options.Magnification==2.75 && app.Preview.Factor==2.75,"fractional scale in preview");
            Click(app,"Large");
            Check(app.Options.Lens.Large && app.Options.Lens.Width==524 && app.Preview.Large && !app.Preview.FrameView.HasValue
                  && app.Get<Button>("Fit").Visibility==Visibility.Visible,"large circle and fitting tools still available");
            var width = (Slider)((Grid)app.Get<Panel>("Sliders").Children[0]).Children[1];
            width.Value=536;
            Check(app.Options.Lens.Radius==268 && app.Options.Lens.Height==536,"large diameter adjustment");
            Click(app,"Round");
            Check(!app.Options.Lens.Large && app.Options.Lens.Width==280,"original round lens");
            width.Value=288;
            Check(app.Options.Lens.Width==288 && app.Options.Lens.Height==288 && app.Options.Lens.Radius==144,"diameter slider keeps circle");
            Click(app,"Box");
            Check(!app.Options.Lens.Circle && app.Options.Lens.Width==240 && app.Options.Lens.Height==200 && app.Options.Magnification==2.75,"original rectangular lens");
            width.Value=264;
            Render((FrameworkElement)w.Content,"Box");
            Click(app,"Round");
            Check(app.Options.Lens.Width==288,"independent fits");
            Click(app,"Bind"); Press(w,Key.F17);
            Check(app.ShortcutKey.Registered==system && app.Options.Hotkey.Code==0x80,"rebind to F17");
            var p = new Preferences(dir);
            Check(p.Lens.Width==288 && p.Large.Width==536 && p.Rectangular.Width==264 && p.Magnification==2.75 && p.Hotkey.Code==0x80,"settings round trip");
            Click(app,"Defaults"); Check(app.Options.Lens.Width==280 && app.Options.Magnification==2.75,"reset fit only");
            Click(app,"Large"); Click(app,"Defaults");
            Check(app.Options.Lens.Width==524 && width.Value==524 && app.Preview.Large,"reset large fit");
            Click(app,"FullScreen");
            Check(app.Options.Lens.FullScreen && app.Preview.FrameView.HasValue,"back to full screen");
            scaleSlider.Value=4;
            app.Test(); Pump(300);
            Window full=app.TestWindow;
            Check(full.IsVisible && !w.IsVisible,"fullscreen test with controls hidden");
            Check(full.ActualWidth>500 && full.ActualHeight>320,"fullscreen real size");
            // Only post the registered message to this test window. No simulated
            // keystrokes are sent to the desktop or other processes.
            Action master = delegate
            {
                if (system) PostMessage(hwnd,0x312,new IntPtr(GlobalKey.Id),new IntPtr(0x800000));
                else Press(full,Key.F17);
                Pump(60);
            };
            HoldMouse(full,true); Pump(40);
            Check(!app.Live.Active,"right mouse ignored with master off");
            HoldMouse(full,false); master();
            Check(app.Control.Enabled && !app.Live.Active,"master switch alone leaves the original view");
            Check(app.Get<TextBlock>("Status").Text=="Loupe on","ready status");
            HoldMouse(full,true); Pump(160);
            Check(app.Live.Active && app.Live.Scale>1 && app.Live.Scale<4,"fullscreen passes through intermediate scales");
            Check(app.Get<TextBlock>("Status").Text=="Magnifying at 4×","active status shows selected scale");
            Check(GetForegroundWindow() != hwnd,"main controls stay in background");
            double rising=app.Live.Scale;
            HoldMouse(full,false);
            Check(app.Live.Scale==rising,"releasing early keeps the current frame");
            Pump(65);
            double falling=app.Live.Scale;
            Check(falling>1 && falling<rising,"short tap smoothly reverses");
            HoldMouse(full,true);
            Check(app.Live.Scale==falling,"pressing again resumes without jumping");
            Pump(520); Check(app.Live.Scale==4,"held view reaches precisely 4×");
            HoldMouse(full,false); Pump(160);
            Check(app.Live.Scale>1 && app.Live.Scale<4,"gradual return to original scale");
            Pump(390);
            Check(!app.Live.Active && app.Control.Enabled,"release restores 1× with Loupe enabled");
            HoldMouse(full,true); Pump(60); master();
            Check(!app.Live.Active && !app.Control.Enabled,"master off during hold");
            HoldMouse(full,false);
            Press(full,Key.Escape); Pump(130);
            Check(app.TestWindow == null && w.IsVisible,"Esc restores controls");
            Click(app,"Large");
            var timer = new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(250) };
            bool editorOK = false;
            timer.Tick += delegate
            {
                timer.Stop();
                var fit = ui.Windows.OfType<Fit>().First();
                editorOK = fit.ActualWidth > 500 && fit.ActualHeight > 320;
                Render((FrameworkElement)fit.Content,"Fit");
                Press(fit,Key.Right); Press(fit,Key.Enter);
            };
            timer.Start(); Click(app,"Fit"); Pump(140);
            Check(editorOK && app.Options.Lens.X==4 && app.ShortcutKey.Registered==system,"fitting tool applies nudge and restores key");
            Click(app,"Ready"); Pump(100);
            Check(w.WindowState==WindowState.Minimized && app.ShortcutKey.Registered==system && app.Control.Enabled,"enable and minimise");
            var card = new Window { Width=860,Height=760,WindowStartupLocation=WindowStartupLocation.CenterScreen,WindowStyle=WindowStyle.None,
                                    Topmost=true,Content=new Chart { Full=true } };
            card.Show(); Pump(140);
            rightHeld=true; Pump(120);
            Check(app.Live.Active && app.Live.Scale>1 && app.Live.Scale<4,"desktop lens gradually enlarges with controls minimised");
            Pump(420);
            Check(app.Live.Scale==4,"desktop lens reaches final scale");
            rightHeld=false; Pump(560);
            Check(!app.Live.Active && app.Control.Enabled,"desktop release");
            rightHeld=true; Pump(100); app.Toggle(); Pump(60);
            Check(!app.Live.Active && !app.Control.Enabled,"desktop switch off while held");
            rightHeld=false;
            card.Close();
            if (args.Length>0 && File.Exists(args[0]))
            {
                app.ShortcutKey.Dispose();
                var b = Screen.PrimaryScreen.Bounds;
                var local = new Hold();
                var clip = new Clip(args[0],b,Preferences.Expanded(),Shortcut.Default,local,0);
                clip.Show();
                for(int i=0; i<60 && !clip.Ready && clip.Error==null;i++) Pump(100);
                Check(clip.Ready, "clip opened " + clip.Error);
                Pump(410);
                var pt = new System.Drawing.Point(b.Left+b.Width/2,b.Top+b.Height/2);
                var ink = System.Drawing.Color.FromArgb(181,236,112);
                bool hd = b.Width==1920 && b.Height==1080;
                IntPtr videoWindow = new WindowInteropHelper(clip).Handle;
                if (hd) Check(OverlayCheck.CheckPatch(pt,ink,20,videoWindow),"1x playback");
                Press(clip,Key.F8); Pump(40);
                Check(local.Enabled && !clip.Magnified,"local F8 enables Loupe at 1×");
                HoldMouse(clip,true); Pump(160);
                Check(clip.Magnified,"clip right hold");
                if(hd) Check(OverlayCheck.CheckExpanded(pt,ink,videoWindow),"4x borderless playback");
                Press(clip,Key.Space); Pump(110);
                HoldMouse(clip,false); Pump(120);
                Check(!clip.Magnified && local.Enabled,"clip release");
                HoldMouse(clip,true); Pump(80);
                Press(clip,Key.F8); Pump(150);
                Check(!local.Enabled && !clip.Magnified,"local F8 off during hold");
                HoldMouse(clip,false);
                if(hd) Check(OverlayCheck.CheckPatch(pt,ink,20,videoWindow),"1x paused");
                timer.Start(); Press(clip,Key.F); Pump(120);
                Check(clip.Adjusted && !clip.Magnified,"fit directly on paused video");
                Press(clip,Key.Escape); Check(!clip.IsVisible,"Esc closes clip");
                foreach (bool keep in new[]{false,true})
                {
                    var lens = new Lens { FullScreen=true, KeepEdges=keep, Factor=2.5 };
                    var held = new Hold();
                    var movie = new Clip(args[0],b,lens,Shortcut.Default,held,450);
                    movie.Show();
                    for(int i=0; i<60 && !movie.Ready && movie.Error==null; i++) Pump(100);
                    Check(movie.Ready, "full screen clip opened "+movie.Error);
                    Pump(280);
                    var handle = new WindowInteropHelper(movie).Handle;
                    Press(movie,Key.F8);
                    HoldMouse(movie,true); Pump(150);
                    Check(movie.CurrentScale>1 && movie.CurrentScale<2.5,"clip passes through intermediate scale");
                    Pump(420);
                    Check(movie.Magnified && (!hd || (OverlayCheck.CheckPatch(pt,ink,50,handle)
                          && OverlayCheck.CheckEdges(b,handle,keep))),keep ? "clip keeps all edges" : "uniform clip fills screen");
                    Press(movie,Key.Space); Pump(100);
                    HoldMouse(movie,false); Pump(140);
                    Check(movie.CurrentScale>1 && movie.CurrentScale<2.5,"paused clip returns gradually");
                    Pump(430);
                    Check(!movie.Magnified && (!hd || (OverlayCheck.CheckPatch(pt,ink,20,handle)
                        && OverlayCheck.CheckEdges(b,handle,true))),"full screen release restores paused image");
                    Press(movie,Key.Escape);
                }
            }
            w.Close();
            Check(!app.ShortcutKey.Registered && !app.Live.Active,"clean shutdown");
            ui.Shutdown(); return 0;
        }
        catch(Exception ex) { Console.WriteLine(ex); return 1; }
    }
}

