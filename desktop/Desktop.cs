using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Threading;
using System.Reflection;
using System.Diagnostics;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Markup;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Forms=System.Windows.Forms;

namespace PanelDesktop {
internal static class Program {
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)] static extern int SetCurrentProcessExplicitAppUserModelID(string id);
    [STAThread] public static int Main(string[] args){
        try{
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            using(var f=new MemoryStream(Ui.Resource("Style.xaml")))app.Resources=(ResourceDictionary)XamlReader.Load(f);
            Motion.RegisterControls();
            if(args.Contains("--verify-install")){
                var test=Store.Clone(Store.Defaults());Store.Validate(test);
                Desktop.VerifyInterface(test);
                if(Ui.Picture(Ui.Resource("logo.png")).Width<=0||app.Resources[typeof(Button)]==null)throw new IOException("Повреждены ресурсы приложения.");
                return 0;
            }
            SetCurrentProcessExplicitAppUserModelID("5qdPanel.Desktop");
            bool logon=args.Length==1&&args[0]=="--logon";
            bool wake=args.Length==3&&args[0]=="--wake";
            Settings configuration=null;
            if(wake){
                configuration=Store.Load();
                logon=configuration.Active.Rules.Any(r=>r.Id==args[2]&&r.Kind=="logon");
                if(configuration.Current!=args[1]||!configuration.Active.Rules.Any(r=>r.Id==args[2]&&r.Wake&&r.Enabled))return 0;
            }
            bool first;
            using(var instance=new Mutex(true,@"Local\"+PanelUI.Compatibility.LegacyName+"-"+Store.ProductId,out first))
            using(var loginSignal=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\VibePanel-Login-"+Store.ProductId))
            using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\"+PanelUI.Compatibility.LegacyName+"-Open-"+Store.ProductId)){
                if(!first){if(logon)loginSignal.Set();else if(!wake)signal.Set();return 0;}
                var shell=new Desktop(configuration??Store.Load(),signal);app.MainWindow=shell.Window;app.SessionEnding+=delegate{shell.EndSession();};shell.loginSignal=loginSignal;shell.Open(wake,logon);
                app.Run();GC.KeepAlive(shell);return 0;
            }
        }catch(Exception e){if(args.Contains("--verify-install")){Console.Error.WriteLine(e);return 1;}Ui.Warn(e.Message);return 1;}
    }
}
internal sealed partial class Desktop {
    internal readonly Window Window;
    Settings data;Profile P{get{return data.Active;}}Theme T{get{return data.Colors;}}
    readonly WakeTasks wakeTasks=new WakeTasks(); readonly Runner runner=new Runner(); readonly EventWaitHandle activation;
    readonly DispatcherTimer timer=new DispatcherTimer(); Forms.NotifyIcon tray;System.Drawing.Icon trayIcon;
    readonly Dictionary<string,Action> status=new Dictionary<string,Action>();
    internal EventWaitHandle loginSignal;
    readonly List<string> log=new List<string>();readonly HashSet<string> eventGuard=new HashSet<string>();
    readonly StackPanel pages=new StackPanel(),side=new StackPanel();
    readonly DockPanel top=new DockPanel();readonly ScrollViewer scroller=new ScrollViewer();
    readonly TextBlock notice=Ui.Text("",12,"#D7B5F8");readonly ImageSource logo=Ui.Picture(Ui.Resource("logo.png"));
    string page="Приложения",search="";bool quitting=false,hiding=false,rendering=false;long tick=0;Window widget;
    readonly string[] nav={"Приложения","Пространства","Автоматизация","Сеансы","Кастомизация","Настройки","Журнал"};
    readonly string[] glyphs={"\uE71D","\uE8B7","\uE823","\uE81C","\uE790","\uE713","\uE8FD"};
    internal Desktop(Settings settings,EventWaitHandle signal){
        data=settings;activation=signal;Window=new Window{Title="5qdPanel",Width=Math.Min(1010,SystemParameters.WorkArea.Width),Height=Math.Min(735,SystemParameters.WorkArea.Height),MinWidth=725,MinHeight=485,UseLayoutRounding=true,Icon=ShellIcon(),WindowStartupLocation=WindowStartupLocation.CenterScreen};
        SurfaceTheme.Bind(Window);
        Window.Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e){
            if(quitting)return;
            e.Cancel=true;
            if(data.TrayClose){
                if(hiding)return;hiding=true;
                Window.Dispatcher.BeginInvoke(new Action(delegate{Motion.Close(Window,delegate{if(hiding)Window.Hide();hiding=false;});}));
            }else Window.Dispatcher.BeginInvoke(new Action(Quit));
        };
        Window.SourceInitialized+=delegate{var source=HwndSource.FromHwnd(new WindowInteropHelper(Window).Handle);source.AddHook(Hook);KeysApply();};
        runner.Log=Record;runner.Allowed=e=>!(data.Profiles.Any(p=>p.Quiet&&p.Programs.Any(x=>x.Id==e.Id))&&e.QuietPause);
        runner.currentEntries=delegate{return data.Profiles.SelectMany(p=>p.Programs);};runner.Started=AfterStart;runner.Ended=AfterEnd;
        var grid=new Grid();
        var rail=new DockPanel{Margin=new Thickness(13,20,13,16)};
        var brand=PanelUI.Brand.Lockup(logo,38,29,"Panel",22);
        ((FrameworkElement)brand.Children[brand.Children.Count-1]).SetResourceReference(System.Windows.Shapes.Shape.FillProperty,"RailInk");brand.Margin=new Thickness(1,0,0,24);DockPanel.SetDock(brand,Dock.Top);rail.Children.Add(brand);
        brand.Name="SidebarBrand";
        brand.Measure(new Size(Double.PositiveInfinity,Double.PositiveInfinity));
        double railWidth=Math.Max(256,Math.Ceiling(brand.DesiredSize.Width+rail.Margin.Left+rail.Margin.Right+12));
        grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(railWidth)});
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        rail.Children.Add(side);var railBorder=new Border{BorderBrush=Ui.Paint("#302735"),BorderThickness=new Thickness(0,0,1,0),Child=rail};railBorder.SetResourceReference(Border.BackgroundProperty,"Rail");railBorder.SetResourceReference(TextBlock.ForegroundProperty,"RailInk");grid.Children.Add(railBorder);
        var main=new DockPanel{Margin=new Thickness(25,20,21,13)};Grid.SetColumn(main,1);grid.Children.Add(main);DockPanel.SetDock(top,Dock.Top);main.Children.Add(top);
        notice.Margin=new Thickness(3,8,2,0);notice.MaxHeight=45;notice.TextTrimming=TextTrimming.CharacterEllipsis;DockPanel.SetDock(notice,Dock.Bottom);main.Children.Add(notice);
        scroller.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;scroller.HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled;scroller.Content=pages;main.Children.Add(scroller);
        BuildFrame(grid);
        timer.Interval=TimeSpan.FromSeconds(1);timer.Tick+=delegate{try{Tick();}catch(Exception e){Record(null,e.Message);}};
    }
    internal void Open(bool fromTask,bool logon){
        Directory.CreateDirectory(Store.Local);if(!File.Exists(Store.FileName))Save();
        string logPath=Path.Combine(Store.Local,"events.log");if(File.Exists(logPath))log.AddRange(File.ReadLines(logPath).Reverse().Take(200));
        runner.Adopt(data.Profiles.SelectMany(p=>p.Programs));runner.Detect(P.Programs);
        tray=new Forms.NotifyIcon();trayIcon=TrayIcon();
        tray.Icon=trayIcon;tray.Text="5qdPanel";tray.MouseClick+=delegate(object sender,Forms.MouseEventArgs e){if(e.Button==Forms.MouseButtons.Left)Ui.Guard(ToggleTray);};tray.Visible=true;
        ThemeApply();Draw();SetWidget();if(!fromTask)Window.Show();else new WindowInteropHelper(Window).EnsureHandle();timer.Start();SyncTasks();
        if(!fromTask){StartSounds();Fire("open");if(data.Restore)foreach(var e in P.Programs.Where(e=>P.Previous.Contains(e.Id)))runner.Queue(e,e.Delay);}
        if(logon)Fire("logon");
        Record(null,"Профиль «"+P.Name+"» открыт");
    }
    void SyncTasks(){try{wakeTasks.Sync(data,AppPath);}catch(Exception ex){Record(null,"Планировщик Windows: "+ex.Message);}}
    void Save(){Store.Write(Store.FileName,data,true);SyncTasks();}
    void Record(Entry e,string text){
        string line=DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")+"   "+(e==null?"":e.Name+" · ")+text;
        log.Insert(0,line);if(log.Count>250)log.RemoveAt(log.Count-1);notice.Text=(e==null?"":e.Name+" · ")+text;
        try{Directory.CreateDirectory(Store.Local);var file=Path.Combine(Store.Local,"events.log");
            if(File.Exists(file)&&new FileInfo(file).Length>600000){var old=file+".prev";if(File.Exists(old))File.Delete(old);File.Move(file,old);}
            File.AppendAllText(file,line+Environment.NewLine,new UTF8Encoding(false));
        }catch(IOException){}catch(UnauthorizedAccessException){}
        if(e!=null&&text.StartsWith("ошибка")&&!P.Quiet&&tray!=null&&!Window.IsVisible)tray.ShowBalloonTip(3000,"5qdPanel",e.Name+" · "+text,Forms.ToolTipIcon.Warning);
    }
    void Reveal(){hiding=false;Window.Show();if(Window.WindowState==WindowState.Minimized)Window.WindowState=lastVisibleState;Window.Activate();}
    static void CheckPanelLayout(Desktop shell){
        shell.Window.UpdateLayout();
        var wallpaper=shell.backdrop.Background as ImageBrush;
        if(shell.frame.Children[0]!=shell.backdrop || shell.backdrop.IsHitTestVisible ||
           RenderOptions.GetBitmapScalingMode(shell.backdrop)!=BitmapScalingMode.HighQuality ||
           shell.backdrop.RenderSize!=shell.frame.RenderSize)
            throw new IOException("Wallpaper size or filtering mismatch");
        if(wallpaper==null || wallpaper.AlignmentX!=AlignmentX.Center || wallpaper.AlignmentY!=AlignmentY.Center || wallpaper.TileMode!=TileMode.None || wallpaper.Stretch!=Stretch.UniformToFill ||
           wallpaper.ViewportUnits!=BrushMappingMode.RelativeToBoundingBox || wallpaper.Viewport!=new Rect(0,0,1,1))
            throw new IOException("Wallpaper does not cover the panel in one piece");
        if(shell.compact)return;
        var brand=(StackPanel)LogicalTreeHelper.FindLogicalNode(shell.Window,"SidebarBrand");
        var name=(FrameworkElement)brand.Children[brand.Children.Count-1];
        var rail=(DockPanel)brand.Parent;
        if(name.ActualWidth<=0 || name.TranslatePoint(new Point(name.ActualWidth,0),rail).X>rail.ActualWidth-4)
            throw new IOException("Sidebar clips the wordmark");
    }
    internal static void VerifyInterface(Settings s){
        var list=new List<string>{"a","b","c"};
        if(!MoveItem(list,"a","c",true)||!list.SequenceEqual(new[]{"b","c","a"})||
            !MoveItem(list,"a","b",false)||!list.SequenceEqual(new[]{"a","b","c"})||MoveItem(list,"a","a",true))
            throw new IOException("Card order");
        if(!UniqueKeys(new[]{"Ctrl+Alt+K","Alt+7",""})||UniqueKeys(new[]{"Ctrl+Alt+K","alt+ctrl+k"})||UniqueKeys(new[]{"K"}))
            throw new IOException("Key binding validation");
        using(var icon=TrayIcon()){if(icon.Width<16)throw new IOException("Tray icon");}
        var legacy=Store.Json.Deserialize<Theme>("{\"Id\":\"legacy\"}");
        if(!legacy.ValidSurfaces()||legacy.Background!="#0B0A0E")throw new IOException("Legacy theme defaults");
        var upgraded=Store.Clone(s);
        upgraded.Themes.Add(new Theme{Id="iris",Name="Ирис",Accent="#5451DB",End="#A897FF",Button="#5749C2"});
        upgraded.Active.Theme="iris";Store.RetireIris(upgraded);Store.Validate(upgraded);
        if(upgraded.Themes.Count!=1||upgraded.Active.Theme!="5qdPanel")throw new IOException("Theme migration");
        upgraded.Music.File=Store.Id()+".mp3";upgraded.Voice.File=Store.Id()+".m4a";upgraded.Voice.Enabled=false;
        upgraded.Decal.Id=Store.Id();upgraded.Decal.Scale=.23;upgraded.GifPercent=75;
        var copy=Store.Clone(upgraded);Store.Validate(copy);
        if(copy.Voice.Enabled||copy.Decal.Scale!=.23||copy.GifPercent!=75||copy.Music.File!=upgraded.Music.File)throw new IOException("Media settings");
        copy.Music.File="../sound.mp3";
        try{Store.Validate(copy);throw new IOException("Unsafe sound path");}catch(InvalidDataException){}
        var shell=new Desktop(s,null);
        shell.ThemeApply();
        var picker=new ComboBox{ItemsSource=new[]{"Один","Два"},SelectedIndex=0};
        var probe=new Window{Content=picker,Width=200,Height=100,ShowInTaskbar=false,ShowActivated=false};
        SurfaceTheme.Bind(probe);probe.Show();probe.UpdateLayout();picker.ApplyTemplate();
        var popup=picker.Template.FindName("PART_Popup",picker) as System.Windows.Controls.Primitives.Popup;
        if(popup==null)throw new IOException("Missing profile popup");
        picker.IsDropDownOpen=true;probe.UpdateLayout();
        if(!popup.IsOpen || picker.ItemContainerGenerator.ContainerFromIndex(0)==null)throw new IOException("Profile list did not open");
        s.Colors.MenuBackground="#FAF9FC";s.Colors.TitleBackground="#221533";shell.ThemeApply();
        if(((SolidColorBrush)picker.Background).Color!=Color.FromRgb(250,249,252) || ((SolidColorBrush)picker.Foreground).Color!=Colors.Black)
            throw new IOException("Menu color override");
        var row=(ComboBoxItem)picker.ItemContainerGenerator.ContainerFromIndex(0);
        row.ApplyTemplate();
        var mark=row.Template.FindName("SelectedMark",row) as UIElement;
        if(mark==null || mark.Visibility!=Visibility.Visible ||
           row.Background!=row.FindResource(row.IsHighlighted?"MenuHover":"MenuSelected"))
            throw new IOException("Selected profile does not use theme brushes");
        picker.IsDropDownOpen=false;
        var context=Ui.EntryBox("").ContextMenu;
        context.PlacementTarget=picker;context.IsOpen=true;context.UpdateLayout();
        if(context.Background!=context.FindResource("MenuSurface") ||
           ((MenuItem)context.Items[0]).Foreground!=context.FindResource("MenuInk"))
            throw new IOException("Context menu theme");
        context.IsOpen=false;probe.Close();s.Colors.MenuBackground="";s.Colors.TitleBackground="";shell.ThemeApply();
        foreach(string name in shell.nav){shell.page=name;shell.Draw();if(shell.pages.Children.Count==0)throw new IOException(name);}
        shell.Window.Show();
        CheckPanelLayout(shell);
        if(shell.custom==null||!shell.custom.Animated||!shell.animationClock.IsRunning)throw new IOException("Built-in GIF");
        for(int n=0;n<4;n++)shell.custom.Advance();
        s.GifPercent=200;shell.WallpaperVisibility();
        if(shell.FrameDuration()!=15)throw new IOException("GIF speed");
        s.GifPercent=100;
        shell.displayed="";shell.decalImage.Source=Ui.Picture(Ui.Resource("logo.png"));
        shell.PositionSticker();shell.Window.UpdateLayout();
        var original=shell.box;
        shell.originBox=original;shell.edgeX=1;shell.edgeY=0;shell.DragSticker(new Vector(35,0));
        if(!shell.layer.IsHitTestVisible||shell.box.Width<=original.Width||Math.Abs(shell.box.Width/shell.box.Height-original.Width/original.Height)>.001)throw new IOException("Sticker scale");
        shell.originBox=shell.box;shell.edgeX=0;shell.DragSticker(new Vector(-10000,-10000));
        if(shell.box.Left!=0||shell.box.Top!=0)throw new IOException("Sticker bounds");
        shell.CancelSticker();shell.decalImage.Source=null;
        if(shell.layer.IsHitTestVisible||shell.draft!=null||s.Decal.Scale!=.36)throw new IOException("Sticker lock");
        if(!(Application.Current.FindResource("ColorSlider") is Style)||Swatches.Any(x=>!Store.ColorOk(x)))throw new IOException("Palette");
        Console.WriteLine("Passed theme migration, media settings, sticker movement, resizing and lock, palette and GIF speed.");
        s.AnimateWallpaper=false;shell.WallpaperVisibility();
        if(shell.animationClock.IsRunning)throw new IOException("Pause GIF");
        s.PanelTop=true;shell.ApplyPin();
        if(!shell.Window.Topmost || (string)shell.fullPin.ToolTip!=(string)shell.compactPin.ToolTip)throw new IOException("Pin state");
        var remove=RemoveButton("Test",delegate{});
        remove.Measure(new Size(26,26));remove.Arrange(new Rect(0,0,26,26));remove.UpdateLayout();
        var glyph=(FrameworkElement)remove.Content;
        var center=glyph.TranslatePoint(new Point(glyph.ActualWidth/2,glyph.ActualHeight/2),remove);
        if(glyph.ActualWidth==0||Math.Abs(center.X-13)>1||Math.Abs(center.Y-13)>1)throw new IOException("Delete icon alignment");
        shell.Window.Width=shell.Window.MinWidth;CheckPanelLayout(shell);
        shell.Window.WindowState=WindowState.Maximized;CheckPanelLayout(shell);
        shell.compactSwitch.IsChecked=true;
        shell.compactSwitch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(shell.compactRows.Children.Count!=s.Active.Programs.Count || shell.fullView.Visibility!=Visibility.Collapsed ||
           shell.Window.WindowStyle!=WindowStyle.None || !shell.Window.AllowsTransparency || shell.restoreSwitch.IsChecked!=true)
            throw new IOException("Compact window and switch");
        CheckPanelLayout(shell);
        var work=shell.MonitorWork();
        if(Math.Abs(shell.Window.Left-Math.Max(work.Left,work.Right-shell.Window.Width-12))>2 ||
           Math.Abs(shell.Window.Top-Math.Max(work.Top,work.Bottom-shell.Window.Height-12))>2)throw new IOException("Compact docking");
        if(shell.closeCompact==null || shell.quietCompact==null)throw new IOException("Missing compact controls");
        if(!shell.Window.Topmost||shell.animationClock.IsRunning)throw new IOException("Compact preferences lost");
        foreach(int percent in ZoomLevels){
            s.CompactPercent=percent;shell.ResizeCompact();CheckPanelLayout(shell);
            if(Math.Abs(shell.Window.Width-360*shell.effectiveScale)>1 || shell.effectiveScale>percent/100.0 ||
               shell.compactPin.ActualWidth<=0||shell.closeCompact.ActualWidth<=0)throw new IOException("Compact zoom layout");
        }
        s.CompactPercent=100;shell.ResizeCompact();
        s.PanelTop=false;shell.ApplyPin();
        if(shell.Window.Topmost)throw new IOException("Unpin");
        s.AnimateWallpaper=true;shell.WallpaperVisibility();
        if(!shell.animationClock.IsRunning)throw new IOException("Resume GIF");
        var gif=new Wallpaper(Convert.FromBase64String("R0lGODlhAgACAPAAAP8AAAAAACH/C05FVFNDQVBFMi4wAwEAAAAh+QQABAAAACwAAAAAAgACAAACAoRRACH5BAAJAAAALAAAAAACAAIAgAAA/wAAAAIChFEAOw=="));
        if(!gif.Animated||gif.Delay!=40)throw new IOException("GIF first delay");
        gif.Advance();
        if(gif.Delay!=90)throw new IOException("GIF second delay");
        var sample=new int[4];
        ((System.Windows.Media.Imaging.BitmapSource)gif.Brush.ImageSource).CopyPixels(sample,8,0);
        if(sample[0]!=unchecked((int)0xff0000ff))throw new IOException("GIF blue frame");
        shell.SetWallpaper("test",gif);CheckPanelLayout(shell);
        s.AnimateWallpaper=false;shell.WallpaperVisibility();
        if(shell.animationClock.IsRunning||shell.backdrop.Background!=gif.Brush)throw new IOException("Custom GIF pause");
        s.AnimateWallpaper=true;
        Console.WriteLine("Passed pin, animated wallpaper, pause, delete alignment and compact zoom checks.");
        shell.SetWallpaper("solid",null);
        if(shell.backdrop.Background!=null)throw new IOException("Solid surface");
        shell.LoadWallpaper();CheckPanelLayout(shell);
        bool sawSettings=false;
        shell.Window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(delegate{
            var dialog=shell.Window.OwnedWindows.OfType<Window>().FirstOrDefault(w=>w.IsVisible);
            sawSettings=dialog!=null && dialog.Title=="Настройки программы" && shell.compact;
            if(dialog!=null)dialog.Close();
        }));
        shell.settingsButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(!sawSettings || !shell.compact)throw new IOException("Compact settings must preserve mode");
        shell.restoreSwitch.IsChecked=false;
        shell.restoreSwitch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(shell.fullView.Visibility!=Visibility.Visible || shell.Window.MinWidth!=725 || shell.compactSwitch.IsChecked!=false)
            throw new IOException("Full view restore");
        shell.quitting=true;shell.runner.Dispose();shell.Window.Close();
    }
    internal void EndSession(){
        foreach(var p in data.Profiles)p.Previous=p.Programs.Where(runner.Active).Select(e=>e.Id).ToList();
        try{Store.Write(Store.FileName,data,true);}catch(IOException){}catch(UnauthorizedAccessException){}
        quitting=true;timer.Stop();if(tray!=null)tray.Visible=false;
    }
    void Quit(){
        if(quitting)return;foreach(var p in data.Profiles)p.Previous=p.Programs.Where(runner.Active).Select(e=>e.Id).ToList();
        try{Save();}catch(Exception ex){if(!Ui.Ask("Не удалось сохранить сеанс. Выйти?\n"+ex.Message))return;}
        quitting=true;timer.Stop();if(widget!=null)widget.Close();if(tray!=null){tray.Visible=false;tray.Dispose();}if(trayIcon!=null)trayIcon.Dispose();
        runner.Dispose();Motion.Close(Window,delegate{Window.Close();Application.Current.Shutdown();});
    }
    void ThemeApply(){ApplyPin();SurfaceTheme.Apply(T);var res=Application.Current.Resources;res["Accent"]=Ui.Paint(T.Accent);res["End"]=Ui.Paint(T.End);res["Outline"]=Ui.Gradient(T.Accent,T.End);PanelUI.Feedback.Install(res,SystemParameters.ClientAreaAnimation,SystemParameters.HighContrast,(Color)ColorConverter.ConvertFromString(T.Glow));LoadWallpaper();}
    void Switch(Profile p){
        if(p==P)return;foreach(var r in P.Rules)r.PendingUtc=0;
        foreach(var e in P.Programs)runner.Cancel(e);data.Current=p.Id;Save();runner.Detect(P.Programs);KeysApply();ThemeApply();Draw();SetWidget();
    }
    void Draw(){
        if(rendering)return;rendering=true;
        try {
            RefreshSticker();
            side.Children.Clear();top.Children.Clear();pages.Children.Clear();status.Clear();
            if(compact){DrawCompact();TrayMenu();return;}
            var caption=Ui.Text("Профиль",12,"#BCAFC9");caption.Foreground=SurfaceTheme.Contrast(T.Sidebar);side.Children.Add(caption);
            var picker=new ComboBox{ItemsSource=data.Profiles.ToList(),SelectedItem=P,Margin=new Thickness(2,5,2,2)};picker.SelectionChanged+=delegate{if(!rendering&&picker.SelectedItem!=null)Ui.Guard(delegate{Switch((Profile)picker.SelectedItem);});};side.Children.Add(picker);
            var pb=Ui.Button("Управление профилями",Profiles);pb.FontSize=12;pb.Padding=new Thickness(4,5,4,5);pb.Margin=new Thickness(2,2,2,16);side.Children.Add(pb);
            for(int i=0;i<nav.Length;i++){string key=nav[i];var b=Ui.Button("",delegate{page=key;search="";scroller.ScrollToHome();Draw();});
                var line=new StackPanel{Orientation=Orientation.Horizontal};var glyph=(TextBlock)Ui.Glyph(glyphs[i],15);glyph.Foreground=key==page?Brushes.White:SurfaceTheme.Contrast(T.Sidebar);line.Children.Add(glyph);var label=Ui.Text(key,14,"#FFFFFF");label.Foreground=key==page?Brushes.White:SurfaceTheme.Contrast(T.Sidebar);label.Margin=new Thickness(10,0,0,0);line.Children.Add(label);
                b.Content=line;b.HorizontalContentAlignment=HorizontalAlignment.Left;b.Background=Ui.Paint(key==page?"#292034":T.Sidebar);b.Padding=new Thickness(12,9,10,9);b.BorderBrush=key==page?Ui.Paint(T.Accent):Brushes.Transparent;side.Children.Add(b);}
            var quiet=Ui.QuietButton(T,P.Quiet,ToggleQuiet);DockPanel.SetDock(quiet,Dock.Right);top.Children.Add(quiet);top.Children.Add(Ui.Title(page,27));top.Margin=new Thickness(0,0,0,15);
            switch(page){case "Приложения":Programs();break;case "Пространства":Groups();break;case "Автоматизация":Scheduler();break;case "Сеансы":Sessions();break;case "Кастомизация":Appearance();break;case "Настройки":Preferences();break;default:Journal();break;}
            TrayMenu();
        }finally{rendering=false;}
    }
    void Refresh(){foreach(var update in status.Values.ToList())update();WidgetRows();}
    void Tick(){
        if(activation.WaitOne(0))Reveal();
        if(loginSignal.WaitOne(0))Fire("logon");
        tick++;runner.Tick();
        if(tick%3==0)runner.Detect(P.Programs,true);
        long now=DateTime.UtcNow.Ticks;
        foreach(var r in P.Rules.Where(x=>x.Enabled).ToList()){
            if(r.Kind=="lifetime"){
                if(r.DueUtc==0)continue;
                if(!P.Programs.Any(e=>e.Id==r.Target&&runner.Active(e))){r.DueUtc=0;Save();continue;}
            }else if(!Automation.Timed(r.Kind))continue;
            if(r.PendingUtc>0&&(r.Kind=="once"||r.Kind=="at"))continue;
            if(r.DueUtc==0){ResetDue(r);Save();}
            if(r.DueUtc>now)continue;
            if((r.Kind=="once"||r.Kind=="at")&&r.DelaySeconds==0)r.Enabled=false;
            if(r.Kind!="at")r.DueUtc=0;if(r.Enabled&&r.Kind!="lifetime"&&r.Kind!="once")ResetDue(r);
            Save();Schedule(r);
        }
        foreach(var r in P.Rules.Where(x=>x.Enabled&&x.PendingUtc>0&&x.PendingUtc<=now).ToList()){
            r.PendingUtc=0;if(r.Kind=="once"||r.Kind=="at")r.Enabled=false;Save();RunRule(r);
        }
        Refresh();
    }
    void Fire(string kind){
        string session=kind=="logon"?Automation.SessionKey():"";
        foreach(var r in P.Rules.Where(x=>x.Enabled&&x.Kind==kind).ToList()){
            if(kind=="logon"){if(r.LastSession==session)continue;r.LastSession=session;Save();}
            Schedule(r);
        }
    }
    void Schedule(Rule r){
        if(r.DelaySeconds>0){if(r.PendingUtc==0){r.PendingUtc=DateTime.UtcNow.AddSeconds(r.DelaySeconds).Ticks;Save();}return;}
        RunRule(r);
    }
    void RunRule(Rule r){
        if(!eventGuard.Add(r.Id))return;
        try{var e=P.Programs.FirstOrDefault(x=>x.Id==r.Target);if(e==null||!Automation.Allows(r,P.Quiet,runner.Active(e)))return;
            Record(e,"правило «"+r.Name+"»");
            if(r.Action=="stop")runner.Stop(e);else if(r.Action=="restart")runner.Restart(e);else runner.Start(e);}
        catch(Exception ex){Record(null,r.Name+" · "+ex.Message);}finally{eventGuard.Remove(r.Id);}
    }
    void AfterStart(Entry e){
        foreach(var r in P.Rules.Where(x=>x.Enabled&&x.Kind=="lifetime"&&x.Target==e.Id)){r.DueUtc=DateTime.UtcNow.AddMinutes(r.Minutes).Ticks;Save();}
        foreach(var r in P.Rules.Where(x=>x.Enabled&&x.Kind=="after"&&x.Source==e.Id).ToList())Schedule(r);
    }
    void AfterEnd(Entry e){
        foreach(var r in P.Rules.Where(x=>x.Kind=="lifetime"&&x.Target==e.Id)){r.DueUtc=0;r.PendingUtc=0;Save();}
    }
    bool Waiting(Entry e){return runner.PendingStart(e)||P.Rules.Any(r=>r.Target==e.Id&&r.Enabled&&r.PendingUtc>0&&r.Action!="stop");}
    void Toggle(Entry e){
        if(String.IsNullOrEmpty(e.Path)){Edit(e);return;}
        if(runner.Active(e)||Waiting(e)){
            foreach(var r in P.Rules.Where(x=>x.Target==e.Id&&x.PendingUtc>0)){
                if(r.Kind=="once"||r.Kind=="at")r.Enabled=false;r.PendingUtc=0;
            }
            Save();runner.Stop(e);
        }
        else if(!runner.Allowed(e))Ui.Warn("Эта программа поставлена на паузу в режиме «Не беспокоить».");
        else runner.Start(e);
        Refresh();
    }
    void ToggleQuiet(){
        P.Quiet=!P.Quiet;
        if(P.Quiet){P.Paused=P.Programs.Where(e=>e.QuietPause&&runner.Owns(e)).Select(e=>e.Id).ToList();Save();
            foreach(var e in P.Programs.Where(e=>e.QuietPause))Ui.Guard(delegate{runner.Stop(e);});}
        else {var resume=P.Paused.ToList();P.Paused.Clear();Save();foreach(var e in P.Programs.Where(x=>resume.Contains(x.Id)))Ui.Guard(delegate{runner.Start(e);});}
        Draw();SetWidget();
    }
    void TrayMenu(){
        if(tray==null)return;var m=new Forms.ContextMenuStrip();
        foreach(var id in data.Menu){
            if(id=="programs"){var sub=new Forms.ToolStripMenuItem("Программы");foreach(var e in P.Programs){var item=new Forms.ToolStripMenuItem(e.Name){Checked=runner.Owns(e),Tag=e};item.Click+=delegate{Ui.Guard(delegate{Toggle(e);});};sub.DropDownItems.Add(item);}m.Items.Add(sub);}
            else{var item=new Forms.ToolStripMenuItem(id=="open"?"Открыть 5qdPanel":id=="quiet"?"Не беспокоить":id=="widget"?"Виджет":"Выйти");item.Checked=(id=="quiet"&&P.Quiet)||(id=="widget"&&data.Widget);
                item.Click+=delegate{Ui.Guard(delegate{if(id=="open")Reveal();else if(id=="quiet")ToggleQuiet();else if(id=="widget"){data.Widget=!data.Widget;Save();SetWidget();Draw();}else Quit();});};m.Items.Add(item);}
        }
        SurfaceTheme.StyleTray(m);
        m.Opening+=delegate{foreach(Forms.ToolStripMenuItem item in m.Items)foreach(Forms.ToolStripMenuItem sub in item.DropDownItems){var entry=sub.Tag as Entry;if(entry!=null)sub.Checked=runner.Owns(entry);}};
        var previous=tray.ContextMenuStrip;tray.ContextMenuStrip=m;if(previous!=null)Window.Dispatcher.BeginInvoke(new Action(previous.Dispose));
    }
    static bool ParseKey(string s,out uint mods,out uint code){
        mods=0;code=0;if(String.IsNullOrWhiteSpace(s))return false;
        foreach(var raw in s.Split('+')){string v=raw.Trim().ToUpperInvariant();if(v=="ALT")mods|=1;else if(v=="CTRL")mods|=2;else if(v=="SHIFT")mods|=4;else if(v=="WIN")mods|=8;
            else{if(v.Length==1&&Char.IsDigit(v[0]))v="D"+v;
                if(v.Length==0 || Char.IsDigit(v[0]) || v.Contains(","))return false;
                Forms.Keys k;if(code!=0||!Enum.TryParse<Forms.Keys>(v,true,out k)||(int)k<=0||(int)k>254)return false;code=(uint)k;}}
        return code>=8&&mods>0&&code!=16&&code!=17&&code!=18&&code!=91&&code!=92;
    }

}
}
