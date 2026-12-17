using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Markup;
using System.Windows.Threading;
using Screen = System.Windows.Forms.Screen;
using RectI = System.Drawing.Rectangle;

[assembly:AssemblyTitle("Loupe")]
[assembly:AssemblyDescription("Full-screen video magnifier")]
[assembly:AssemblyProduct("Loupe")]
[assembly:AssemblyVersion("1.4.1.0")]

namespace Loupe
{
    internal sealed class App
    {
        [DllImport("user32.dll",SetLastError=true)] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        internal readonly Window MainWindow;
        internal readonly Preferences Options;
        internal readonly Overlay Live = new Overlay();
        internal readonly Chart Preview = new Chart { Magnified = true };
        internal GlobalKey ShortcutKey;
        readonly Slider[] sliders = new Slider[5];
        readonly TextBlock[] labels = new TextBlock[5];
        internal readonly Hold Control = new Hold();
        readonly ScaleTransition liveMotion, previewMotion;
        RectI liveBounds, previewBounds;
        readonly DispatcherTimer mouse = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(12) };
        readonly Func<bool> rightButton;
        readonly DispatcherTimer save = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        internal Window TestWindow;
        bool rebinding, syncing, fitting, closed;
        TextBlock testHint;
        readonly Brush lime, soft;
        Screen Monitor { get { return Screen.AllScreens.FirstOrDefault(s => s.DeviceName == Options.DisplayName) ?? Screen.PrimaryScreen; } }
        internal T Get<T>(string name) where T:FrameworkElement { return (T)MainWindow.FindName(name); }
        static Brush BrushOf(string color) { var b = (SolidColorBrush)new BrushConverter().ConvertFromString(color); b.Freeze(); return b; }
        void Connect(string name, Action action) { Get<Button>(name).Click += delegate { action(); }; }

        internal App(string directory, Func<bool> buttonState = null)
        {
            rightButton = buttonState ?? Hold.PhysicalRightButton;
            Options = new Preferences(directory);
            liveMotion = new ScaleTransition(RenderLive);
            previewMotion = new ScaleTransition(RenderPreview);
            using (Stream xaml = Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml"))
                MainWindow = (Window)XamlReader.Load(xaml);
            MainWindow.Width = Math.Min(828,Math.Min(SystemParameters.WorkArea.Width - 16,(SystemParameters.WorkArea.Height - 16)*828/584));
            MainWindow.Height = Math.Round(MainWindow.Width * 584/828);
            lime = (Brush)MainWindow.FindResource("Lime");
            soft = (Brush)MainWindow.FindResource("Soft");
            Get<Border>("TitleBar").MouseLeftButtonDown += delegate(object s,MouseButtonEventArgs e)
            {
                if (e.LeftButton == MouseButtonState.Pressed) MainWindow.DragMove();
            };
            var host = Get<Grid>("ChartHost");
            host.Children.Add(Preview);
            host.SizeChanged += delegate { host.Clip = new RectangleGeometry(new Rect(host.RenderSize),10,10); };
            AddSlider(0,"Width",80,480,8);
            AddSlider(1,"Height",80,400,8);
            AddSlider(2,"Horizontal",-96,96,4);
            AddSlider(3,"Vertical",-96,96,4);
            AddSlider(4,"Corners",0,80,4);
            var magnification=Get<Slider>("Magnification");
            magnification.ValueChanged += delegate
            {
                if (syncing) return;
                Options.Magnification=magnification.Value;
                Changed();
            };
            var transition=Get<Slider>("Transition");
            transition.ValueChanged += delegate
            {
                if (syncing) return;
                Options.TransitionMs=(int)Math.Round(transition.Value/50)*50;
                ShowDuration();
                QueueSave();
            };
            Connect("FullScreen",delegate { Options.Preset=Preferences.FullPreset; Changed(); });
            Get<RadioButton>("Uniform").Checked += delegate { SetEdges(false); };
            Get<RadioButton>("KeepEdges").Checked += delegate { SetEdges(true); };
            Connect("Large",delegate { Options.Preset=2; Changed(); });
            Connect("Round",delegate { Options.Preset=1; Changed(); });
            Connect("Box",delegate { Options.Preset=0; Changed(); });
            Sync();
            Connect("Normal",delegate { SetPreview(false,true); });
            Connect("MagnifiedPreview",delegate { SetPreview(true,true); });
            Connect("Min",Minimise);
            Connect("Exit",MainWindow.Close);
            Connect("Ready",delegate { Control.SetEnabled(true); Minimise(); });
            Connect("Power",Toggle);
            Connect("Bind",BeginChange);
            Connect("Display",Displays);
            Connect("Test",Test);
            Connect("Fit",FitLens);
            Connect("Open",ChooseClip);
            MainWindow.AllowDrop=true;
            MainWindow.DragOver += delegate(object s,DragEventArgs e)
            {
                e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled = true;
            };
            MainWindow.Drop += delegate(object s,DragEventArgs e)
            {
                var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && files.Length > 0 && File.Exists(files[0])) Play(files[0]);
            };
            Connect("Defaults",delegate { Options.ResetFit(); Changed(); });
            Live.Failed += delegate(string message) { liveMotion.Stop(); State(); Hint(message,true); };
            Control.Changed += ApplyHold;
            mouse.Tick += delegate { ReadMouse(); };
            save.Tick += delegate { Save(); };
            MainWindow.SourceInitialized += Startup;
            MainWindow.PreviewKeyDown += Rebind;
            MainWindow.Deactivated += delegate { CancelChange(); ScheduleMouse(); };
            MainWindow.Activated += delegate { ScheduleMouse(); };
            MainWindow.StateChanged += delegate { ScheduleMouse(); };
            MainWindow.Closed += delegate
            {
                closed = true;
                mouse.Stop();
                liveMotion.Stop();
                previewMotion.Stop();
                Control.Changed-=ApplyHold;
                if(save.IsEnabled) Save();
                if(ShortcutKey != null) ShortcutKey.Dispose();
                Live.Dispose();
            };
        }

