using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace PanelDesktop {
// One logical GIF canvas. Decode frame rectangles on demand, honouring the previous
// frame's disposal code before drawing the next, including restore-to-previous.
internal sealed class Wallpaper : IDisposable {
    internal readonly ImageBrush Brush;
    readonly MemoryStream stream;
    readonly GifBitmapDecoder gif;
    readonly WriteableBitmap canvas;
    readonly int width,height;
    int[] pixels,backup,patch;
    int index,disposal;
    Int32Rect last;
    internal int Delay {get;private set;}
    internal bool Animated {get{return gif!=null&&gif.Frames.Count>1;}}
    static int Query(BitmapFrame frame,string key,int fallback){
        var m=frame.Metadata as BitmapMetadata;
        if(m==null||!m.ContainsQuery(key))return fallback;
        var raw=m.GetQuery(key);return raw==null?fallback:Convert.ToInt32(raw);
    }
    static void CheckSize(int w,int h,long limit){
        if(w<=0||h<=0||w>16384||h>16384||(long)w*h>limit)throw new IOException("Слишком большое разрешение фона.");
    }
    internal Wallpaper(byte[] bytes){
        stream=new MemoryStream(bytes,false);
        // Keep the GIF stream open and avoid retaining a decoded bitmap for every frame.
        var decoder=BitmapDecoder.Create(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.None);
        gif=decoder as GifBitmapDecoder;
        BitmapSource source;
        if(gif!=null){
            width=BitConverter.ToUInt16(bytes,6);height=BitConverter.ToUInt16(bytes,8);
            CheckSize(width,height,10000000);
            if(gif.Frames.Count>2000)throw new IOException("Выбери GIF до 2000 кадров.");
            pixels=new int[width*height];canvas=new WriteableBitmap(width,height,96,96,PixelFormats.Pbgra32,null);
            source=canvas;Advance();
        }else{
            if(!(decoder is JpegBitmapDecoder || decoder is PngBitmapDecoder || decoder is BmpBitmapDecoder))
                throw new IOException("Поддерживаются PNG, JPEG, BMP и GIF.");
            var image=decoder.Frames[0];CheckSize(image.PixelWidth,image.PixelHeight,40000000);
            source=(BitmapSource)Ui.Picture(bytes);
            if(decoder is JpegBitmapDecoder){
                int o=Query(image,"/app1/ifd/{ushort=274}",1);
                var tx=new TransformGroup();
                if(o==2||o==4||o==5||o==7)tx.Children.Add(new ScaleTransform(-1,1));
                if(o==3||o==4)tx.Children.Add(new RotateTransform(180));
                if(o==6||o==7)tx.Children.Add(new RotateTransform(90));
                if(o==5||o==8)tx.Children.Add(new RotateTransform(270));
                if(tx.Children.Count!=0){source=new TransformedBitmap(source,tx);source.Freeze();}
            }
        }
        Brush=new ImageBrush(source){TileMode=TileMode.None,Stretch=Stretch.UniformToFill,
            AlignmentX=AlignmentX.Center,AlignmentY=AlignmentY.Center,Opacity=.64};
    }
    internal void Advance(){
        if(index==0)Array.Clear(pixels,0,pixels.Length);
        else if(disposal==2){
            for(int y=last.Y;y<last.Y+last.Height;y++)Array.Clear(pixels,y*width+last.X,last.Width);
        }else if(disposal==3&&backup!=null)Array.Copy(backup,pixels,pixels.Length);
        var frame=gif.Frames[index];
        int x0=Query(frame,"/imgdesc/Left",0),y0=Query(frame,"/imgdesc/Top",0);
        int w=frame.PixelWidth,h=frame.PixelHeight;
        if(x0<0||y0<0||w>width-x0||h>height-y0)throw new IOException("Повреждён кадр GIF.");
        disposal=Query(frame,"/grctlext/Disposal",0);
        last=new Int32Rect(x0,y0,w,h);
        if(disposal==3){
            if(backup==null)backup=new int[pixels.Length];
            Array.Copy(pixels,backup,pixels.Length);
        }
        if(patch==null||patch.Length<w*h)patch=new int[w*h];
        new FormatConvertedBitmap(frame,PixelFormats.Pbgra32,null,0).CopyPixels(patch,w*4,0);
        for(int y=0;y<h;y++){
            int dest=(y0+y)*width+x0,src=y*w;
            for(int x=0;x<w;x++){
                int pixel=patch[src+x];if((pixel>>24)!=0)pixels[dest+x]=pixel;
            }
        }
        canvas.WritePixels(new Int32Rect(0,0,width,height),pixels,width*4,0);
        int cs=Query(frame,"/grctlext/Delay",10);
        Delay=cs<=1?100:cs*10;
        index=(index+1)%gif.Frames.Count;
    }
    public void Dispose(){stream.Dispose();}
}
internal sealed partial class Desktop {
    ImageBrush builtin;
    Wallpaper custom;
    string showing;
    readonly DispatcherTimer frames=new DispatcherTimer(DispatcherPriority.Background);
    static string WallFile(string id){
        Guid g;if(!Guid.TryParseExact(id,"N",out g))throw new IOException("Некорректный фон.");
        return Path.Combine(Store.Root,"Wallpapers",g.ToString("N")+".image");
    }
    static byte[] WallBytes(string path){
        if(new FileInfo(path).Length>48*1024*1024)throw new IOException("Выбери фон до 48 МБ.");
        return File.ReadAllBytes(path);
    }
    void FreeWallpaper(){
        frames.Stop();frames.Tick-=NextFrame;
        if(custom!=null)custom.Dispose();
        custom=null;showing=null;
    }
    void WallpaperVisibility(){
        frames.Stop();
        if(data.AnimateWallpaper&&custom!=null&&custom.Animated&&Window.IsVisible&&Window.WindowState!=WindowState.Minimized){
            frames.Interval=TimeSpan.FromMilliseconds(custom.Delay);frames.Start();
        }
    }
    void NextFrame(object sender,EventArgs args){
        frames.Stop();
        if(custom==null||!data.AnimateWallpaper||!Window.IsVisible||Window.WindowState==WindowState.Minimized)return;
        try{custom.Advance();WallpaperVisibility();}
        catch(Exception e){FreeWallpaper();backdrop.Background=builtin;Record(null,"Ошибка GIF · "+e.Message);}
    }
    void SetWallpaper(string id,Wallpaper candidate){
        if(id=="builtin" && candidate==null){
            try{
                candidate=new Wallpaper(Ui.Resource("panel-drift.gif"));
                candidate.Brush.Opacity=builtin.Opacity;
            }catch(Exception error){Record(null,"Фирменная анимация недоступна · "+error.Message);}
        }
        FreeWallpaper();showing=id;custom=candidate;
        backdrop.Background=id=="solid"?null:candidate==null?builtin:candidate.Brush;
        frames.Tick+=NextFrame;WallpaperVisibility();
    }
    void LoadWallpaper(){
        if(data.Wallpaper==showing){WallpaperVisibility();return;}
        var id=data.Wallpaper;
        try{SetWallpaper(id,id=="builtin"||id=="solid"?null:new Wallpaper(WallBytes(WallFile(id))));}
        catch(Exception ex){SetWallpaper("builtin",null);Record(null,"Выбранный фон недоступен · "+ex.Message);}
    }
    void ChangeWallpaper(string mode){
        var previous=data.Wallpaper;Wallpaper next=null;string path=null;
        if(mode=="file"){
            var picker=new OpenFileDialog{Title="Фон панели",Filter="Изображения и анимация|*.png;*.jpg;*.jpeg;*.bmp;*.gif",CheckFileExists=true};
            if(picker.ShowDialog(Window)!=true)return;
            var bytes=WallBytes(picker.FileName);
            try{next=new Wallpaper(bytes);}catch(Exception ex){throw new IOException("Не удалось открыть изображение. "+ex.Message);}
            mode=Store.Id();path=WallFile(mode);
            try{Directory.CreateDirectory(Path.GetDirectoryName(path));File.WriteAllBytes(path,bytes);}
            catch{next.Dispose();throw;}
        }
        data.Wallpaper=mode;
        try{Save();}catch{
            data.Wallpaper=previous;
            if(next!=null)next.Dispose();
            if(path!=null&&File.Exists(path))File.Delete(path);
            throw;
        }
        SetWallpaper(mode,next);Draw();
    }
    void Appearance(){
        var section=new StackPanel();
        section.Children.Add(Ui.Title("Фон панели",17));
        section.Children.Add(Ui.Text(showing=="builtin"?"Фирменный узор 5QUAD · GIF":showing=="solid"?"Сплошной цвет активной темы":custom!=null&&custom.Animated?"Анимированный GIF":"Своё изображение",13));
        section.Children.Add(Ui.Row(Ui.Button("Сменить фон…",delegate{ChangeWallpaper("file");}),
            Ui.Button("Сплошной цвет",delegate{ChangeWallpaper("solid");}),Ui.Button("Вернуть узор",delegate{ChangeWallpaper("builtin");})));
        if(custom!=null&&custom.Animated)section.Children.Add(Ui.Text(data.AnimateWallpaper?"Анимация включена · можно отключить в настройках":"Статичный кадр · анимация отключена в настройках",12));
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
        var a=f.Input("Начало градиента · #RRGGBB",T.Accent);
        var b=f.Input("Конец градиента · #RRGGBB",T.End);
        var value=f.Input("Цвет меню и списков · оставь пустым для цвета окна",T.MenuBackground);
        if(f.Run(delegate{
            string hex=value.Text.Trim();
            if(!Store.ColorOk(a.Text.Trim())||!Store.ColorOk(b.Text.Trim())||(hex!=""&&!Store.ColorOk(hex)))throw new IOException("Укажи цвет в формате #8154EF.");
            T.Accent=a.Text.Trim();T.End=b.Text.Trim();T.MenuBackground=hex;Save();
        })){ThemeApply();Draw();}
    }
    void QuietIconSettings(){
        var f=new FormBox(Window,"Не беспокоить",460);f.Window.Height=315;
        var t=Store.Clone(T);
        var color=f.Input("Цвет кнопки · #RRGGBB",t.Button);
        f.Fields.Children.Add(Ui.Row(Ui.Button("Выбрать значок…",delegate{
            var d=new OpenFileDialog{Filter="Изображение|*.png;*.jpg;*.jpeg;*.bmp"};if(d.ShowDialog(f.Window)!=true)return;
            if(new FileInfo(d.FileName).Length>12*1024*1024)throw new IOException("Выбери изображение до 12 МБ.");
            var image=(BitmapSource)Ui.Picture(File.ReadAllBytes(d.FileName),64);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));using(var m=new MemoryStream()){encoder.Save(m);t.QuietIcon=Convert.ToBase64String(m.ToArray());}
        }),Ui.Button("Вернуть круг с чертой",delegate{t.QuietIcon="";})));
        if(f.Run(delegate{
            if(!Store.ColorOk(color.Text.Trim()))throw new IOException("Укажи цвет в формате #8154EF.");
            T.Button=color.Text.Trim();T.QuietIcon=t.QuietIcon;Save();
        })){Draw();SetWidget();}
    }
    void EditTheme(Theme orig){
        var t=Store.Clone(orig??T);if(orig==null){t.Id=Store.Id();t.Name="Своя тема";}
        var f=new FormBox(Window,"Цвета темы");f.Window.Height=Math.Min(555,SystemParameters.WorkArea.Height*.88);
        var n=f.Input("Название",t.Name);
        var title=f.Input("Шапка · #RRGGBB или пусто для цвета окна",t.TitleBackground);
        var glow=f.Input("Подсветка кнопок и переключателей · #RRGGBB",t.Glow);
        var sidebar=f.Input("Боковая панель · #RRGGBB",t.Sidebar);
        var surface=showing=="solid"?f.Input("Сплошной фон · #RRGGBB",t.Background):null;
        if(orig!=null&&data.Themes.Count>1)f.Fields.Children.Add(Ui.Button("Удалить тему",delegate{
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
