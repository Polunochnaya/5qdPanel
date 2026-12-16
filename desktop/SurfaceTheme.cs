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
    static Color Tint(Color surface,Color accent,double amount){
        return Color.FromRgb((byte)Math.Round(surface.R*(1-amount)+accent.R*amount),
            (byte)Math.Round(surface.G*(1-amount)+accent.G*amount),
            (byte)Math.Round(surface.B*(1-amount)+accent.B*amount));
    }
    internal static void DarkText(FrameworkElement element){
        foreach(var key in TextColors)element.Resources[key]=Ui.Paint(key);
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
            res[key]=Brush(Math.Max(a,b)/Math.Min(a,b)>=4.5?original:Ink(bg));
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
