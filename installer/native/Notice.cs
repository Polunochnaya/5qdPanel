using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;

namespace PanelUI {
internal static class Notice {
    internal static bool Show(Window owner,string title,string message,string accept,string cancel) {
        var dialog=new Window { Width=Math.Min(440,SystemParameters.WorkArea.Width), SizeToContent=SizeToContent.Height,
            MaxHeight=SystemParameters.WorkArea.Height*.88, WindowStyle=WindowStyle.None, ResizeMode=ResizeMode.NoResize,
            ShowInTaskbar=owner==null, WindowStartupLocation=WindowStartupLocation.CenterScreen,Title=title,
            Background=Brushes.Transparent, AllowsTransparency=true, UseLayoutRounding=true };
        if(owner!=null && owner.IsVisible){
            dialog.Owner=owner;dialog.WindowStartupLocation=WindowStartupLocation.CenterOwner;dialog.Icon=owner.Icon;
            foreach(var key in new object[]{typeof(Button),"HoverRing","PressFace","violet"}){
                var value=owner.TryFindResource(key);
                if(value!=null)dialog.Resources[key]=value;
            }
        }
        var brush=dialog.TryFindResource("Outline") as Brush??new LinearGradientBrush(Color.FromRgb(129,84,239),Color.FromRgb(194,152,250),25);
        var bg=dialog.TryFindResource("AppSurface") as Brush??new SolidColorBrush(Color.FromRgb(14,12,19));
        var ink=dialog.TryFindResource("AppInk") as Brush??Brushes.White;
        var stack=new StackPanel();
        var top=new DockPanel { Background=Brushes.Transparent };
        top.MouseLeftButtonDown+=delegate(object s,MouseButtonEventArgs e){if(e.LeftButton==MouseButtonState.Pressed)dialog.DragMove();};
        var close=new Button { Content="×", Width=32, Height=31, Padding=new Thickness(0), MinHeight=0, FontSize=18, IsCancel=true, ToolTip=cancel??accept };
        DockPanel.SetDock(close,Dock.Right);top.Children.Add(close);
        top.Children.Add(new TextBlock{Text=title,Foreground=ink,FontSize=19,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap});
        stack.Children.Add(top);
        stack.Children.Add(new ScrollViewer { MaxHeight=SystemParameters.WorkArea.Height*.5,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            Content=new TextBlock { Text=message, FontSize=15, Foreground=ink, TextWrapping=TextWrapping.Wrap, Margin=new Thickness(0,14,4,19) } });
        var row=new StackPanel { Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right };
        if(cancel!=null)row.Children.Add(new Button{Content=cancel,IsCancel=true,IsDefault=true,MinWidth=92});
        var yes=new Button{Content=accept,MinWidth=92,IsDefault=cancel==null,Background=dialog.TryFindResource("ActionSurface") as Brush??new SolidColorBrush(Color.FromRgb(95,55,167)),Foreground=dialog.TryFindResource("ActionInk") as Brush??Brushes.White};
        yes.Click+=delegate{dialog.DialogResult=true;};
        row.Children.Add(yes);stack.Children.Add(row);
        dialog.Content=new Border { BorderBrush=brush, Background=bg, BorderThickness=new Thickness(1.6),CornerRadius=new CornerRadius(14),Padding=new Thickness(22,16,19,17),Child=stack };
        if(SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast)
            dialog.Loaded+=delegate{dialog.BeginAnimation(UIElement.OpacityProperty,new System.Windows.Media.Animation.DoubleAnimation(0,1,TimeSpan.FromMilliseconds(125)));};
        return dialog.ShowDialog()==true;
    }
}
}
