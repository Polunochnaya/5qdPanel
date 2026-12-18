using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;

namespace PanelUI {
// Shared by the old instance lock, process jobs and the task ownership check.
internal static class Compatibility {
    internal const string LegacyName="Eclipse";
}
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

    internal static StackPanel Lockup(ImageSource logo, double iconSize, double markHeight, string label, double nameHeight) {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        var icon = new Image { Source = logo, Height = iconSize, Width = iconSize, Margin = new Thickness(0,0,5,0) };
        RenderOptions.SetBitmapScalingMode(icon,BitmapScalingMode.HighQuality);
        row.Children.Add(icon);
        row.Children.Add(Word("5qd",markHeight,new LinearGradientBrush(Color.FromRgb(143,76,240), Color.FromRgb(213,162,255), 20)));
        var name = Word(label,nameHeight,Brushes.White);
        name.Margin = new Thickness(7,0,0,0);
        row.Children.Add(name);
        AutomationProperties.SetName(row,label=="Panel" ? "5qdPanel" : label);
        return row;
    }
}
}
