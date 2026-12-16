using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Automation;
using Drawing=System.Drawing;

namespace PanelDesktop {
internal sealed partial class Desktop {
    WindowState lastVisibleState=WindowState.Normal;
    readonly Dictionary<int,Action> shortcuts=new Dictionary<int,Action>();
    static BitmapSource ShellIcon(){
        var original=(BitmapSource)Ui.Picture(Ui.Resource("logo.png"));
        // Expand the mark inside the slot the Windows shell reserves for icons.
        var icon=new CroppedBitmap(original,new Int32Rect(52,59,278,278));icon.Freeze();return icon;
    }
    static Drawing.Icon TrayIcon(){
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(ShellIcon()));
        using(var stream=new MemoryStream()){
            png.Save(stream);stream.Position=0;
            using(var src=new Drawing.Bitmap(stream))
            using(var bmp=new Drawing.Bitmap(64,64)){
                using(var g=Drawing.Graphics.FromImage(bmp)){
                    g.InterpolationMode=Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.DrawImage(src,new Drawing.Rectangle(0,0,64,64));
                }
                var handle=bmp.GetHicon();
                try{using(var icon=Drawing.Icon.FromHandle(handle))return (Drawing.Icon)icon.Clone();}
                finally{DestroyIcon(handle);}
            }
        }
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")]static extern bool DestroyIcon(IntPtr icon);

