namespace QiGe;

// A single small, non-activating window lives only for the duration of a drag.
// It must not take capture or take part in WindowFromPoint target selection.
internal sealed class DragPreview : Window {
    [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")]
    static extern nint GetStyle(nint hwnd,int index);
    [DllImport("user32.dll",EntryPoint="SetWindowLongPtrW")]
    static extern nint SetStyle(nint hwnd,int index,nint value);
    readonly nint hwnd;
    readonly Image icon;
    readonly double pixels;
    internal DragPreview(string path,Image original,Native.Pt start){
        Title="栖格拖动预览";
        WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
        AllowsTransparency=true;Background=Brushes.Transparent;
        ShowInTaskbar=false;ShowActivated=false;Focusable=false;IsHitTestVisible=false;
        Topmost=true;WindowStartupLocation=WindowStartupLocation.Manual;
        var size=original.ActualWidth>0?original.ActualWidth:48;
        pixels=size*VisualTreeHelper.GetDpi(original).DpiScaleX;
        Width=Height=size+12;
        icon=new Image{Source=original.Source,Width=size,Height=size,Stretch=Stretch.Uniform};
        RenderOptions.SetBitmapScalingMode(icon,BitmapScalingMode.HighQuality);
        var art=new Grid{Opacity=.92,Effect=new System.Windows.Media.Effects.DropShadowEffect{
            ShadowDepth=2,BlurRadius=6,Opacity=.68}};
        if(icon.Source==null){
            var empty=Glyph("\uE8A5",size*.78,"White");
            art.Children.Add(empty);
            Files.FillIcon(icon,path,empty,(int)Math.Round(pixels));
        }
        art.Children.Add(icon);
        Content=art;
        hwnd=new WindowInteropHelper(this).EnsureHandle();
        DpiChanged+=(_,e)=>{
            icon.Width=icon.Height=pixels/e.NewDpi.DpiScaleX;
            Width=Height=icon.Width+12;
        };
        const int exStyle=-20;
        SetStyle(hwnd,exStyle,GetStyle(hwnd,exStyle)|0x080000A0); // NOACTIVATE | TOOLWINDOW | TRANSPARENT
        var scale=Math.Max(1,Native.GetDpiForWindow(hwnd)/96d);
        Left=(start.X+10)/scale;Top=(start.Y+10)/scale;
        Show();
        Follow(start);
    }
    internal void Follow(Native.Pt point){
        // Keep the hotspot clear even on the last few pixels of a monitor.
        var screen=Forms.Screen.FromPoint(new System.Drawing.Point(point.X,point.Y)).Bounds;
        int side=(int)Math.Ceiling(Width*Native.GetDpiForWindow(hwnd)/96d);
        int x=point.X+side+10<=screen.Right?point.X+10:point.X-side-10;
        int y=point.Y+side+10<=screen.Bottom?point.Y+10:point.Y-side-10;
        Native.SetWindowPos(hwnd,0,x,y,0,0,0x15);
    }
}
