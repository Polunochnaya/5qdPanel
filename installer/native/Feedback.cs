using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace PanelUI {
internal static class Feedback {
    // Animate the template layers only. The outer hit area stays fixed during a press.
    internal static void Install(ResourceDictionary resources) {
        Install(resources,SystemParameters.ClientAreaAnimation,SystemParameters.HighContrast);
    }

    internal static void Install(ResourceDictionary resources,bool animate,bool highContrast) {
        Install(resources,animate,highContrast,Color.FromRgb(151,65,255));
    }
    internal static void Install(ResourceDictionary resources,bool animate,bool highContrast,Color glow) {
        var ring = new Style(typeof(Border));
        ring.Setters.Add(new Setter(UIElement.IsHitTestVisibleProperty, false));
        ring.Setters.Add(new Setter(UIElement.OpacityProperty, 0.0));
        ring.Setters.Add(new Setter(Border.BorderBrushProperty, new SolidColorBrush(Color.FromRgb((byte)((glow.R*2+255)/3),(byte)((glow.G*2+255)/3),(byte)((glow.B*2+255)/3)))));
        ring.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(glow)));
        ring.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(1)));
        ring.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(-1)));
        ring.Setters.Add(new Setter(UIElement.EffectProperty, new DropShadowEffect {
            ShadowDepth=0, BlurRadius=9, Color=glow, Opacity=1
        }));

        var hover = new MultiDataTrigger();
        hover.Conditions.Add(new Condition(ParentBinding(UIElement.IsMouseOverProperty), true));
        hover.Conditions.Add(new Condition(ParentBinding(UIElement.IsEnabledProperty), true));
        if (!highContrast) {
            if (animate) {
                hover.EnterActions.Add(Transition(1,200,new PropertyPath(UIElement.OpacityProperty)));
                hover.ExitActions.Add(Transition(0,245,new PropertyPath(UIElement.OpacityProperty)));
            } else {
                hover.Setters.Add(new Setter(UIElement.OpacityProperty,1.0));
            }
            ring.Triggers.Add(hover);
        }
        resources["HoverRing"]=ring;
        resources["PressFace"]=PressStyle(ButtonBase.IsPressedProperty,animate && !highContrast);
        resources["DragFace"]=PressStyle(Thumb.IsDraggingProperty,animate && !highContrast);
    }

    static Binding ParentBinding(DependencyProperty property) {
        return new Binding { Path=new PropertyPath(property), RelativeSource=RelativeSource.TemplatedParent, Mode=BindingMode.OneWay };
    }

    static Style PressStyle(DependencyProperty state,bool animate) {
        var style=new Style(typeof(Grid));
        style.Setters.Add(new Setter(UIElement.RenderTransformOriginProperty,new Point(.5,.5)));
        style.Setters.Add(new Setter(UIElement.RenderTransformProperty,new ScaleTransform()));
        if (animate) {
            var pressed=new DataTrigger { Binding=ParentBinding(state), Value=true };
            var x=new PropertyPath("(0).(1)",UIElement.RenderTransformProperty,ScaleTransform.ScaleXProperty);
            var y=new PropertyPath("(0).(1)",UIElement.RenderTransformProperty,ScaleTransform.ScaleYProperty);
            pressed.EnterActions.Add(Transition(.95,85,x,y));
            pressed.ExitActions.Add(Transition(1,145,x,y));
            style.Triggers.Add(pressed);
        }
        return style;
    }

    static BeginStoryboard Transition(double target,int milliseconds,params PropertyPath[] paths) {
        var timeline=new Storyboard();
        foreach(var path in paths) {
            // Omit From so quick reversals continue from the current animated value.
            var animation=new DoubleAnimation {
                To=target, Duration=TimeSpan.FromMilliseconds(milliseconds),
                EasingFunction=new QuadraticEase { EasingMode=EasingMode.EaseOut }
            };
            Storyboard.SetTargetProperty(animation,path);
            timeline.Children.Add(animation);
        }
        return new BeginStoryboard { Storyboard=timeline, HandoffBehavior=HandoffBehavior.SnapshotAndReplace };
    }
}
}
