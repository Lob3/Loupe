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
            var dir = Path.Combine(Directory.GetCurrentDirectory(),"build",Guid.NewGuid().ToString("N"));
            string old = Path.Combine(dir,"legacy");
            Directory.CreateDirectory(old);
            File.WriteAllLines(Path.Combine(old,"settings.ini"),new[]{"Loupe 1","264","224","4","-8","28","119","0",""});
            var migration=new Preferences(old);
            Check(migration.Lens.FullScreen && migration.Zoom==4 && migration.Rectangular.Width==264 &&
                  migration.Rectangular.Height==224 && migration.Rectangular.X==4,"preserves earlier rectangle fit");
            File.WriteAllLines(Path.Combine(old,"settings.ini"),new[]{"Loupe 2","264","224","4","-8","28","119","0","1","296","8","-12","11",""});
            migration=new Preferences(old);
            Check(migration.Lens.FullScreen && migration.Zoom==2.75 && migration.Circular.Width==296 && migration.Circular.Y==-12,"v1.1 fits and zoom restored");
            File.WriteAllLines(Path.Combine(old,"settings.ini"),new[]{"Loupe 3","264","224","4","-8","28","119","0","1","296","8","-12","10","600","-8","4","Display2"});
            migration=new Preferences(old);
            Check(migration.Lens.FullScreen && !migration.Full.KeepEdges && migration.Zoom==2.5 && migration.DisplayName=="Display2"
                  && migration.Hotkey.Code==119 && migration.Large.Width==600 && migration.Large.X==-8 && migration.Circular.Y==-12
                  && migration.Rectangular.X==4,"v1.3 starts in full screen and keeps earlier fits, display, zoom and key");
            bool rightHeld = false;
            var app = new App(dir,delegate { return rightHeld; });
            var w = app.MainWindow;
            w.ShowActivated = false;
            w.Show(); Pump(220);
            IntPtr hwnd = new WindowInteropHelper(w).Handle;
            Console.WriteLine("Dimensions {0} × {1} at {2}",w.ActualWidth,w.ActualHeight, Screen.PrimaryScreen.Bounds);
            Render((FrameworkElement)w.Content,"Controls");
            var zoom=app.Get<Slider>("Magnification");
            Check(app.Options.Lens.FullScreen && !app.Options.Lens.KeepEdges && app.Preview.FrameView.HasValue
                  && app.Get<RadioButton>("Uniform").IsChecked==true && app.Get<Panel>("Sliders").Visibility==Visibility.Collapsed
                  && app.Get<Button>("Fit").Visibility==Visibility.Collapsed,"full screen replaces the inset by default");
            zoom.Value=2.5;
            Render((FrameworkElement)w.Content,"Uniform");
            app.Get<RadioButton>("KeepEdges").IsChecked=true;
            Check(app.Options.Full.KeepEdges && app.Preview.FrameView.Value.ScreenTiles.Length>1,"keep edges control changes preview");
            Render((FrameworkElement)w.Content,"KeepEdges");
            Check(app.Options.Save(),"save full screen");
            var edges=new Preferences(dir);
            Check(edges.Lens.FullScreen && edges.Lens.KeepEdges && edges.Zoom==2.5,"full screen choice and zoom restored");
            app.Get<RadioButton>("Uniform").IsChecked=true;
            Check(!app.Options.Full.KeepEdges && app.Preview.FrameView.Value.ScreenTiles.Length==1,"back to uniform zoom");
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
            Click(app,"Normal"); Check(!app.Preview.Magnified,"normal preview");
            Click(app,"Zoom"); Check(app.Preview.Magnified,"magnified preview");
            zoom.Value=2.75;
            Check(app.Options.Zoom==2.75 && app.Preview.Factor==2.75,"fractional zoom to preview");
            Click(app,"Large");
            Check(app.Options.Lens.Large && app.Options.Lens.Width==524 && app.Preview.Large && !app.Preview.FrameView.HasValue
                  && app.Get<Button>("Fit").Visibility==Visibility.Visible,"large circle and fitting tools still available");
            var width = (Slider)((Grid)app.Get<Panel>("Sliders").Children[0]).Children[1];
            width.Value=536;
            Check(app.Options.Lens.Radius==268 && app.Options.Lens.Height==536,"large diameter adjustment");
            Click(app,"Round");
            Check(!app.Options.Lens.Large && app.Options.Lens.Width==280,"original round sight");
            width.Value=288;
            Check(app.Options.Lens.Width==288 && app.Options.Lens.Height==288 && app.Options.Lens.Radius==144,"diameter slider keeps circle");
            Click(app,"Box");
            Check(!app.Options.Lens.Circle && app.Options.Lens.Width==240 && app.Options.Lens.Height==200 && app.Options.Zoom==2.75,"original rectangular sight");
            width.Value=264;
            Render((FrameworkElement)w.Content,"Box");
            Click(app,"Round");
            Check(app.Options.Lens.Width==288,"independent fits");
            Click(app,"Bind"); Press(w,Key.F17);
            Check(app.ShortcutKey.Registered==system && app.Options.Hotkey.Code==0x80,"rebind to F17");
            var p = new Preferences(dir);
            Check(p.Lens.Width==288 && p.Large.Width==536 && p.Rectangular.Width==264 && p.Zoom==2.75 && p.Hotkey.Code==0x80,"settings round trip");
            Click(app,"Defaults"); Check(app.Options.Lens.Width==280 && app.Options.Zoom==2.75,"reset fit only");
            Click(app,"Large"); Click(app,"Defaults");
            Check(app.Options.Lens.Width==524 && width.Value==524 && app.Preview.Large,"reset large fit");
            Click(app,"FullScreen");
            Check(app.Options.Lens.FullScreen && app.Preview.FrameView.HasValue,"back to full screen");
            zoom.Value=4;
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
            Check(app.Control.Enabled && !app.Live.Active,"master on alone does not zoom");
            HoldMouse(full,true); Pump(160);
            Check(app.Live.Active,"test overlay on while held");
            Check(GetForegroundWindow() != hwnd,"main controls stay in background");
            HoldMouse(full,false); Pump(60);
            Check(!app.Live.Active && app.Control.Enabled,"release ends zoom only");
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
            var card = new Window { Width=420,Height=350,WindowStartupLocation=WindowStartupLocation.CenterScreen,WindowStyle=WindowStyle.None,
                                    Topmost=true,Content=new Chart { Full=true } };
            card.Show(); Pump(140);
            rightHeld=true; Pump(120);
            Check(app.Live.Active,"desktop hold with injected button state");
            rightHeld=false; Pump(100);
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
                var clip = new Clip(args[0],b,Preferences.Expanded(),Shortcut.Default,local);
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
                Check(local.Enabled && !clip.Magnified,"local F8 arms without zoom");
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
                    var movie = new Clip(args[0],b,lens,Shortcut.Default,held);
                    movie.Show();
                    for(int i=0; i<60 && !movie.Ready && movie.Error==null; i++) Pump(100);
                    Check(movie.Ready, "full screen clip opened "+movie.Error);
                    Pump(280);
                    var handle = new WindowInteropHelper(movie).Handle;
                    Press(movie,Key.F8);
                    HoldMouse(movie,true); Pump(220);
                    Check(movie.Magnified && (!hd || (OverlayCheck.CheckPatch(pt,ink,50,handle)
                          && OverlayCheck.CheckEdges(b,handle,keep))),keep ? "clip keeps all edges" : "uniform clip fills screen");
                    Press(movie,Key.Space); Pump(100);
                    HoldMouse(movie,false); Pump(140);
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

