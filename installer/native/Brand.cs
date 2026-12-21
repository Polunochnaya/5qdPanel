using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;

namespace PanelUI {
internal static class Brand {
    static readonly ResourceDictionary words = Load();
    static ResourceDictionary Load() {
        using (var stream = typeof(Brand).Assembly.GetManifestResourceStream("wordmarks.xaml"))
            return (ResourceDictionary)XamlReader.Load(stream);
    }

    // Use the same safe area for both window icons and the multi-resolution EXE resource.
    internal static System.Windows.Media.Imaging.BitmapSource ShellIcon(System.Windows.Media.Imaging.BitmapSource image) {
        var crop = new System.Windows.Media.Imaging.CroppedBitmap(image,new Int32Rect(52,59,278,278));
        crop.Freeze();
        return crop;
    }

    internal static FrameworkElement Word(string text, double height, Brush ink) {
        var shape = new Path { Data = (Geometry)words[text], Fill = ink, Stretch = Stretch.Uniform };
        var bounds = shape.Data.Bounds;
        shape.Width = height * bounds.Width / bounds.Height;
        shape.Height = height;
        shape.VerticalAlignment = VerticalAlignment.Center;
        shape.IsHitTestVisible = false;
        AutomationProperties.SetName(shape,text);
        return shape;
    }

    internal static StackPanel Lockup(System.Windows.Media.Imaging.BitmapSource logo,double markHeight) {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center,
            UseLayoutRounding=false,SnapsToDevicePixels=false,IsHitTestVisible=false };
        // Same cap height and scale. The q descender extends below both the icon and Panel.
        var mark=Word("5qd",markHeight,new LinearGradientBrush(Color.FromRgb(143,76,240), Color.FromRgb(213,162,255), 20));
        double scale=markHeight/((Geometry)words["5qd"]).Bounds.Height;
        double body=scale*((Geometry)words["Panel"]).Bounds.Height;
        double descender=markHeight-body;
        var cropped=new System.Windows.Media.Imaging.CroppedBitmap(logo,new Int32Rect(68,79,246,246));
        cropped.Freeze();
        double edge=body*246/239;
        var icon=new Image { Source=cropped,Width=edge,Height=edge,VerticalAlignment=VerticalAlignment.Center,
            Margin=new Thickness(0,0,10,descender) };
        RenderOptions.SetBitmapScalingMode(icon,BitmapScalingMode.HighQuality);
        row.Children.Add(icon);
        row.Children.Add(mark);
        var name=Word("Panel",body,Brushes.White);
        name.Margin=new Thickness(5,0,0,descender);
        row.Children.Add(name);
        AutomationProperties.SetName(row,"5qdPanel");
        return row;
    }
}
}