        void Startup(object sender,EventArgs e)
        {
            IntPtr hwnd = new WindowInteropHelper(MainWindow).Handle;
            int corners = 2;
            DwmSetWindowAttribute(hwnd,33,ref corners,4);
            HwndSource.FromHwnd(hwnd).AddHook(Message);
            ShortcutKey = new GlobalKey(hwnd);
            ShortcutKey.Attach(Options.Hotkey);
            State();
        }
        IntPtr Message(IntPtr window,int id,IntPtr wp,IntPtr lp,ref bool handled)
        {
            if (id == 0x312 && wp.ToInt32() == GlobalKey.Id)
            {
                handled = true;
                if (!closed && !rebinding && !fitting && ShortcutKey.Registered) Toggle();
            }
            if (id == 0x7e && !closed)
            {
                MainWindow.Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (closed) return;
                    PauseMouse();
                    if (TestWindow != null) TestWindow.Close();
                    Sync(); ScheduleMouse();
                }),DispatcherPriority.Background);
            }
            return IntPtr.Zero;
        }
        void AddSlider(int id,string text,int min,int max,int step)
        {
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(88) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
            row.Children.Add(new TextBlock { Text = text, Foreground = BrushOf("#C9CFCD"), VerticalAlignment = VerticalAlignment.Center });
            var slide = sliders[id] = new Slider { Minimum = min, Maximum = max, TickFrequency = step, SmallChange = step,
                 LargeChange = step*4, VerticalAlignment = VerticalAlignment.Center, Height = 28, Margin = new Thickness(0,0,8,0) };
            AutomationProperties.SetName(slide,text);
            slide.ToolTip = text + " in pixels at 1080p";
            Grid.SetColumn(slide,1);
            row.Children.Add(slide);
            var value = labels[id] = new TextBlock { FontFamily=new FontFamily("Consolas"), FontSize=13.5, HorizontalAlignment=HorizontalAlignment.Center,
                                                   VerticalAlignment=VerticalAlignment.Center, Foreground=BrushOf("#EDF1EF") };
            var chip = new Border { Child=value, Height=26, CornerRadius=new CornerRadius(5), Background=BrushOf("#262B2D"),
                                    ToolTip="Reference pixels at 1080p" };
            Grid.SetColumn(chip,2);
            row.Children.Add(chip);
            Get<Panel>("Sliders").Children.Add(row);
            slide.ValueChanged += delegate
            {
                if(syncing || Options.Lens.FullScreen) return;
                Lens l = Options.Lens;
                int number = (int)Math.Round(slide.Value);
                switch(id)
                {
                    case 0: l.Width = number; if (l.Circle) { l.Height=number; l.Radius=number/2; } break;
                    case 1: l.Height = number; break;
                    case 2: l.X = number; break;
                    case 3: l.Y = number; break;
                    case 4: l.Radius = number; break;
                }
                Changed();
            };
        }
        void Changed()
        {
            Sync(); QueueSave();
        }
        void ShowDuration()
        {
            Get<TextBlock>("TransitionValue").Text=Options.TransitionMs==0 ? "Instant" : Options.TransitionMs+" ms";
        }
        void SetEdges(bool keep)
        {
            if (syncing) return;
            Options.Full.KeepEdges=keep;
            Changed();
        }
        void Sync()
        {
            syncing = true;
            var display = Monitor;
            RectI b = display.Bounds;
            previewBounds=b;
            Get<TextBlock>("DisplayText").Text = "Display " + (Array.FindIndex(Screen.AllScreens,s => s.DeviceName == display.DeviceName)+1);
            Get<TextBlock>("Resolution").Text = b.Width + " × " + b.Height;
            Lens l = Options.Lens;
            Get<Slider>("Magnification").Value=Options.Magnification;
            Get<Slider>("Transition").Value=Options.TransitionMs;
            ShowDuration();
            Get<TextBlock>("ScaleValue").Text=FactorText;
            Get<Button>("MagnifiedPreview").Content=FactorText;
            Preview.Large=l.Large;
            Select("FullScreen",l.FullScreen);
            Select("Large",l.Large);
            Select("Round",l.Circle && !l.Large);
            Select("Box",!l.Circle && !l.FullScreen);
            Get<Panel>("Sliders").Visibility=Get<Button>("Fit").Visibility=Get<Button>("Defaults").Visibility=
                l.FullScreen ? Visibility.Collapsed : Visibility.Visible;
            Get<Panel>("FrameOptions").Visibility=l.FullScreen ? Visibility.Visible : Visibility.Collapsed;
            if (l.FullScreen)
            {
                Get<RadioButton>("Uniform").IsChecked=!l.KeepEdges;
                Get<RadioButton>("KeepEdges").IsChecked=l.KeepEdges;
                Get<TextBlock>("UniformHint").Text=Options.Magnification==1 ? "At 1× the entire picture is visible."
                    : "At "+FactorText+", the middle "+(100/Options.Magnification).ToString("0.#")+"% of the width and height fills the screen.";
                Get<TextBlock>("SizeText").Text=b.Width+" × "+b.Height+" px";
            }
            else
            {
                Preview.FrameView=null;
                SyncFit(l,b);
            }
            var tip=Get<TextBlock>("LensHint");
            bool low=Options.Magnification==1;
            tip.Text=low ? "Set Scale above 1× to enlarge the picture." : "Hold right-click to magnify. Release for 1×.";
            tip.Foreground=low?BrushOf("#FFBF82"):soft;
            syncing = false;
            SetPreview(true);
        }
        void SyncFit(Lens l,RectI b)
        {
            var items=Get<Panel>("Sliders").Children;
            Get<System.Windows.Controls.Primitives.UniformGrid>("Sliders").Rows=l.Circle?3:5;
            items[1].Visibility=items[4].Visibility=l.Circle?Visibility.Collapsed:Visibility.Visible;
            string dimension=l.Circle?"Diameter":"Width";
            ((TextBlock)((Grid)items[0]).Children[0]).Text=dimension;
            sliders[0].Minimum=l.Large?Lens.LargeMin:80;
            sliders[0].Maximum=l.Large?Lens.LargeMax:l.Circle?400:480;
            sliders[0].SmallChange=sliders[0].TickFrequency=l.Large?4:8;
            sliders[0].LargeChange=l.Large?16:32;
            sliders[0].ToolTip=dimension+" in pixels at 1080p";
            AutomationProperties.SetName(sliders[0],dimension);
            int x = Math.Min(96,l.Width/2-4), y = Math.Min(96,l.Height/2-4);
            l.X = Lens.Clamp(l.X,-x,x); l.Y = Lens.Clamp(l.Y,-y,y);
            sliders[2].Minimum=-x; sliders[2].Maximum=x;
            sliders[3].Minimum=-y; sliders[3].Maximum=y;
            int r = l.Circle ? l.Width/2 : Math.Min(80,Math.Min(l.Width,l.Height)/2);
            sliders[4].Maximum=r;
            l.Radius = l.Circle?r:Math.Min(r,l.Radius);
            int[] values = { l.Width,l.Height,l.X,l.Y,l.Radius };
            for(int i=0; i<5; i++)
            {
                sliders[i].Value = values[i];
                labels[i].Text = (i==2 || i==3) && values[i] > 0 ? "+" + values[i] : values[i].ToString();
            }
            var layout = l.On(b);
            double norm = 1080.0/b.Height;
            Preview.LensWidth = layout.Mask.Width*norm; Preview.LensHeight = layout.Mask.Height*norm;
            Preview.OffsetX = (layout.Mask.Left+layout.Mask.Width/2-b.Left-b.Width/2)*norm;
            Preview.OffsetY = (layout.Mask.Top+layout.Mask.Height/2-b.Top-b.Height/2)*norm;
            Preview.Radius = layout.Radius*norm;
            Get<TextBlock>("SizeText").Text = (l.Circle ? "Ø "+layout.Mask.Width : layout.Mask.Width+" × "+layout.Mask.Height)+" px";
        }
        void Displays()
        {
            ContextMenu menu = new ContextMenu { Background = BrushOf("#252A2C"), Foreground = Brushes.White, BorderBrush = BrushOf("#474E50"),
                                                 PlacementTarget = Get<Button>("Display"), Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
            int count = 0;
            foreach(Screen s in Screen.AllScreens)
            {
                Screen display = s;
                MenuItem item = new MenuItem { Header = "Display " + (++count) + "     " + s.Bounds.Width+" × "+s.Bounds.Height+(s.Primary?"     Main":""),
                    IsChecked = Monitor.DeviceName == s.DeviceName, Height=34, MinWidth=290, Foreground = Brushes.Black, Background=Brushes.White };
                item.Click += delegate { Options.DisplayName = display.DeviceName; Changed(); };
                menu.Items.Add(item);
            }
            menu.IsOpen = true;
        }
        string FactorText { get { return Options.Magnification.ToString("0.##")+"×"; } }
        void Select(string name,bool selected)
        {
            Button b=Get<Button>(name);
            b.Background=selected ? BrushOf("#374733") : Brushes.Transparent;
            b.Foreground=selected ? lime : soft;
        }
        void SetPreview(bool magnified,bool animate=false)
        {
            previewMotion.Move(magnified,Options.Magnification,animate ? Options.TransitionMs : 0);
            Select("Normal",!magnified);
            Select("MagnifiedPreview",magnified);
        }
        void RenderPreview(double scale)
        {
            Preview.Factor=scale;
            Preview.Magnified=scale>1;
            if (Options.Lens.FullScreen) Preview.FrameView=Options.Lens.On(previewBounds,scale);
        }

        void Hint(string text,bool warning)
        {
            Get<TextBlock>("Hint").Text = text;
            Get<TextBlock>("Hint").Foreground = warning ? BrushOf("#FFBF82") : soft;
        }
        void State()
        {
            if (closed || ShortcutKey==null) return;
            Get<TextBlock>("BindingText").Text = rebinding ? "…" : Options.Hotkey.ToString();
            Get<TextBlock>("KeyHeader").Text = rebinding ? "Press a new shortcut" : "Master switch";
            bool on=Control.Enabled;
            string state = !on ? "Loupe off" : !Live.Active ? "Loupe on"
                : Control.Requested ? "Magnifying at " + FactorText : "Returning to 1×";
            Get<TextBlock>("Status").Text=state;
            Get<TextBlock>("Status").Foreground=on?lime:soft;
            Get<Border>("SwitchTrack").Background=on?lime:BrushOf("#454C4D");
            var knob=Get<System.Windows.Shapes.Ellipse>("SwitchKnob");
            knob.HorizontalAlignment=on?HorizontalAlignment.Right:HorizontalAlignment.Left;
            knob.Fill=on?BrushOf("#16200E"):Brushes.White;
            Get<Button>("Power").IsEnabled=Get<Button>("Ready").IsEnabled=!rebinding;
            Get<TextBlock>("ReadyText").Text = on ? "Minimise for filming" : "Enable & minimise";
            if (!rebinding)
            {
                if (ShortcutKey.Registered) Hint("Turns Loupe on or off, even when minimised.",false);
                else if (ShortcutKey.LocalOnly) Hint("This shortcut only works inside Loupe. Use the switch above to turn it on.",true);
                else Hint("Shortcut unavailable. Select a new key.",true);
            }
            if (testHint != null)
            {
                ((Border)testHint.Parent).Visibility = Live.Active && Options.Lens.FullScreen ? Visibility.Hidden : Visibility.Visible;
                testHint.Text = state + "      /      " + Options.Hotkey + " on or off      /      Hold right-click for " + FactorText + "      /      Esc returns";
            }
        }
        void BeginChange()
        {
            if (rebinding) { CancelChange(); return; }
            PauseMouse();
            ShortcutKey.Dispose();
            rebinding=true; State();
            Hint("Use an F-key or Ctrl / Alt + a letter. Esc cancels.",false);
        }
        void CancelChange()
        {
            if (!rebinding || closed) return;
            rebinding=false;
            ShortcutKey.Attach(Options.Hotkey);
            State(); ScheduleMouse();
        }
        void Rebind(object sender, KeyEventArgs e)
        {
            if (!rebinding)
            {
                if (!ShortcutKey.Registered && !e.IsRepeat && Options.Hotkey.Modifiers==Keyboard.Modifiers &&
                    KeyInterop.VirtualKeyFromKey(e.Key==Key.System?e.SystemKey:e.Key)==Options.Hotkey.Code)
                {
                    e.Handled=true; Toggle();
                }
                return;
            }
            e.Handled = true;
            Key k = e.Key == Key.System ? e.SystemKey : e.Key;
            if (k==Key.Escape) { CancelChange(); return; }
            if (k==Key.LeftCtrl || k==Key.RightCtrl || k==Key.LeftShift || k==Key.RightShift || k==Key.LeftAlt || k==Key.RightAlt) return;
            var candidate = new Shortcut(k,Keyboard.Modifiers);
            if (!candidate.Usable) { Hint("Try F1–F11 or Ctrl / Alt + a letter. Esc cancels.",true); return; }
            if (!ShortcutKey.Attach(candidate) && !ShortcutKey.LocalOnly) { Hint("Already in use. Press a different shortcut or Esc.",true); return; }
            rebinding=false;
            Options.Hotkey=candidate;
            State(); Save(); ScheduleMouse();
        }
        void Save()
        {
            save.Stop();
            if (!Options.Save()) Hint("Couldn’t save settings. They’ll last until you quit.",true);
        }
        void QueueSave() { save.Stop(); save.Start(); }

        internal void Minimise()
        {
            CancelChange();
            MainWindow.WindowState = WindowState.Minimized;
            ScheduleMouse();
        }
        internal void Restore()
        {
            if (fitting || closed) return;
            if (TestWindow != null) { TestWindow.Activate(); return; }
            PauseMouse();
            MainWindow.Show(); MainWindow.WindowState = WindowState.Normal; MainWindow.Activate();
            State(); ScheduleMouse();
        }
        internal void Toggle()
        {
            if (!rebinding && !fitting && !closed) Control.SetEnabled(!Control.Enabled);
        }
        bool CanSample
        {
            get
            {
                return !closed && !fitting && !rebinding && TestWindow==null && Control.Enabled &&
                    (MainWindow.WindowState==WindowState.Minimized || (MainWindow.IsVisible && !MainWindow.IsActive));
            }
        }
        void PauseMouse()
        {
            Control.SetDown(false);
            StopLive();
            mouse.Stop();
        }
        void ScheduleMouse()
        {
            if (CanSample)
            {
                mouse.Start();
            }
            else
            {
                mouse.Stop();
                if (TestWindow==null && !fitting)
                {
                    Control.SetDown(false);
                    StopLive();
                }
            }
        }
        void ReadMouse()
        {
            if (!CanSample) { ScheduleMouse(); return; }
            Control.SetDown(rightButton());
        }
        void ApplyHold()
        {
            if (closed || fitting) return;
            if (!Control.Enabled || Options.Magnification<=1 || (TestWindow==null && !CanSample))
                StopLive();
            else
            {
                if (Control.Requested && !Live.Active) liveBounds=Monitor.Bounds;
                State();
                liveMotion.Move(Control.Requested,Options.Magnification,Options.TransitionMs);
            }
            ScheduleMouse();
        }
        void StopLive()
        {
            liveMotion.Stop();
            if (Live.Active) Live.Disable();
            State();
        }
        void RenderLive(double scale)
        {
            if (closed || fitting) return;
            if (scale<=1) { StopLive(); return; }
            bool starting=!Live.Active;
            try
            {
                Live.Render(Options.Lens.On(liveBounds,scale));
                if (starting) State();
            }
            catch(Exception e)
            {
                StopLive();
                Hint("Couldn’t magnify the picture. "+e.Message,true);
            }
        }
        void FitLens()
        {
            if (Options.Lens.FullScreen) return;
            CancelChange(); fitting=true; PauseMouse(); ShortcutKey.Dispose();
            MainWindow.Hide();
            try { if (Fit.Edit(Monitor.Bounds,Options.Lens)) Changed(); }
            finally
            {
                fitting=false;
                if(!ShortcutKey.Attach(Options.Hotkey)) Hint("Shortcut unavailable. Choose another key.",true);
                State(); Restore();
            }
        }
        void ChooseClip()
        {
            CancelChange();
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Open a video for fullscreen review",
                Filter = "Video files|*.mp4;*.mov;*.m4v;*.wmv;*.avi;*.mkv;*.webm|All files|*.*",
                CheckFileExists = true
            };
            if (dialog.ShowDialog(MainWindow)==true) Play(dialog.FileName);
        }
        internal void Play(string file)
        {
            CancelChange(); fitting=true; PauseMouse();
            ShortcutKey.Dispose();
            MainWindow.Hide();
            string error = null;
            try
            {
                var clip = new Clip(file,Monitor.Bounds,Options.Lens,Options.Hotkey,Control,Options.TransitionMs);
                clip.ShowDialog();
                error=clip.Error;
                if (clip.Adjusted) { Sync(); Save(); }
            }
            catch(Exception e) { error = e.Message; }
            finally
            {
                fitting=false;
                if(!ShortcutKey.Attach(Options.Hotkey)) Hint("Shortcut unavailable. Choose another key.",true);
                State(); Restore();
            }
            if(!string.IsNullOrEmpty(error)) Hint(error,true);
        }
        internal void Test()
        {
            CancelChange(); PauseMouse();
            var bounds = Monitor.Bounds;
            var window = TestWindow = new Window { Title = "Loupe   /   Fullscreen test", WindowStyle=WindowStyle.None, ResizeMode=ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.Manual, Topmost = true, Background=BrushOf("#111518"), Width = 1, Height = 1 };
            var grid = new Grid();
            var chart = new Chart { Full=true };
            if (Options.Lens.FullScreen) chart.FrameView=FullFrame.Create(bounds,1,false);
            grid.Children.Add(chart);
            testHint = new TextBlock { Foreground=lime, FontFamily=new FontFamily("Segoe UI"), FontSize=16, FontWeight=FontWeights.SemiBold };
            grid.Children.Add(new Border { VerticalAlignment=VerticalAlignment.Bottom,HorizontalAlignment=HorizontalAlignment.Center,
                Background=BrushOf("#161B1E"), CornerRadius=new CornerRadius(10), Padding=new Thickness(28,14,28,14),Margin=new Thickness(0,0,0,32),Child=testHint });
            window.Content=grid;
            Control.Attach(window);
            State();
            Action position = delegate
            {
                SetWindowPos(new WindowInteropHelper(window).Handle,new IntPtr(-1),bounds.X,bounds.Y,bounds.Width,bounds.Height,0x10);
            };
            window.SourceInitialized += delegate { position(); };
            window.Loaded += delegate { position(); window.Activate(); };
            window.PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if(e.Key==Key.Escape) { e.Handled=true; window.Close(); }
                else if (!ShortcutKey.Registered && !e.IsRepeat && Options.Hotkey.Modifiers == Keyboard.Modifiers &&
                         KeyInterop.VirtualKeyFromKey(e.Key == Key.System ? e.SystemKey : e.Key)==Options.Hotkey.Code)
                {
                    e.Handled=true; Toggle();
                }
            };
            window.MouseLeftButtonDown += delegate { window.Close(); };
            window.Closed += delegate { TestWindow=null; testHint=null; if (!closed) Restore(); };
            MainWindow.Hide(); window.Show();
        }

        [STAThread]
        public static int Main()
        {
            try
            {
                bool fresh;
                using(var signal = new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\Loupe-4x-Video-31CB17",out fresh))
                {
                    if (!fresh) { signal.Set(); return 0; }
                    var application = new Application { ShutdownMode=ShutdownMode.OnMainWindowClose };
                    var app = new App(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Loupe"));
                    var wait = ThreadPool.RegisterWaitForSingleObject(signal,delegate(object state,bool timeout)
                    {
                        app.MainWindow.Dispatcher.BeginInvoke(new Action(app.Restore));
                    },null,Timeout.Infinite,false);
                    try { return application.Run(app.MainWindow); }
                    finally { wait.Unregister(null); }
                }
            }
            catch(Exception ex)
            {
                MessageBox.Show("Loupe could not run.\n\n"+ex.GetBaseException().Message,"Loupe",MessageBoxButton.OK,MessageBoxImage.Error);
                return 1;
            }
        }
    }
}
