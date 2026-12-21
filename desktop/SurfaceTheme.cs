using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Forms=System.Windows.Forms;
using Drawing=System.Drawing;

namespace PanelDesktop {
internal static class SurfaceTheme {
    static readonly string[] TextColors={"#FFFFFF","#E6E0EC","#BCAFC9","#BAA8CA","#D7B5F8","#CCBFD7"};
    static Color menu, menuInk, hover, accent, title, titleInk;
    static Color Parse(string value){return (Color)ColorConverter.ConvertFromString(value);}
    static double Linear(byte value) {
        double s=value/255.0;return s<=0.04045?s/12.92:Math.Pow((s+0.055)/1.055,2.4);
    }
    static double Luminance(Color c){return .2126*Linear(c.R)+.7152*Linear(c.G)+.0722*Linear(c.B);}
    internal static Brush Contrast(string hex){return Brush(Ink(Parse(hex)));}
    static Color Ink(Color c){return Luminance(c)>.179?Colors.Black:Colors.White;}
    static SolidColorBrush Brush(Color c){var b=new SolidColorBrush(c);b.Freeze();return b;}
    internal static Color Tint(Color surface,Color accent,double amount){
        return Color.FromRgb((byte)Math.Round(surface.R*(1-amount)+accent.R*amount),
            (byte)Math.Round(surface.G*(1-amount)+accent.G*amount),
            (byte)Math.Round(surface.B*(1-amount)+accent.B*amount));
    }
    internal static bool Light {get;private set;}
    internal static Color Glow=Color.FromRgb(151,65,255);
    internal static Brush Get(string key){return Application.Current.TryFindResource(key) as Brush??Brushes.White;}
    internal static void Brand(StackPanel row,string label){
        ((FrameworkElement)row.Children[1]).SetResourceReference(System.Windows.Shapes.Shape.FillProperty,"BrandBrush");
        ((FrameworkElement)row.Children[2]).SetResourceReference(System.Windows.Shapes.Shape.FillProperty,label);
    }
    internal static void Bind(Window window){
        Motion.WindowIn(window);
        window.SetResourceReference(Control.BackgroundProperty,"AppSurface");
        window.SourceInitialized+=delegate{PanelUI.Caption.Apply(window,title,titleInk);};
    }
    internal static void Apply(Theme theme){
        var res=Application.Current.Resources;
        var bg=Parse(theme.Background);
        menu=String.IsNullOrEmpty(theme.MenuBackground)?bg:Parse(theme.MenuBackground);
        title=String.IsNullOrEmpty(theme.TitleBackground)?bg:Parse(theme.TitleBackground);
        menuInk=Ink(menu);titleInk=Ink(title);
        accent=Parse(theme.Accent);
        res["Accent"]=Ui.Paint(theme.Accent);res["End"]=Ui.Paint(theme.End);
        res["Outline"]=Ui.Gradient(theme.Accent,theme.End);
        Light=Ink(bg)==Colors.Black;
        Glow=Parse(theme.Glow);
        bool originalTheme=theme.Id=="5qdPanel"&&!theme.UseAccentTints&&!Light;
        var rail=Parse(theme.Sidebar);
        var nav=originalTheme?Parse("#292034"):Tint(rail,accent,.14);
        var action=Parse(theme.Button);
        var active=Tint(action,accent,.26);
        res["ActionInk"]=Brush(Ink(action));
        res["ActionSurface"]=Brush(action);
        res["ActiveSurface"]=new LinearGradientBrush(action,active,30);
        res["NavSelected"]=Brush(nav);res["NavInk"]=Brush(Ink(nav));
        res["CardSurface"]=Brush(Light?bg:originalTheme?Parse("#151218"):Tint(bg,accent,.065));
        res["CardEdge"]=Brush(originalTheme?Parse("#38303F"):Tint(bg,accent,Light ? .24:.28));
        res["ControlSurface"]=Brush(originalTheme?Parse("#211B2C"):Tint(bg,accent,.105));
        res["ButtonSurface"]=Brush(originalTheme?Parse("#101014"):Tint(bg,accent,.045));
        res["IconSurface"]=Brush(originalTheme?Parse("#392448"):Tint(bg,accent,.19));
        res["FieldSurface"]=Brush(originalTheme?Parse("#19161F"):Tint(bg,accent,.065));
        res["FieldEdge"]=Brush(originalTheme?Parse("#826E98"):Tint(bg,accent,.65));
        bool originalSwitch=theme.Id=="5qdPanel";
        res["TrackSurface"]=originalSwitch?res["ControlSurface"]:Brush(Tint(bg,accent,Light ? .22:.12));
        res["TrackEdge"]=originalSwitch?res["Outline"]:res["FieldEdge"];
        res["TrackActive"]=originalSwitch?res["ActiveSurface"]:Brush(Light?accent:action);
        res["TrackInk"]=originalSwitch?res["ActionInk"]:Brush(Ink(Light?accent:action));
        res["CheckedSurface"]=Brush(Light?accent:action);
        res["CheckInk"]=Brush(Ink(Light?accent:action));
        res["BrandBrush"]=originalTheme?Ui.Gradient("#8F4CF0","#D5A2FF"):Light?(Brush)Brush(Ink(rail)):Ui.Gradient(theme.Accent,theme.End);
        res["DangerInk"]=Ui.Paint(Light?"#AC1639":"#FFA5C2");
        res["DangerEdge"]=Ui.Paint(Light?"#D198A8":"#6A405C");
        res["DangerSurface"]=Ui.Paint(Light?"#FFF5F6":"#201622");
        hover=Tint(menu,accent,.32);
        var selected=Tint(menu,accent,.20);
        res["MenuSelected"]=Brush(selected);res["SelectedInk"]=Brush(Ink(selected));
        res["Rail"]=Brush(Parse(theme.Sidebar));res["RailInk"]=Contrast(theme.Sidebar);
        res["AppSurface"]=Brush(bg);res["AppInk"]=Brush(Ink(bg));
        res["TitleSurface"]=Brush(title);res["TitleInk"]=Brush(titleInk);
        res["MenuSurface"]=Brush(menu);res["MenuInk"]=Brush(menuInk);
        res["MenuHover"]=Brush(hover);res["HoverInk"]=Brush(Ink(hover));
        foreach(var key in TextColors){
            var original=Parse(key);double a=Luminance(original)+.05,b=Luminance(bg)+.05;
            res[key]=Brush(Light?Colors.Black:Math.Max(a,b)/Math.Min(a,b)>=4.5?original:Ink(bg));
        }
        foreach(Window w in Application.Current.Windows)PanelUI.Caption.Apply(w,title,titleInk);
    }
    static Drawing.Color WinColor(Color c){return Drawing.Color.FromArgb(c.R,c.G,c.B);}
    internal static void StyleTray(Forms.ToolStripDropDown strip){
        strip.Renderer=new MenuRenderer();strip.BackColor=WinColor(menu);strip.ForeColor=WinColor(menuInk);
        foreach(Forms.ToolStripMenuItem item in strip.Items){
            item.ForeColor=WinColor(menuInk);
            if(item.HasDropDownItems)StyleTray(item.DropDown);
        }
    }
    sealed class MenuRenderer:Forms.ToolStripProfessionalRenderer {
        internal MenuRenderer(){RoundedEdges=false;}
        protected override void OnRenderToolStripBackground(Forms.ToolStripRenderEventArgs e){e.Graphics.Clear(WinColor(menu));}
        protected override void OnRenderToolStripBorder(Forms.ToolStripRenderEventArgs e){
            var size=e.ToolStrip.ClientSize;
            if(size.Width<1||size.Height<1)return;
            using(var pen=new Drawing.Pen(WinColor(accent)))
                e.Graphics.DrawRectangle(pen,0,0,size.Width-1,size.Height-1);
        }
        protected override void OnRenderImageMargin(Forms.ToolStripRenderEventArgs e){}
        protected override void OnRenderMenuItemBackground(Forms.ToolStripItemRenderEventArgs e){
            using(var b=new Drawing.SolidBrush(WinColor(e.Item.Selected?hover:menu)))
                e.Graphics.FillRectangle(b,new Drawing.Rectangle(Drawing.Point.Empty,e.Item.Size));
        }
        protected override void OnRenderItemText(Forms.ToolStripItemTextRenderEventArgs e){
            e.TextColor=WinColor(e.Item.Selected?Ink(hover):menuInk);base.OnRenderItemText(e);
        }
        protected override void OnRenderArrow(Forms.ToolStripArrowRenderEventArgs e){e.ArrowColor=WinColor(e.Item.Selected?Ink(hover):menuInk);base.OnRenderArrow(e);}
        protected override void OnRenderItemCheck(Forms.ToolStripItemImageRenderEventArgs e){
            var r=e.ImageRectangle;using(var pen=new Drawing.Pen(WinColor(e.Item.Selected?Ink(hover):menuInk),2))
                e.Graphics.DrawLines(pen,new[]{new Drawing.Point(r.Left+2,r.Top+r.Height/2),new Drawing.Point(r.Left+r.Width/2-1,r.Bottom-3),new Drawing.Point(r.Right-2,r.Top+3)});
        }
    }
}
}
