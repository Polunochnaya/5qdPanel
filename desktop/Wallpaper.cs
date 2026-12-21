using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace PanelDesktop {
internal sealed partial class Desktop {
    string showing,wallTone;
    static string WallFile(string id){
        Guid g;if(!Guid.TryParseExact(id,"N",out g))throw new IOException("Некорректный фон.");
        return Path.Combine(Store.Root,"Wallpapers",g.ToString("N")+".image");
    }
    static int ExifOrientation(BitmapFrame frame){
        var m=frame.Metadata as BitmapMetadata;
        const string key="/app1/ifd/{ushort=274}";
        return m==null||!m.ContainsQuery(key)?1:Convert.ToInt32(m.GetQuery(key));
    }
    static BitmapSource ReadWallpaper(string file){
        if(new FileInfo(file).Length>160*1024*1024)throw new IOException("Выбери изображение до 160 МБ.");
        using(var stream=File.OpenRead(file)){
            int a=stream.ReadByte(),b=stream.ReadByte();stream.Position=0;
            if(!((a==137&&b==80)||(a==255&&b==216)||(a==66&&b==77)))
                throw new IOException("Выбери неподвижное изображение PNG, JPEG или BMP.");
            var decoder=BitmapDecoder.Create(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.None);
            if(!(decoder is JpegBitmapDecoder||decoder is PngBitmapDecoder||decoder is BmpBitmapDecoder))
                throw new IOException("Поддерживаются только PNG, JPEG и BMP.");
            var image=decoder.Frames[0];
            int w=image.PixelWidth,h=image.PixelHeight;
            if(w<=0||h<=0||w>16384||h>16384||(long)w*h>40000000)throw new IOException("Слишком большое разрешение фона.");
            int o=decoder is JpegBitmapDecoder?ExifOrientation(image):1;
            var bitmap=new BitmapImage();
            using(var src=File.OpenRead(file)){
                bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;
                if(Math.Max(w,h)>4096){if(w>=h)bitmap.DecodePixelWidth=4096;else bitmap.DecodePixelHeight=4096;}
                bitmap.StreamSource=src;bitmap.EndInit();bitmap.Freeze();
            }
            var tx=new TransformGroup();
            if(o==2||o==4||o==5||o==7)tx.Children.Add(new ScaleTransform(-1,1));
            if(o==3||o==4)tx.Children.Add(new RotateTransform(180));
            if(o==6||o==7)tx.Children.Add(new RotateTransform(90));
            if(o==5||o==8)tx.Children.Add(new RotateTransform(270));
            if(tx.Children.Count==0)return bitmap;
            var oriented=new TransformedBitmap(bitmap,tx);oriented.Freeze();return oriented;
        }
    }
    // A single, immutable indexed image. No clock, worker or per-frame updates.
    static BitmapSource Pattern(Theme t){
        var source=(BitmapSource)Ui.Picture(Ui.Resource("pattern-mask.png"));
        int w=source.PixelWidth,h=source.PixelHeight;
        if(source.Format!=PixelFormats.Gray8)source=new FormatConvertedBitmap(source,PixelFormats.Gray8,null,0);
        var pixels=new byte[w*h];
        source.CopyPixels(pixels,w,0);
        var bg=(Color)ColorConverter.ConvertFromString(t.Background);
        var tint=(Color)ColorConverter.ConvertFromString(t.Id=="5qdPanel"&&!t.UseAccentTints?"#950DFB":t.Accent);
        double strength=SurfaceTheme.Light ? .105:.33;
        var colors=Enumerable.Range(0,256).Select(i=>SurfaceTheme.Tint(bg,tint,strength*i/255.0)).ToList();
        var bitmap=BitmapSource.Create(w,h,96,96,PixelFormats.Indexed8,new BitmapPalette(colors),pixels,w);
        bitmap.Freeze();return bitmap;
    }
    void LoadWallpaper(BitmapSource selected=null){
        string id=data.Wallpaper;
        string tone=id=="builtin"?T.Id+T.UseAccentTints+T.Accent+T.Background:SurfaceTheme.Light?"light":"dark";
        if(showing==id&&wallTone==tone)return;
        if(id=="solid")backdrop.Background=null;
        else{
            if(id!="builtin"&&selected==null){
                try{selected=ReadWallpaper(WallFile(id));}
                catch(Exception e){
                    Record(null,"Выбранный фон недоступен · "+e.Message);
                    id=data.Wallpaper="builtin";tone=T.Id+T.UseAccentTints+T.Accent+T.Background;
                }
            }
            var brush=new ImageBrush(selected??Pattern(T)){
                TileMode=TileMode.None,Stretch=Stretch.UniformToFill,
                AlignmentX=AlignmentX.Center,AlignmentY=AlignmentY.Center,
                Opacity=id=="builtin"?1:(SurfaceTheme.Light ? .19:.45)
            };
            brush.Freeze();backdrop.Background=brush;
        }
        showing=id;wallTone=tone;
    }
    void ChangeWallpaper(string mode){
        var previous=data.Wallpaper;BitmapSource next=null;string path=null;
        if(mode=="file"){
            var picker=new OpenFileDialog{Title="Фон панели",Filter="Изображения|*.png;*.jpg;*.jpeg;*.bmp",CheckFileExists=true};
            if(picker.ShowDialog(Window)!=true)return;
            if(new FileInfo(picker.FileName).Length>160*1024*1024)throw new IOException("Выбери изображение до 160 МБ.");
            mode=Store.Id();path=WallFile(mode);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.Copy(picker.FileName,path);
            try{next=ReadWallpaper(path);}
            catch(Exception ex){File.Delete(path);throw new IOException("Не удалось открыть изображение. "+ex.Message);}
        }
        data.Wallpaper=mode;
        try{Save();}catch{
            data.Wallpaper=previous;
            if(path!=null&&File.Exists(path))File.Delete(path);
            throw;
        }
        LoadWallpaper(next);Draw();
    }
    void Appearance(){
        var section=new StackPanel();
        section.Children.Add(Ui.Title("Фон панели",17));
        section.Children.Add(Ui.Text(showing=="builtin"?"Фирменный узор 5QUAD":showing=="solid"?"Сплошной цвет активной темы":"Своё изображение",13));
        section.Children.Add(Ui.Row(Ui.Button("Сменить фон…",delegate{ChangeWallpaper("file");}),
            Ui.Button("Сплошной цвет",delegate{ChangeWallpaper("solid");}),Ui.Button("Вернуть узор",delegate{ChangeWallpaper("builtin");})));
        pages.Children.Add(Ui.Card(section));

        pages.Children.Add(Ui.Row(Ui.Button("＋  Новая тема",delegate{EditTheme(null);}),Ui.Button("Значок «Не беспокоить»",QuietIconSettings),Ui.Button("Меню и обводки",MenuColor)));
        foreach(var t in data.Themes){
            var left=new StackPanel();left.Children.Add(Ui.Title(t.Name,17));
            left.Children.Add(new Border{Height=5,Width=110,CornerRadius=new CornerRadius(2),HorizontalAlignment=HorizontalAlignment.Left,Background=Ui.Gradient(t.Accent,t.End),Margin=new Thickness(0,7,0,0)});
            var use=Ui.Button(t==T?"Выбрана":"Применить",delegate{P.Theme=t.Id;ThemeApply();Save();Draw();SetWidget();});use.IsEnabled=t!=T;
            var card=Ui.Card(Ui.Pair(left,Ui.Row(use,Ui.Button("Изменить",delegate{EditTheme(t);}))));
            Reorder(card,data.Themes,t);pages.Children.Add(card);
        }
    }
    void MenuColor(){
        var f=new FormBox(Window,"Меню и обводки",480);f.Window.Height=410;
        var a=ColorInput(f,"Начало градиента · #RRGGBB",T.Accent);
        var b=ColorInput(f,"Конец градиента · #RRGGBB",T.End);
        var value=ColorInput(f,"Цвет меню и списков · оставь пустым для цвета окна",T.MenuBackground);
        if(f.Run(delegate{
            string hex=value.Text.Trim();
            if(!Store.ColorOk(a.Text.Trim())||!Store.ColorOk(b.Text.Trim())||(hex!=""&&!Store.ColorOk(hex)))throw new IOException("Укажи цвет в формате #8154EF.");
            T.Accent=a.Text.Trim();T.End=b.Text.Trim();T.MenuBackground=hex;Save();
        })){ThemeApply();Draw();}
    }
    void QuietIconSettings(){
        var f=new FormBox(Window,"Не беспокоить",460);f.Window.Height=315;
        var t=Store.Clone(T);
        var color=ColorInput(f,"Цвет кнопки · #RRGGBB",t.Button);
        f.Fields.Children.Add(Ui.Row(Ui.Button("Выбрать значок…",delegate{
            var d=new OpenFileDialog{Filter="Изображение|*.png;*.jpg;*.jpeg;*.bmp"};if(d.ShowDialog(f.Window)!=true)return;
            if(new FileInfo(d.FileName).Length>12*1024*1024)throw new IOException("Выбери изображение до 12 МБ.");
            var image=(BitmapSource)Ui.Picture(File.ReadAllBytes(d.FileName),64);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));using(var m=new MemoryStream()){encoder.Save(m);t.QuietIcon=Convert.ToBase64String(m.ToArray());}
        }),Ui.Button("Вернуть круг с чертой",delegate{t.QuietIcon="";})));
        if(f.Run(delegate{
            if(!Store.ColorOk(color.Text.Trim()))throw new IOException("Укажи цвет в формате #8154EF.");
            T.Button=color.Text.Trim();T.QuietIcon=t.QuietIcon;Save();
        })){ThemeApply();Draw();SetWidget();}
    }
    void EditTheme(Theme orig){
        var t=Store.Clone(orig??T);if(orig==null){t.Id=Store.Id();t.Name="Своя тема";}
        var f=new FormBox(Window,"Цвета темы");f.Window.Height=Math.Min(555,SystemParameters.WorkArea.Height*.88);
        var n=f.Input("Название",t.Name);
        var title=ColorInput(f,"Шапка · #RRGGBB или пусто для цвета окна",t.TitleBackground);
        var glow=ColorInput(f,"Подсветка кнопок и переключателей · #RRGGBB",t.Glow);
        var sidebar=ColorInput(f,"Боковая панель · #RRGGBB",t.Sidebar);
        var surface=showing=="solid"?ColorInput(f,"Сплошной фон · #RRGGBB",t.Background):null;
        if(orig!=null&&!Store.Preset(orig.Id)&&data.Themes.Count>1)f.Fields.Children.Add(Ui.Button("Удалить тему",delegate{
            if(!Ui.Ask("Удалить тему «"+orig.Name+"»?"))return;
            data.Themes.Remove(orig);foreach(var p in data.Profiles.Where(p=>p.Theme==orig.Id))p.Theme=data.Themes[0].Id;
            Save();ThemeApply();f.Window.Close();Draw();SetWidget();
        }));
        if(f.Run(delegate{
            t.Name=FormBox.Name(n);t.TitleBackground=title.Text.Trim();t.Sidebar=sidebar.Text.Trim();t.Glow=glow.Text.Trim();
            if(surface!=null)t.Background=surface.Text.Trim();
            if(!t.ValidSurfaces())throw new IOException("Используй цвет в формате #8154EF.");
            if(orig==null)data.Themes.Add(t);else data.Themes[data.Themes.IndexOf(orig)]=t;P.Theme=t.Id;Save();
        })){ThemeApply();Draw();SetWidget();}
    }
}
}
