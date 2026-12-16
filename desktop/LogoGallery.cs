using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace PanelDesktop {
internal static class LogoGallery {
    static int Number(byte[] b,int at){return (b[at]<<24)|(b[at+1]<<16)|(b[at+2]<<8)|b[at+3];}
    static bool Header(byte[] b,int limit){
        byte[] sig={137,80,78,71,13,10,26,10};
        return b.Length>=33 && sig.SequenceEqual(b.Take(8)) && Number(b,12)==0x49484452 &&
            Number(b,16)>0 && Number(b,16)<=limit && Number(b,20)>0 && Number(b,20)<=limit;
    }
    internal static bool Valid(string png){
        try{return Header(Convert.FromBase64String(png),192);}catch(FormatException){return false;}
    }
    internal static AppLogo Import(string file){
        if(new FileInfo(file).Length>12*1024*1024)throw new IOException("Выбери PNG до 12 МБ.");
        var bytes=File.ReadAllBytes(file);
        if(!Header(bytes,8192))throw new IOException("Нужен PNG с размером каждой стороны до 8192 пикселей.");
        using(var input=new MemoryStream(bytes)){
            var img=new BitmapImage();img.BeginInit();img.CacheOption=BitmapCacheOption.OnLoad;
            if(Number(bytes,16)>=Number(bytes,20))img.DecodePixelWidth=Math.Min(192,Number(bytes,16));else img.DecodePixelHeight=Math.Min(192,Number(bytes,20));
            img.StreamSource=input;img.EndInit();img.Freeze();
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(img));
            using(var output=new MemoryStream()){
                encoder.Save(output);
                return new AppLogo{Name=Path.GetFileNameWithoutExtension(file),Path=file,Png=Convert.ToBase64String(output.ToArray())};
            }
        }
    }
    internal static Image Icon(AppLogo logo,double size){
        return new Image{Source=Ui.Picture(Convert.FromBase64String(logo.Png)),Width=size,Height=size,Stretch=Stretch.Uniform};
    }
}
internal sealed partial class Desktop {
    Button LogoButton(Entry entry){
        var b=Ui.Button("",delegate{ChooseLogo(entry);});b.Width=46;b.Height=46;b.Padding=new Thickness(5);b.Margin=new Thickness(0,0,13,0);b.ToolTip="Выбрать логотип";
        var l=data.Logos.FirstOrDefault(x=>x.Id==entry.LogoId);b.Content=l==null?(object)Ui.Text("＋",24,"#D7B5F8"):LogoGallery.Icon(l,32);
        return b;
    }
    void ChooseLogo(Entry e){
        var f=new FormBox(Window,"Логотип приложения",550);var gallery=new WrapPanel();
        Action redraw=null;
        redraw=delegate{
            gallery.Children.Clear();
            if(data.Logos.Count==0)gallery.Children.Add(Ui.Text("Добавь первый PNG. Его можно будет назначать другим приложениям."));
            foreach(var logo in data.Logos){
                var b=Ui.Button("",delegate{e.LogoId=logo.Id;Save();f.Window.Close();Draw();});
                b.ToolTip=logo.Name;b.Padding=new Thickness(8);b.Content=LogoGallery.Icon(logo,52);
                if(e.LogoId==logo.Id)b.SetResourceReference(Control.BorderBrushProperty,"End");
                System.Windows.Automation.AutomationProperties.SetName(b,logo.Name);
                var menu=new ContextMenu();var del=new MenuItem{Header="Удалить логотип"};
                del.Click+=delegate{Ui.Guard(delegate{
                    if(!Ui.Ask("Удалить «"+logo.Name+"» из галереи и снять его со всех приложений?"))return;
                    foreach(var app in data.Profiles.SelectMany(p=>p.Programs).Where(x=>x.LogoId==logo.Id))app.LogoId="";
                    data.Logos.Remove(logo);Save();redraw();Draw();
                });};menu.Items.Add(del);b.ContextMenu=menu;gallery.Children.Add(b);
            }
        };
        f.Fields.Children.Add(Ui.Row(Ui.Button("Добавить PNG…",delegate{
            var d=new OpenFileDialog{Filter="PNG|*.png",CheckFileExists=true};
            if(d.ShowDialog(f.Window)!=true)return;
            var l=LogoGallery.Import(d.FileName);
            if(!data.Logos.Any(x=>x.Png==l.Png)){
                data.Logos.Add(l);
                try{Save();}catch{data.Logos.Remove(l);throw;}
            }
            redraw();
        }),Ui.Button("Снять с приложения",delegate{e.LogoId="";Save();f.Window.Close();Draw();})));
        f.Fields.Children.Add(gallery);redraw();f.View();
    }
}
}