    bool ModalOpen(){
        var modal=Window.OwnedWindows.OfType<Window>().FirstOrDefault(w=>w.IsVisible);
        if(modal==null)return false;
        modal.Activate();return true;
    }
    void ToggleTray(){
        if(quitting||ModalOpen())return;
        if(!Window.IsVisible||Window.WindowState==WindowState.Minimized||hiding){Reveal();return;}
        hiding=true;
        Motion.Close(Window,delegate{if(hiding)Window.Hide();hiding=false;});
    }
    void ToggleMode(){
        if(ModalOpen())return;
        Reveal();SetCompact(!compact);
    }
    IntPtr Hook(IntPtr hwnd,int message,IntPtr wp,IntPtr lp,ref bool handled){
        Action handler;
        if(message==0x312 && shortcuts.TryGetValue(wp.ToInt32(),out handler)){
            handled=true;
            if(!quitting&&!ModalOpen())Ui.Guard(handler);
        }
        return IntPtr.Zero;
    }
    void KeysApply(){
        var hwnd=new WindowInteropHelper(Window).Handle;
        if(hwnd==IntPtr.Zero)return;
        foreach(int id in shortcuts.Keys)Win.UnregisterHotKey(hwnd,id);
        shortcuts.Clear();
        if(!data.Hotkeys)return;
        int next=0;
        Action<string,Action> bind=delegate(string text,Action handler){
            if(String.IsNullOrWhiteSpace(text))return;
            uint mods,key;
            int id=++next;
            if(!ParseKey(text,out mods,out key)||!Win.RegisterHotKey(hwnd,id,mods|0x4000,key)){
                Record(null,"Горячая клавиша недоступна: "+text);return;
            }
            shortcuts[id]=handler;
        };
        bind(data.WindowKey,Reveal);bind(data.QuietKey,ToggleQuiet);bind(data.CompactKey,ToggleMode);
        foreach(var entry in P.Programs){
            var app=entry;
            bind(app.ToggleKey,delegate{if(String.IsNullOrEmpty(app.Path))Reveal();Toggle(app);});
        }
    }
    internal static bool UniqueKeys(IEnumerable<string> keys){
        var used=new HashSet<long>();
        foreach(var s in keys){
            if(String.IsNullOrWhiteSpace(s))continue;
            uint mods,code;
            if(!ParseKey(s,out mods,out code)||!used.Add(((long)mods<<16)|code))return false;
        }
        return true;
    }
    void EditKeys(Window owner){
        var f=new FormBox(owner,"Горячие клавиши",540);
        f.Label("Введи сочетание, например Ctrl+Alt+K. Очисти поле, чтобы убрать привязку. Конфликты с Windows отображаются в журнале.");
        var main=f.Input("Показать панель",data.WindowKey);
        var quiet=f.Input("Не беспокоить",data.QuietKey);
        var mode=f.Input("Компактный режим · включить / выключить",data.CompactKey);
        f.Label("Приложения профиля «"+P.Name+"» · одно сочетание для запуска и остановки");
        var fields=P.Programs.ToDictionary(x=>x,x=>f.Input(x.Name,x.ToggleKey));
        if(f.Run(delegate{
            var keys=new[]{main.Text,quiet.Text,mode.Text};
            if(!UniqueKeys(keys.Concat(fields.Values.Select(t=>t.Text))))throw new IOException("Сочетания должны быть разными. Укажи Ctrl, Alt, Shift или Win и одну клавишу.");
            var other=data.Profiles.Where(p=>p!=P).FirstOrDefault(p=>!UniqueKeys(keys.Concat(p.Programs.Select(x=>x.ToggleKey))));
            if(other!=null)throw new IOException("Конфликт клавиш в профиле «"+other.Name+"».");
            var before=new[]{data.WindowKey,data.QuietKey,data.CompactKey};
            var old=fields.Keys.ToDictionary(x=>x,x=>x.ToggleKey);
            data.WindowKey=main.Text.Trim();data.QuietKey=quiet.Text.Trim();data.CompactKey=mode.Text.Trim();
            foreach(var item in fields)item.Key.ToggleKey=item.Value.Text.Trim();
            try{Save();}catch{data.WindowKey=before[0];data.QuietKey=before[1];data.CompactKey=before[2];foreach(var item in old)item.Key.ToggleKey=item.Value;throw;}
        }))KeysApply();
    }
    void RemoveApp(Entry e){
        if(!Ui.Ask("Убрать «"+e.Name+"» и связанные правила из профиля? Файлы программы останутся на компьютере."))return;
        if(runner.Owns(e)){
            if(!Ui.Ask("Остановить запущенную через панель программу перед удалением карточки?"))return;
            runner.Stop(e);
        }
        runner.Cancel(e);Store.Drop(P,e);Save();KeysApply();Draw();SetWidget();
    }
    static void QuickRemove(Border card,string caption,Action remove){
        var content=(UIElement)card.Child;card.Child=null;
        var host=new DockPanel();
        var x=Ui.Button("×",remove);x.Width=25;x.Height=25;x.Padding=new Thickness(0);x.Margin=new Thickness(8,-5,-7,0);
        x.VerticalAlignment=VerticalAlignment.Top;x.FontSize=17;x.ToolTip=caption;x.Foreground=Ui.Paint("#FFA5C2");
        x.Background=Ui.Paint("#201622");x.BorderBrush=Ui.Paint("#6A405C");
        AutomationProperties.SetName(x,caption);DockPanel.SetDock(x,Dock.Right);host.Children.Add(x);host.Children.Add(content);card.Child=host;
    }
    static bool InControl(DependencyObject source,Border card){
        while(source!=null && source!=card){
            if(source is ButtonBase||source is TextBoxBase||source is Selector)return true;
            source=source is Visual ? VisualTreeHelper.GetParent(source) : LogicalTreeHelper.GetParent(source);
        }
        return false;
    }
    internal static bool MoveItem<TItem>(List<TItem> list,TItem item,TItem target,bool after){
        int from=list.IndexOf(item), to=list.IndexOf(target);
        if(from<0||to<0||from==to)return false;
        if(after)to++;
        if(from<to)to--;
        if(from==to)return false;
        list.RemoveAt(from);list.Insert(to,item);return true;
    }
    // Only accept an in-process drag from this exact collection.
    object dragging,dragList;
    void Reorder<TItem>(Border card,List<TItem> items,TItem item) where TItem:class {
        Point? start=null;
        card.PreviewMouseLeftButtonDown+=delegate(object s,MouseButtonEventArgs e){
            start=InControl(e.OriginalSource as DependencyObject,card)?(Point?)null:e.GetPosition(card);
        };
        card.PreviewMouseLeftButtonUp+=delegate{start=null;};
        card.MouseLeave+=delegate{start=null;};
        card.PreviewMouseMove+=delegate(object s,MouseEventArgs e){
            if(!start.HasValue||e.LeftButton!=MouseButtonState.Pressed||dragging!=null)return;
            var delta=e.GetPosition(card)-start.Value;
            if(Math.Abs(delta.X)<SystemParameters.MinimumHorizontalDragDistance&&Math.Abs(delta.Y)<SystemParameters.MinimumVerticalDragDistance)return;
            start=null;dragging=item;dragList=items;card.Opacity=.5;
            try{DragDrop.DoDragDrop(card,new DataObject("5qdPanel.Row",true),DragDropEffects.Move);}
            finally{card.Opacity=1;dragging=null;dragList=null;}
        };
        card.AllowDrop=true;
        var thickness=card.BorderThickness;
        Brush color=null;
        Action clear=delegate{
            if(color==null)return;
            card.BorderThickness=thickness;card.BorderBrush=color;color=null;
        };
        card.DragOver+=delegate(object s,DragEventArgs e){
            e.Handled=true;e.Effects=DragDropEffects.None;
            if(dragList!=items||dragging==item)return;
            var y=e.GetPosition(scroller).Y;
            if(y<34)scroller.LineUp();else if(y>scroller.ActualHeight-34)scroller.LineDown();
            e.Effects=DragDropEffects.Move;
            if(color==null)color=card.BorderBrush;
            card.BorderBrush=Ui.Paint(T.End);
            card.BorderThickness=e.GetPosition(card).Y<card.ActualHeight/2?new Thickness(1,3,1,1):new Thickness(1,1,1,3);
        };
        card.DragLeave+=delegate{clear();};
        card.Drop+=delegate(object s,DragEventArgs e){
            bool after=e.GetPosition(card).Y>=card.ActualHeight/2;
            clear();e.Handled=true;e.Effects=DragDropEffects.None;
            if(dragList!=items||dragging==null)return;
            var before=items.ToList();
            if(!MoveItem(items,(TItem)dragging,item,after))return;
            e.Effects=DragDropEffects.Move;
            Ui.Guard(delegate{
                try{Save();}catch{items.Clear();items.AddRange(before);throw;}
                var offset=scroller.VerticalOffset;Draw();scroller.ScrollToVerticalOffset(offset);WidgetRows();
            });
        };
    }
}
}
