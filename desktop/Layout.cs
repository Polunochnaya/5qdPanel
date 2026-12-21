using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Markup;
using Microsoft.Win32;

namespace PanelDesktop {
internal static class Ui {
    internal static Brush Paint(string hex){var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));b.Freeze();return b;}
    internal static LinearGradientBrush Gradient(string a,string b){return new LinearGradientBrush((Color)ColorConverter.ConvertFromString(a),(Color)ColorConverter.ConvertFromString(b),30);}
    internal static TextBlock Text(string value,double size=14,string color="#E6E0EC"){
        var t=new TextBlock{Text=value,FontSize=size,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
        t.SetResourceReference(TextBlock.ForegroundProperty,color);return t;
    }
    internal static TextBlock Title(string value,double size){var t=Text(value,size,"#FFFFFF");t.FontWeight=FontWeights.SemiBold;return t;}
    internal static Button Button(string value,Action action){var b=new Button{Content=value};b.Click+=delegate{Guard(action);};return b;}
    internal static void Guard(Action action){try{action();}catch(Exception e){Warn(e.Message);}}
    internal static Window Owner(){return Application.Current==null?null:Application.Current.Windows.OfType<Window>().FirstOrDefault(w=>w.IsActive&&w.IsVisible);}
    internal static bool Ask(string text){return PanelUI.Notice.Show(Owner(),"Подтверждение",text,"Да","Отмена");}
    internal static void Warn(string text){PanelUI.Notice.Show(Owner(),"5qdPanel",text,"Понятно",null);}
    internal static Grid QuietMark(Brush ink=null){
        ink=ink??SurfaceTheme.Get("AppInk");
        var grid=new Grid{Width=17,Height=17};grid.Children.Add(new System.Windows.Shapes.Ellipse{Stroke=ink,StrokeThickness=1.8});grid.Children.Add(new Border{Background=ink,Width=9,Height=2,CornerRadius=new CornerRadius(1)});return grid;
    }
    internal static WrapPanel Row(params UIElement[] elements){var p=new WrapPanel{Margin=new Thickness(0,5,0,8)};foreach(var e in elements)p.Children.Add(e);return p;}
    internal static Border Card(UIElement content){var card=new Border{Child=content,Background=SurfaceTheme.Get("CardSurface"),BorderBrush=SurfaceTheme.Get("CardEdge"),SnapsToDevicePixels=true,UseLayoutRounding=true,BorderThickness=new Thickness(1.5),CornerRadius=new CornerRadius(11),Padding=new Thickness(14.5,11.5,14.5,11.5),Margin=new Thickness(0,0,0,9)};return card;}
    internal static DockPanel Pair(UIElement left,UIElement right){var p=new DockPanel();DockPanel.SetDock(right,Dock.Right);p.Children.Add(right);p.Children.Add(left);return p;}
    internal static UIElement Glyph(string code,double size=16){return new TextBlock{Text=code,FontFamily=new FontFamily("Segoe MDL2 Assets"),FontSize=size,Foreground=SurfaceTheme.Get("AppInk"),VerticalAlignment=VerticalAlignment.Center};}
    internal static ImageSource Picture(byte[] bytes,int width=0){
        using(var s=new MemoryStream(bytes)){var b=new BitmapImage();b.BeginInit();if(width>0)b.DecodePixelWidth=width;b.CacheOption=BitmapCacheOption.OnLoad;b.StreamSource=s;b.EndInit();b.Freeze();return b;}
    }
    internal static byte[] Resource(string n){using(var s=typeof(Ui).Assembly.GetManifestResourceStream(n))using(var m=new MemoryStream()){if(s==null)throw new IOException(n);s.CopyTo(m);return m.ToArray();}}
    internal static TextBox EntryBox(string value) {
        var box=new TextBox{Text=value??""};
        var menu=new ContextMenu();
        var commands=new[]{System.Windows.Input.ApplicationCommands.Undo,System.Windows.Input.ApplicationCommands.Redo,
            System.Windows.Input.ApplicationCommands.Cut,System.Windows.Input.ApplicationCommands.Copy,System.Windows.Input.ApplicationCommands.Paste,
            System.Windows.Input.ApplicationCommands.SelectAll};
        string[] labels={"Отменить","Повторить","Вырезать","Копировать","Вставить","Выделить всё"};
        for(int i=0;i<commands.Length;i++)menu.Items.Add(new MenuItem{Header=labels[i],Command=commands[i],CommandTarget=box});
        box.ContextMenu=menu;return box;
    }
    internal static Button QuietButton(Theme t,bool on,Action click){
        var b=Button("",click);b.Padding=new Thickness(11,7,13,7);b.Background=SurfaceTheme.Get(on?"ActiveSurface":"ActionSurface");
        var row=new StackPanel{Orientation=Orientation.Horizontal};UIElement icon=null;
        if(t.QuietIcon.Length!=0){try{icon=new Image{Source=Picture(Convert.FromBase64String(t.QuietIcon),32),Width=18,Height=18};}catch(Exception){}}
        if(icon==null)icon=QuietMark(SurfaceTheme.Get("ActionInk"));
        row.Children.Add(icon);var label=Text(on?"Не беспокоить · вкл":"Не беспокоить",13,"ActionInk");label.Margin=new Thickness(8,0,0,0);row.Children.Add(label);b.Content=row;return b;
    }
}
internal sealed class FormBox {
    internal readonly Window Window;internal readonly StackPanel Fields=new StackPanel();readonly Button ok;readonly Button cancel;
    internal FormBox(Window owner,string title,double width=510){
        Window=new Window{Title=title,Width=width,Height=Math.Min(670,SystemParameters.WorkArea.Height*.88),MinWidth=360,WindowStartupLocation=WindowStartupLocation.CenterOwner,Owner=owner,ShowInTaskbar=false,Icon=owner.Icon};
        SurfaceTheme.Bind(Window);Motion.DialogOut(Window);
        var dock=new DockPanel{Margin=new Thickness(23)};var h=Ui.Title(title,23);h.Margin=new Thickness(0,0,0,15);DockPanel.SetDock(h,Dock.Top);dock.Children.Add(h);
        ok=new Button{Content="Сохранить",MinWidth=100,IsDefault=true};cancel=new Button{Content="Отмена",IsCancel=true};
        var foot=Ui.Row(cancel,ok);foot.HorizontalAlignment=HorizontalAlignment.Right;DockPanel.SetDock(foot,Dock.Bottom);dock.Children.Add(foot);
        dock.Children.Add(new ScrollViewer{Content=Fields,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Padding=new Thickness(0,0,9,0)});Window.Content=dock;
    }
    internal void Label(string s){var t=Ui.Text(s,13,"#CCBFD7");t.Margin=new Thickness(0,7,0,4);Fields.Children.Add(t);}
    internal TextBox Input(string caption,string value){Label(caption);var t=Ui.EntryBox(value);Fields.Children.Add(t);return t;}
    internal CheckBox Check(string caption,bool value){var t=new CheckBox{Content=caption,IsChecked=value};Fields.Children.Add(t);return t;}
    internal ComboBox Choose(string caption,string[] labels,int index){Label(caption);var b=new ComboBox{ItemsSource=labels,SelectedIndex=labels.Length==0?-1:Math.Max(0,Math.Min(index,labels.Length-1))};Fields.Children.Add(b);return b;}
    internal void View(){ok.Visibility=Visibility.Collapsed;cancel.Content="Закрыть";Window.ShowDialog();}
    internal bool Run(Action save,string action="Сохранить"){ok.Content=action;ok.Click+=delegate{Ui.Guard(delegate{save();Window.DialogResult=true;});};return Window.ShowDialog()==true;}
    internal static string Name(TextBox b){var v=b.Text.Trim();if(v.Length==0||v.Length>150)throw new IOException("Введи название длиной до 150 символов.");return v;}
    internal static int Number(TextBox b,int min,int max){int n;if(!Int32.TryParse(b.Text,out n)||n<min||n>max)throw new IOException("Допустимый диапазон: "+min+"–"+max);return n;}
}
}
