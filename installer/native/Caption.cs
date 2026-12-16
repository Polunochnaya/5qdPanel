using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace PanelUI {
    internal static class Caption {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);

        private static int ColorRef(Color value) {
            return value.R | (value.G << 8) | (value.B << 16);
        }

        internal static void Apply(Window window,Color background,Color foreground) {
            IntPtr handle=new WindowInteropHelper(window).Handle;
            if(handle==IntPtr.Zero || SystemParameters.HighContrast)return;
            int dark=foreground.R>128?1:0, bg=ColorRef(background), fg=ColorRef(foreground);
            DwmSetWindowAttribute(handle,20,ref dark,sizeof(int));
            DwmSetWindowAttribute(handle,35,ref bg,sizeof(int));
            DwmSetWindowAttribute(handle,36,ref fg,sizeof(int));
        }
    }
}
