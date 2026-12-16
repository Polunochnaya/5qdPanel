using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace PanelDesktop {
internal static class Motion {
    static bool Enabled {get{return SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast;}}
    static DoubleAnimation Fade(double from,double to,int milliseconds){
        return new DoubleAnimation(from,to,TimeSpan.FromMilliseconds(milliseconds)){EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut}};
    }

    static readonly DependencyProperty Hooked=DependencyProperty.RegisterAttached("MotionHooked",typeof(bool),typeof(Motion),new PropertyMetadata(false));
    internal static void RegisterControls(){
        PanelUI.Feedback.Install(Application.Current.Resources);
        EventManager.RegisterClassHandler(typeof(TextBox),FrameworkElement.LoadedEvent,new RoutedEventHandler(delegate(object sender,RoutedEventArgs ev){
            var box=(TextBox)sender;
            if(box!=ev.OriginalSource || (bool)box.GetValue(Hooked))return;
            box.SetValue(Hooked,true);
            var glow=new DropShadowEffect{Color=Color.FromRgb(178,115,255),ShadowDepth=0,BlurRadius=12,Opacity=0};
            box.Effect=glow;
            Action highlight=delegate{
                double target=box.IsEnabled && (box.IsMouseOver||box.IsKeyboardFocusWithin) ? .68 : 0;
                glow.BeginAnimation(DropShadowEffect.OpacityProperty,Enabled ? Fade(glow.Opacity,target,145) : null);
            };
            box.MouseEnter+=delegate{highlight();};
            box.MouseLeave+=delegate{highlight();};
            box.IsKeyboardFocusWithinChanged+=delegate{highlight();};
        }));
        EventManager.RegisterClassHandler(typeof(ContextMenu),ContextMenu.OpenedEvent,new RoutedEventHandler(delegate(object sender,RoutedEventArgs ev){
            Enter((ContextMenu)sender);
        }));
    }

    internal static void Enter(UIElement root){
        if(!Enabled||root==null)return;
        var scale=new ScaleTransform();root.RenderTransformOrigin=new Point(.5,.35);root.RenderTransform=scale;
        root.BeginAnimation(UIElement.OpacityProperty,Fade(.25,1,145));
        scale.BeginAnimation(ScaleTransform.ScaleXProperty,Fade(.985,1,145));
        scale.BeginAnimation(ScaleTransform.ScaleYProperty,Fade(.985,1,145));
    }
    internal static void DialogOut(Window w){
        bool animating=false,done=false;
        w.Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e){
            if(done||!Enabled||!w.IsVisible||Application.Current.Dispatcher.HasShutdownStarted)return;
            e.Cancel=true;if(animating)return;animating=true;bool? result=w.DialogResult;
            w.Dispatcher.BeginInvoke(new Action(delegate{Close(w,delegate{done=true;if(result==true)w.DialogResult=true;else w.Close();});}));
        };
    }
    internal static void WindowIn(Window w){
        w.IsVisibleChanged+=delegate{if(w.IsVisible)Enter(w.Content as UIElement);};
    }
    internal static void Close(Window window,Action finish){
        var root=window.Content as UIElement;
        if(!Enabled||root==null||!window.IsVisible){finish();return;}
        root.IsHitTestVisible=false;
        var fade=Fade(root.Opacity,0,110);
        fade.Completed+=delegate{
            root.BeginAnimation(UIElement.OpacityProperty,null);
            root.IsHitTestVisible=true;
            finish();
        };
        root.BeginAnimation(UIElement.OpacityProperty,fade);
    }
    internal static void Active(Border card,bool active){
        if(Equals(card.Tag,active))return;card.Tag=active;
        if(!active){card.Effect=null;card.BorderBrush=Ui.Paint("#38303F");return;}
        card.SetResourceReference(Border.BorderBrushProperty,"Accent");
        var glow=new DropShadowEffect{Color=Color.FromRgb(157,111,225),ShadowDepth=0,BlurRadius=10,Opacity=.28};card.Effect=glow;
    }
}
}
