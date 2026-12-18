using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;


namespace PanelDesktop {
internal sealed partial class Desktop {
    readonly Grid frame = new Grid();
    readonly Border backdrop = new Border { IsHitTestVisible=false, SnapsToDevicePixels=true };
    readonly DockPanel compactView = new DockPanel { Margin = new Thickness(12, 0, 12, 10) };
    readonly StackPanel compactRows = new StackPanel();
    UIElement fullView;
    ToggleButton compactSwitch, restoreSwitch;
    Button settingsButton, quietCompact, closeCompact;
    bool compact, wasMaximized;
    Rect fullBounds;

    static Button FrameButton(string glyph, string label, Action click) {
        var b = Ui.Button("", click);
        b.Content = new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 13 };
        b.ToolTip = label;
        AutomationProperties.SetName(b, label);
        b.Width = 34; b.Height = 27; b.Padding = new Thickness(0); b.Margin = new Thickness(2,0,2,0);
        b.Background = Ui.Paint("#211B2C");
        b.Foreground = Brushes.White;
        return b;
    }

    ToggleButton ModeSwitch(bool small) {
        var label=small ? "Развернуть полную панель" : "Компактная панель";
        var button=new ToggleButton { Style=(Style)Application.Current.FindResource("AppSwitch"),
            IsChecked=small, ToolTip=label, Margin=new Thickness(4,0,6,0), VerticalAlignment=VerticalAlignment.Center };
        AutomationProperties.SetName(button,label);
        button.Click+=delegate { SetCompact(button.IsChecked==true); };
        return button;
    }

