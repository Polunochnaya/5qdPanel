using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;

namespace PanelDesktop {
internal static class PanelFrame {
    [StructLayout(LayoutKind.Sequential)] struct NativePoint { public int x,y; }
    [StructLayout(LayoutKind.Sequential)] struct NativeRect { public int left,top,right,bottom; }
    [StructLayout(LayoutKind.Sequential)] struct MonitorInfo { public int size; public NativeRect monitor,work; public int flags; }
    [StructLayout(LayoutKind.Sequential)] struct MinMax { public NativePoint reserved,maxSize,maxPosition,minTrack,maxTrack; }
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr window,uint flags);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr monitor,ref MonitorInfo info);

    // Keep maximizing within the work area of the window's current monitor.
    static void WorkArea(IntPtr window,IntPtr parameter) {
        var info = new MonitorInfo { size = Marshal.SizeOf(typeof(MonitorInfo)) };
        if(!GetMonitorInfo(MonitorFromWindow(window,2),ref info))return;
        var limits = (MinMax)Marshal.PtrToStructure(parameter,typeof(MinMax));
        limits.maxPosition.x = info.work.left-info.monitor.left;
        limits.maxPosition.y = info.work.top-info.monitor.top;
        limits.maxSize.x = info.work.right-info.work.left;
        limits.maxSize.y = info.work.bottom-info.work.top;
        Marshal.StructureToPtr(limits,parameter,false);
    }

    internal static void Attach(Window window, Func<bool> compact, Func<double> compactHeader) {
        window.WindowStyle=WindowStyle.None;
        window.AllowsTransparency=true;
        window.Template=(System.Windows.Controls.ControlTemplate)Application.Current.FindResource("PanelWindow");
        window.SourceInitialized+=delegate {
            var source=(HwndSource)PresentationSource.FromVisual(window);
            source.AddHook(delegate(IntPtr hwnd,int message,IntPtr wp,IntPtr lp,ref bool handled) {
                if(message==0x24){WorkArea(hwnd,lp);return IntPtr.Zero;} // WM_GETMINMAXINFO
                if(message!=0x84)return IntPtr.Zero; // WM_NCHITTEST
                long screen=lp.ToInt64();
                var p=window.PointFromScreen(new Point((short)screen,(short)(screen>>16)));
                bool small=compact();
                if(!small && window.WindowState==WindowState.Normal) {
                    bool l=p.X<5, r=p.X>=window.ActualWidth-5, t=p.Y<5, b=p.Y>=window.ActualHeight-5;
                    if(l||r||t||b) {
                        handled=true;
                        return new IntPtr(t?(l?13:r?14:12):b?(l?16:r?17:15):l?10:11);
                    }
                }
                if(p.Y<0||p.Y>=(small?compactHeader():38))return IntPtr.Zero;
                var hit=window.InputHitTest(p) as DependencyObject;
                while(hit is Visual) {
                    if(hit is ButtonBase){handled=true;return new IntPtr(1);} // HTCLIENT
                    hit=VisualTreeHelper.GetParent(hit);
                }
                handled=true;return new IntPtr(2); // HTCAPTION: native drag, system menu and double-click
            });
        };
    }
}
}
