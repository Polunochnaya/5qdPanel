using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace PanelDesktop {
internal sealed partial class Desktop {
    readonly Canvas layer=new Canvas{IsHitTestVisible=false,ClipToBounds=true};
    readonly Image decalImage=new Image{Stretch=Stretch.Uniform};
    readonly Border outline=new Border{BorderThickness=new Thickness(2),Visibility=Visibility.Collapsed,Background=Brushes.Transparent};
    FrameworkElement decalBar,headerBrand,body;
    Sticker draft;
    string displayed;
    Rect box,originBox;
    Point dragStart;
    int edgeX,edgeY;
    static string MediaPath(string name){return Path.Combine(Store.Root,"Media",name);}
    static int[] PixelsOf(BitmapSource source){
        var pixels=new int[source.PixelWidth*source.PixelHeight];
        new FormatConvertedBitmap(source,PixelFormats.Pbgra32,null,0).CopyPixels(pixels,source.PixelWidth*4,0);
        return pixels;
    }
    static BitmapSource Png(string file){
        if(new FileInfo(file).Length>24*1024*1024)throw new IOException("Выбери PNG до 24 МБ.");
        using(var stream=File.OpenRead(file)){
            var source=new PngBitmapDecoder(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.None).Frames[0];
            if(source.PixelWidth>8192||source.PixelHeight>8192||(long)source.PixelWidth*source.PixelHeight>16000000)
                throw new IOException("Выбери PNG до 16 мегапикселей со стороной до 8192 точек.");
            var image=BitmapSource.Create(source.PixelWidth,source.PixelHeight,96,96,PixelFormats.Pbgra32,null,PixelsOf(source),source.PixelWidth*4);
            image.Freeze();return image;
        }
    }
    void BuildSticker(DockPanel title,StackPanel brand){
        frame.Children.Add(layer);
        layer.Children.Add(decalImage);layer.Children.Add(outline);
        RenderOptions.SetBitmapScalingMode(decalImage,BitmapScalingMode.HighQuality);
        outline.SetResourceReference(Border.BorderBrushProperty,"Outline");
        decalBar=Ui.Row(Ui.Text("Тяни за центр или край",12),
            Ui.Button("Отмена",CancelSticker),Ui.Button("Закрепить",CommitSticker));
        decalBar.HorizontalAlignment=HorizontalAlignment.Center;decalBar.VerticalAlignment=VerticalAlignment.Top;
        decalBar.Margin=new Thickness(0);decalBar.Visibility=Visibility.Collapsed;
        foreach(var b in ((WrapPanel)decalBar).Children.OfType<Button>())b.Padding=new Thickness(9,4,9,4);
        ((TextBlock)((WrapPanel)decalBar).Children[0]).SetResourceReference(TextBlock.ForegroundProperty,"TitleInk");
        title.Children.Add(decalBar);
        headerBrand=brand;body=(FrameworkElement)((DockPanel)fullView).Children[1];

        layer.SizeChanged+=delegate{PlaceSticker();};
        outline.MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){
            dragStart=e.GetPosition(layer);originBox=box;PickEdges(dragStart);
            outline.CaptureMouse();e.Handled=true;
        };
        outline.MouseMove+=delegate(object sender,MouseEventArgs e){
            Point p=e.GetPosition(layer);
            if(!outline.IsMouseCaptured){PickEdges(p);return;}
            if(e.LeftButton!=MouseButtonState.Pressed){outline.ReleaseMouseCapture();return;}
            DragSticker(p-dragStart);
        };
        outline.MouseLeftButtonUp+=delegate{outline.ReleaseMouseCapture();};
        Window.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
            if(draft!=null&&e.Key==Key.Escape){CancelSticker();e.Handled=true;}
        };
        Window.IsVisibleChanged+=delegate{if(!Window.IsVisible)CancelSticker();};
        Window.Closed+=delegate{StopSounds();};
    }
    void PickEdges(Point p){
        double x=Math.Min(10,box.Width*.25),y=Math.Min(10,box.Height*.25);
        edgeX=p.X<=box.Left+x?-1:p.X>=box.Right-x?1:0;
        edgeY=p.Y<=box.Top+y?-1:p.Y>=box.Bottom-y?1:0;
        outline.Cursor=edgeX==0?(edgeY==0?Cursors.SizeAll:Cursors.SizeNS):
            edgeY==0?Cursors.SizeWE:edgeX==edgeY?Cursors.SizeNWSE:Cursors.SizeNESW;
    }
    static double Unit(double n){return Math.Max(0,Math.Min(1,n));}
    static Size Fitted(double w,double h,ImageSource source){
        double fit=Math.Min(w/source.Width,h/source.Height);
        return new Size(source.Width*fit,source.Height*fit);
    }
    void DragSticker(Vector delta){
        if(draft==null||layer.ActualWidth<=0||layer.ActualHeight<=0)return;
        double w=layer.ActualWidth,h=layer.ActualHeight;
        double x=originBox.Left,y=originBox.Top;
        Size fit=Fitted(w,h,decalImage.Source);
        if(edgeX==0&&edgeY==0){x+=delta.X;y+=delta.Y;}
        else{
            var axis=new Vector(edgeX*fit.Width,edgeY*fit.Height);
            draft.Scale=Math.Max(.06,Unit(originBox.Width/fit.Width+Vector.Multiply(delta,axis)/axis.LengthSquared));
            x+=(originBox.Width-fit.Width*draft.Scale)*(1-edgeX)*.5;
            y+=(originBox.Height-fit.Height*draft.Scale)*(1-edgeY)*.5;
        }
        draft.X=Unit(x/Math.Max(.001,w-fit.Width*draft.Scale));
        draft.Y=Unit(y/Math.Max(.001,h-fit.Height*draft.Scale));
        PlaceSticker();
    }
    void PlaceSticker(){
        if(decalImage.Source==null||layer.ActualWidth<=0||layer.ActualHeight<=0)return;
        var d=draft??data.Decal;
        double w=layer.ActualWidth,h=layer.ActualHeight;
        Size fit=Fitted(w,h,decalImage.Source);
        double width=fit.Width*d.Scale,height=fit.Height*d.Scale;
        box=new Rect((w-width)*d.X,(h-height)*d.Y,width,height);
        foreach(var element in new FrameworkElement[]{decalImage,outline}){
            element.Width=width;element.Height=height;
            Canvas.SetLeft(element,box.X);Canvas.SetTop(element,box.Y);
        }
    }
    void RefreshSticker(){
        layer.Margin=new Thickness(7,(compact?53*effectiveScale:38)+7,7,7);
        string id=(draft??data.Decal).Id;
        if(displayed!=id){
            displayed=id;decalImage.Source=null;
            if(id!="")try{decalImage.Source=Png(MediaPath(id+".png"));}
            catch(Exception e){Record(null,"Стикер недоступен · "+e.Message);}
        }
        bool editing=draft!=null;
        headerBrand.Visibility=editing?Visibility.Collapsed:Visibility.Visible;
        body.IsEnabled=!editing;
        decalImage.Visibility=!editing&&!compact&&page=="Кастомизация"?Visibility.Hidden:Visibility.Visible;
        layer.IsHitTestVisible=editing;
        layer.Background=editing?Brushes.Transparent:null;
        outline.Visibility=decalBar.Visibility=editing?Visibility.Visible:Visibility.Collapsed;
        PlaceSticker();
    }
    void PositionSticker(){
        draft=Store.Clone(data.Decal);RefreshSticker();
    }
    void ChooseSticker(){
        var d=new OpenFileDialog{Title="Стикер с прозрачностью",Filter="Изображение PNG|*.png"};
        if(d.ShowDialog(Window)!=true)return;
        var image=Png(d.FileName);
        var next=Store.Clone(data.Decal);next.Id=Store.Id();
        Directory.CreateDirectory(MediaPath(""));
        File.Copy(d.FileName,MediaPath(next.Id+".png"));
        draft=next;displayed=next.Id;decalImage.Source=image;RefreshSticker();
    }
    void CommitSticker(){
        if(draft==null)return;
        var old=data.Decal;data.Decal=draft;
        try{Save();}catch{data.Decal=old;throw;}
        draft=null;if(old.Id!=""&&old.Id!=data.Decal.Id)RemoveCopy(old.Id+".png");RefreshSticker();Draw();
    }
    void CancelSticker(){
        if(draft==null)return;
        outline.ReleaseMouseCapture();
        var id=draft.Id;draft=null;
        if(id!=data.Decal.Id)RemoveCopy(id+".png");
        RefreshSticker();
    }
    void ClearSticker(){
        if(!Ui.Ask("Убрать стикер с панели?"))return;
        draft=new Sticker();CommitSticker();
    }
    void StickerCard(){
        var stack=new StackPanel();
        stack.Children.Add(Ui.Title("Стикер",17));
        stack.Children.Add(Ui.Text("PNG с прозрачностью · перетаскивание и размер доступны до закрепления.",13));
        var plus=Ui.Button("＋",ChooseSticker);plus.ToolTip="Выбрать PNG";
        plus.FontSize=24;plus.Width=62;plus.Height=62;plus.Padding=new Thickness(3);
        if(decalImage.Source!=null)plus.Content=new Image{Source=decalImage.Source,Stretch=Stretch.Uniform};
        var row=Ui.Row(plus,Ui.Button(data.Decal.Id==""?"Добавить PNG…":"Заменить…",ChooseSticker));
        if(decalImage.Source!=null)row.Children.Add(Ui.Button("Расположить",PositionSticker));
        if(data.Decal.Id!="")row.Children.Add(Ui.Button("Убрать",ClearSticker));
        stack.Children.Add(row);pages.Children.Add(Ui.Card(stack));
    }
}
}