    void BuildFrame(Grid content) {
        PanelFrame.Attach(Window,delegate{return compact;},delegate{return 53*effectiveScale;});
        var wallpaper = new ImageBrush(Ui.Picture(Ui.Resource("panel-background.png"))) {
            TileMode = TileMode.None, Stretch = Stretch.UniformToFill,
            AlignmentX = AlignmentX.Center, AlignmentY = AlignmentY.Center, Opacity = .33
        };
        wallpaper.Freeze();
        // One non-interactive surface for both modes. Keep the original pixels
        // cached and let WPF crop to the viewport on every resize/DPI change.
        RenderOptions.SetBitmapScalingMode(backdrop, BitmapScalingMode.HighQuality);
        builtin=wallpaper;backdrop.Background = wallpaper;
        Window.IsVisibleChanged+=delegate{WallpaperVisibility();};
        Window.StateChanged+=delegate{WallpaperVisibility();};
        Window.Closed+=delegate{FreeWallpaper();};
        frame.Children.Add(backdrop);
        var title = new DockPanel { Height = 38 };
        title.SetResourceReference(Panel.BackgroundProperty, "TitleSurface");
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin=new Thickness(0,0,6,0) };
        compactSwitch = ModeSwitch(false);
        buttons.Children.Add(compactSwitch);
        fullPin=PinButton();buttons.Children.Add(fullPin);
        buttons.Children.Add(FrameButton("\uE713","Настройки программы",OpenCompactSettings));
        buttons.Children.Add(FrameButton("\uE921", "Свернуть", delegate { SystemCommands.MinimizeWindow(Window); }));
        var maximize = FrameButton("\uE922", "Развернуть", delegate {
            if(Window.WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(Window);
            else SystemCommands.MaximizeWindow(Window);
        });
        buttons.Children.Add(maximize);
        buttons.Children.Add(FrameButton("\uE8BB", "Закрыть", delegate { Window.Close(); }));
        Window.StateChanged += delegate {
            if(Window.WindowState!=WindowState.Minimized)lastVisibleState=Window.WindowState;
            bool max = Window.WindowState == WindowState.Maximized;
            ((TextBlock)maximize.Content).Text = max ? "\uE923" : "\uE922";
            maximize.ToolTip = max ? "Восстановить" : "Развернуть";
            AutomationProperties.SetName(maximize, (string)maximize.ToolTip);
            if(Window.WindowState!=WindowState.Minimized)Motion.Enter(frame);
        };
        DockPanel.SetDock(buttons,Dock.Right); title.Children.Add(buttons);
        var titleLabel=PanelUI.Brand.Word("5qdPanel",16,Brushes.White);
        titleLabel.SetResourceReference(System.Windows.Shapes.Shape.FillProperty,"TitleInk");
        var titleBrand = new StackPanel { Orientation=Orientation.Horizontal, Margin=new Thickness(9,0,0,0) };
        titleBrand.Children.Add(new Image { Source=logo, Width=27, Height=27, Margin=new Thickness(0,0,6,0) });
        titleBrand.Children.Add(titleLabel); title.Children.Add(titleBrand);
        var full = new DockPanel();
        DockPanel.SetDock(title,Dock.Top); full.Children.Add(title); full.Children.Add(content);
        frame.Children.Add(full); fullView=full;

        var header = new DockPanel { Height=53 };
        closeCompact=FrameButton("\uE8BB","Закрыть",delegate{Window.Close();});
        DockPanel.SetDock(closeCompact,Dock.Right); header.Children.Add(closeCompact);
        quietCompact=FrameButton("\uE8E7","Не беспокоить",ToggleQuiet);
        quietCompact.Content=Ui.QuietMark();
        DockPanel.SetDock(quietCompact,Dock.Right); header.Children.Add(quietCompact);
        settingsButton = FrameButton("\uE713", "Настройки программы", OpenCompactSettings);
        DockPanel.SetDock(settingsButton,Dock.Right); header.Children.Add(settingsButton);
        compactPin=PinButton();DockPanel.SetDock(compactPin,Dock.Right);header.Children.Add(compactPin);
        foreach(var b in new[]{compactPin,settingsButton,quietCompact,closeCompact}){
            b.Width=30;b.Height=28;b.Margin=new Thickness(2,0,2,0);
        }
        restoreSwitch=ModeSwitch(true);
        DockPanel.SetDock(restoreSwitch,Dock.Right); header.Children.Add(restoreSwitch);
        var wordmark = PanelUI.Brand.Lockup(logo,34,25,"Panel",15);
        header.Children.Add(new Viewbox{Child=wordmark,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,0,6,0)}); DockPanel.SetDock(header,Dock.Top);
        compactView.Children.Add(header);
        compactView.Children.Add(new ScrollViewer { Content=compactRows, VerticalScrollBarVisibility=ScrollBarVisibility.Auto, HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled });
        compactView.Visibility=Visibility.Collapsed;
        frame.Children.Add(compactView); Window.Content=frame;
    }

    void SetCompact(bool enable) {
        if(enable == compact)return;
        if(enable) {
            wasMaximized=Window.WindowState==WindowState.Maximized;
            fullBounds=wasMaximized ? Window.RestoreBounds : new Rect(Window.Left,Window.Top,Window.Width,Window.Height);
            var position=Window.PointToScreen(new Point(Math.Max(0,Window.ActualWidth),0));
            var source=PresentationSource.FromVisual(Window);
            var logical=source.CompositionTarget.TransformFromDevice.Transform(position);
            Window.WindowState=WindowState.Normal;
            Window.MinWidth=0; Window.MinHeight=0; Window.ResizeMode=ResizeMode.NoResize;
            CompactSize(logical);
        } else {
            Window.ResizeMode=ResizeMode.CanResize;
            Window.MinWidth=725; Window.MinHeight=485; Window.Width=fullBounds.Width; Window.Height=fullBounds.Height;
            Window.Left=fullBounds.Left; Window.Top=fullBounds.Top;
            if(wasMaximized)Window.WindowState=WindowState.Maximized;
        }
        compact=enable;
        compactSwitch.IsChecked=enable;
        restoreSwitch.IsChecked=enable;
        fullView.Visibility=enable ? Visibility.Collapsed : Visibility.Visible;
        compactView.Visibility=enable ? Visibility.Visible : Visibility.Collapsed;
        Draw();
        Motion.Enter(enable ? (UIElement)compactView : fullView);
        (enable ? restoreSwitch : compactSwitch).Focus();
    }

    void DrawCompact() {
        quietCompact.Content=Ui.QuietMark();
        if(!String.IsNullOrEmpty(T.QuietIcon)){
            try{quietCompact.Content=new Image{Source=Ui.Picture(Convert.FromBase64String(T.QuietIcon),32),Width=16,Height=16};}
            catch(FormatException){}catch(System.IO.IOException){}catch(NotSupportedException){}
        }
        quietCompact.Background=P.Quiet ? Ui.Gradient(T.Button,T.Accent) : Ui.Paint("#211B2C");
        quietCompact.ToolTip=P.Quiet?"Не беспокоить · выключить":"Не беспокоить · включить";
        AutomationProperties.SetName(quietCompact,(string)quietCompact.ToolTip);
        compactRows.Children.Clear();
        foreach(var entry in P.Programs)compactRows.Children.Add(ProgramCard(entry,true));
        if(compactRows.Children.Count==0)compactRows.Children.Add(Ui.Text("В этом профиле пока нет приложений."));
    }
}
}
