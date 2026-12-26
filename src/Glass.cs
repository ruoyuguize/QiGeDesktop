namespace QiGe;

internal static class Glass {
    [StructLayout(LayoutKind.Sequential)]
    struct Margins {public int Left,Right,Top,Bottom;}
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(nint window,int id,ref int value,int bytes);
    [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(nint window,ref Margins margins);

    internal static void Apply(Window window,Panel panel){
        // Keep a light, opaque surface on older builds and in high contrast.
        var fallback=new LinearGradientBrush(B("#D9ECEE").Color,B("#EFEFFA").Color,42);
        window.Background=fallback;
        if(SystemParameters.HighContrast)return;
        window.SourceInitialized+=(_,_)=>{
            var hwnd=Native.Handle(window);
            var source=HwndSource.FromHwnd(hwnd);
            int acrylic=3; // DWMWA_SYSTEMBACKDROP_TYPE / DWMSBT_TRANSIENTWINDOW
            var margins=new Margins{Left=-1,Right=-1,Top=-1,Bottom=-1};
            if(source?.CompositionTarget==null||DwmSetWindowAttribute(hwnd,38,ref acrylic,4)!=0||
               DwmExtendFrameIntoClientArea(hwnd,ref margins)!=0)return;
            source.CompositionTarget.BackgroundColor=Colors.Transparent;
            window.Background=Brushes.Transparent;
        };
        panel.Background=new LinearGradientBrush{
            StartPoint=new(0,0),EndPoint=new(1,.84),
            GradientStops=new(){new(B("#99C3EAE6").Color,0),new(B("#A8E8F2FF").Color,.54),new(B("#8ACDCFF5").Color,1)}
        };
    }
    // WPF positions a uniform Border's pen on its corner radius. Profile.Radius
    // describes the outside, shared by the tint, the blur mask and the preview.
    internal static CornerRadius BorderRadius(double outerRadius,double thickness)=>
        new(Math.Max(0,outerRadius-thickness/2));
    internal static Brush Edge(bool frosted,int opacity){
        if(opacity<=0)return Brushes.Transparent;
        if(!frosted)return B("#42FFFFFF");
        // Let the outline fade with the glass, especially on dark wallpapers.
        return new SolidColorBrush(Color.FromArgb((byte)Math.Round(36*Math.Sqrt(opacity/100d)),255,255,255));
    }

    // Layered tile windows keep their rounded hit masks and user-selected alpha.
    internal static Brush Tint(string hex,int opacity,bool frosted=false){
        if(opacity==0)return Tinted(hex,0);
        if(frosted)opacity=Math.Max(1,(int)Math.Round(opacity*.78));
        var c=B(hex).Color;
        Color Stop(double light)=>Color.FromArgb((byte)Math.Round(255*opacity/100d),
            (byte)(c.R+(255-c.R)*light),(byte)(c.G+(255-c.G)*light),(byte)(c.B+(255-c.B)*light));
        var tint=new LinearGradientBrush{StartPoint=new(0,0),EndPoint=new(.8,1),
            GradientStops=new(){new(Stop(frosted?.22:.115),0),new(Stop(frosted?.07:.025),.58),new(Stop(0),1)}};
        tint.Freeze();return tint;
    }
}
