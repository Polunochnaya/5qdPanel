using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace PanelDesktop {
internal sealed partial class Desktop {
    Button fullPin, compactPin;
    double effectiveScale=1;
    internal static readonly int[] ZoomLevels={75,85,90,100,110,125,150,175,200};

    static FrameworkElement LineIcon(string path,double side,Brush stroke,Brush fill){
        var drawing=new System.Windows.Shapes.Path {
            Width=16,Height=16,Data=Geometry.Parse(path),Stretch=Stretch.None,
            Stroke=stroke,Fill=fill,StrokeThickness=1.65,StrokeLineJoin=PenLineJoin.Round,
            StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,
            IsHitTestVisible=false,UseLayoutRounding=false,SnapsToDevicePixels=false
        };
        return new Viewbox{Width=side,Height=side,Child=drawing,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
    }
    static Button RemoveButton(string label,Action action){
        var b=Ui.Button("",action);
        b.Content=LineIcon("M3,3 L13,13 M13,3 L3,13",14,SurfaceTheme.Get("DangerInk"),null);
        b.Width=26;b.Height=26;b.Padding=new Thickness(0);
        b.HorizontalContentAlignment=HorizontalAlignment.Center;b.VerticalContentAlignment=VerticalAlignment.Center;
        b.ToolTip=label;AutomationProperties.SetName(b,label);
        b.Background=SurfaceTheme.Get("DangerSurface");b.BorderBrush=SurfaceTheme.Get("DangerEdge");
        return b;
    }
    Button PinButton(){
        var button=FrameButton("","Закрепить поверх окон",delegate{
            data.PanelTop=!data.PanelTop;
            try{Save();}catch{data.PanelTop=!data.PanelTop;throw;}
            ApplyPin();
        });
        button.HorizontalContentAlignment=HorizontalAlignment.Center;
        return button;
    }
    void ApplyPin(){
        bool on=data.PanelTop;
        if(Window.Topmost!=on)Window.Topmost=on;
        foreach(var b in new[]{fullPin,compactPin}){
            var ink=SurfaceTheme.Get(on?"ActionInk":"AppInk");
            var icon=LineIcon("M4.5,2 H11.5 L10.8,3.5 V7 L13,9 V10 H3 V9 L5.2,7 V3.5 Z M8,10 V14.5",16,ink,on?ink:null);
            icon.RenderTransformOrigin=new Point(.5,.5);
            icon.RenderTransform=new RotateTransform(on?0:35);b.Content=icon;
            b.Background=SurfaceTheme.Get(on?"ActiveSurface":"ControlSurface");
            b.ToolTip=on?"Открепить окно":"Закрепить поверх окон";
            AutomationProperties.SetName(b,(string)b.ToolTip);
            AutomationProperties.SetItemStatus(b,on?"Закреплено":"Не закреплено");
        }
    }
    Rect MonitorWork(){
        var source=PresentationSource.FromVisual(Window);
        var toDip=source.CompositionTarget.TransformFromDevice;
        var area=System.Windows.Forms.Screen.FromHandle(new WindowInteropHelper(Window).Handle).WorkingArea;
        return new Rect(toDip.Transform(new Point(area.Left,area.Top)),toDip.Transform(new Point(area.Right,area.Bottom)));
    }
    // Keep an attached edge fixed when changing zoom, including on monitors left of the primary.
    internal static double CompactOrigin(double start,double end,double pos,double oldSize,double size,bool dock,bool keepFar){
        double last=end-size;
        if(dock||Math.Abs(pos+oldSize-end)<=1)return Math.Max(start,last);
        if(Math.Abs(pos-start)<=1)return start;
        return Math.Max(start,Math.Min(last,keepFar?pos+oldSize-size:pos));
    }
    void CompactSize(Rect work,bool dock){
        effectiveScale=Math.Min(data.CompactPercent/100.0,Math.Min(work.Width/360,work.Height/123));
        var dpi=PresentationSource.FromVisual(Window).CompositionTarget.TransformToDevice;
        double width=Math.Min(work.Width,Math.Round(360*effectiveScale*dpi.M11)/dpi.M11);
        double height=Math.Min(work.Height,Math.Round(Math.Min(490,68+55*Math.Max(1,P.Programs.Count))*effectiveScale*dpi.M22)/dpi.M22);
        double left=CompactOrigin(work.Left,work.Right,Window.Left,Window.Width,width,dock,true);
        double top=CompactOrigin(work.Top,work.Bottom,Window.Top,Window.Height,height,dock,false);
        compactView.LayoutTransform=new ScaleTransform(effectiveScale,effectiveScale);
        Window.Width=width;Window.Height=height;
        Window.Left=left;Window.Top=top;
    }
    void ResizeCompact(){
        if(compact){CompactSize(MonitorWork(),false);}
    }
    void DisplayPreferences(Panel host){
        var scale=new ComboBox{ItemsSource=ZoomLevels.Select(n=>n+" %").ToArray(),SelectedIndex=Array.IndexOf(ZoomLevels,data.CompactPercent),Width=112,Margin=new Thickness(12,0,0,0)};
        AutomationProperties.SetName(scale,"Масштаб компактного окна");
        bool reset=false;
        scale.SelectionChanged+=delegate{
            if(reset||scale.SelectedIndex<0)return;
            int old=data.CompactPercent;
            Ui.Guard(delegate{
                data.CompactPercent=ZoomLevels[scale.SelectedIndex];
                try{Save();ResizeCompact();}
                catch{data.CompactPercent=old;reset=true;scale.SelectedIndex=Array.IndexOf(ZoomLevels,old);reset=false;throw;}
            });
        };
        var label=Ui.Text("Масштаб компактного окна");label.VerticalAlignment=VerticalAlignment.Center;
        host.Children.Add(Ui.Row(label,scale));
    }
}
}
