namespace QiGe;

// A native per-pixel layered strip, never a desktop-sized WPF window. The
// WS_EX_TRANSPARENT flag on a layered HWND passes mouse input to other apps.
// A floating tray may have either stroke just outside the native rectangle.
internal sealed class TaskbarStrip:IDisposable {
    const int ExStyle=0x00080000|0x08000000|0x00000020|0x00000080; // layered, noactivate, transparent, tool
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern nint CreateWindowEx(int exStyle,string cls,string title,uint style,int x,int y,int w,int h,nint parent,nint menu,nint module,nint data);
    [DllImport("user32.dll")] static extern bool DestroyWindow(nint hwnd);
    [DllImport("user32.dll")] static extern nint GetDC(nint hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(nint hwnd,nint dc);
    [DllImport("gdi32.dll")] static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(nint dc);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(nint obj);
    [DllImport("gdi32.dll")] static extern nint SelectObject(nint dc,nint obj);
    [DllImport("gdi32.dll")] static extern nint CreateDIBSection(nint dc,ref Header header,int use,out nint bytes,nint section,uint offset);
    [StructLayout(LayoutKind.Sequential)]
    struct Header {
        public int Size,Width,Height;
        public ushort Planes,Bits;
        public uint Compression,Bytes;
        public int X,Y,Used,Important;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Blend {public byte Operation,Flags,Alpha,Format;}
    [DllImport("user32.dll")]
    static extern bool UpdateLayeredWindow(nint hwnd,nint dc,ref Native.Pt origin,ref Native.Pt size,nint source,ref Native.Pt src,uint key,ref Blend blend,uint flags);
    nint hwnd;
    Native.RectI last;
    (bool horizontal,int alpha) lastPaint;
    internal nint Handle=>hwnd;
    internal static byte Alpha(double t,int percent)=>
        (byte)Math.Round(2.55*percent*Math.Sin(Math.PI*Platform.Clamp(t,0,1)));
    internal static LinearGradientBrush PreviewBrush(Color ink,int opacity){
        var brush=new LinearGradientBrush{StartPoint=new(0,.5),EndPoint=new(1,.5)};
        for(int i=0;i<=16;i++){
            double t=i/16d;
            brush.GradientStops.Add(new(Color.FromArgb(Alpha(t,opacity),ink.R,ink.G,ink.B),t));
        }
        brush.Freeze();
        return brush;
    }
    internal static Native.RectI Bounds(Native.RectI b,bool far,int thickness){
        if(b.W>=b.H){
            if(far)b.T=b.B-thickness;else b.B=b.T+thickness;
        }else{
            if(far)b.L=b.R-thickness;else b.R=b.L+thickness;
        }
        return b;
    }
    internal static bool Exposed(nint tray,Native.RectI b){
        if(!Native.IsWindowVisible(tray)||Native.IsIconic(tray)||b.W<8||b.H<8)return false;
        var screen=Forms.Screen.FromHandle(tray).Bounds;
        if(b.L<screen.Left||b.T<screen.Top||b.R>screen.Right||b.B>screen.Bottom||
           Math.Min(b.W,b.H)>Math.Min(screen.Width,screen.Height)/3)return false;
        var hit=Native.WindowFromPoint(new Native.Pt(b.L+b.W/2,b.T+b.H/2));
        var root=Native.GetAncestor(hit,2); // GA_ROOT
        if(hit==tray||root==tray)return true;
        // The input switcher places a transparent click-to-dismiss surface
        // over both taskbars. Keep drawing beneath it without taking input.
        if(root==0||!TaskbarSession.Valid(tray,out var shell))return false;
        Native.GetWindowThreadProcessId(root,out var owner);
        return TaskbarSession.InputSwitchSurface(Native.ClassName(root),owner,shell);
    }
    internal static bool IsBottom(nint tray,Native.RectI bar){
        if(bar.W<=bar.H)return false;
        var screen=Forms.Screen.FromHandle(tray).Bounds;
        return bar.B==screen.Bottom&&bar.T>screen.Top;
    }
    static bool Allowed(nint tray,Native.RectI bar,Native.RectI b){
        if(b.W<1||b.H<1||b.L<bar.L||b.R>bar.R)return false;
        if(b.T>=bar.T&&b.B<=bar.B)return true;
        if(TaskbarLift.Distance(tray,bar)<0)return false;
        var screen=Forms.Screen.FromHandle(tray).Bounds;
        double scale=Math.Max(1d,Native.GetDpiForWindow(tray)/96d);
        return b.H<=Math.Ceiling(4*scale)&&bar.T-b.B<=Math.Ceiling(8*scale)&&
            b.T-bar.B<=Math.Ceiling(12*scale)&&b.T>=screen.Top&&b.B<=screen.Bottom;
    }
    static nint Create(Native.RectI b,string title="栖格任务栏分隔线")=>CreateWindowEx(ExStyle,"STATIC",title,0x80000000,b.L,b.T,b.W,b.H,0,0,0,0);
#if QIGE_CHECKS
    [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")] static extern nint GetStyle(nint h,int index);
    internal static bool VerifyRendering(){
        // No WS_VISIBLE, no taskbar handle, no activation or z-order changes.
        var row=new Native.RectI{L=10,T=10,R=1034,B=12};
        var column=new Native.RectI{L=10,T=10,R=11,B=490};
        using var strip=new TaskbarStrip{hwnd=Create(row)};
        var h=strip.hwnd;
        if(h==0||(GetStyle(h,-20)&ExStyle)!=ExStyle||Native.IsWindowVisible(h))return false;
        return strip.Draw(row,true,80)&&strip.Draw(column,false,100)&&
            Native.GetWindowRect(h,out var b)&&b.W==column.W&&b.H==column.H&&!Native.IsWindowVisible(h);
    }
#endif
    internal bool Show(nint tray,Native.RectI bar,Native.RectI b,int opacity,nint sibling){
        bool horizontal=bar.W>=bar.H;
        if(opacity<=0||!Allowed(tray,bar,b)){
            Hide();return true;
        }
        if(hwnd!=0&&!Native.IsWindow(hwnd))Dispose();
        if(hwnd==0){
            hwnd=Create(b);
            if(hwnd==0)return false;
        }
        if(!last.Equals(b)||lastPaint!=(horizontal,opacity)){
            if(!Draw(b,horizontal,opacity)){Dispose();return false;}
            lastPaint=(horizontal,opacity);last=b;
        }
        // Hidden input-method windows may reject SetWindowPos with ACCESS_DENIED.
        // If an anchor disappears between lookup and placement, sample once more.
        int error=0;
        for(int attempt=0;attempt<2;attempt++){
            var anchor=Anchor(tray,hwnd,sibling,Previous,Native.IsWindowVisible);
            if(anchor==0||!Native.IsWindow(tray)){Hide();return false;}
            if(anchor==hwnd||Native.SetWindowPos(hwnd,anchor,b.L,b.T,b.W,b.H,0x0250)){
                positionError=null;
                return true;
            }
            error=Marshal.GetLastWin32Error();
            if(error!=5&&error!=1400)break;
        }
        if(positionError!=error){
            positionError=error;
            Store.Log(new System.ComponentModel.Win32Exception(error,
                $"任务栏分隔线定位失败 SetWindowPos tray={tray} error={error}"));
        }
        Hide();return false;
    }
    // This surface belongs behind the real tray. Reusing the strip anchor
    // above it would wash out the glyphs along with the wallpaper.
    internal void ShowBackground(nint tray,Native.RectI bounds,bool light){
        if(hwnd!=0&&!Native.IsWindow(hwnd))Dispose();
        if(hwnd==0){
            hwnd=Create(bounds,"栖格托盘底色");
            if(hwnd==0)return;
        }
        if(!last.Equals(bounds)||lastPaint!=(light,-1)){
            if(!Draw(bounds,true,0,light)){Dispose();return;}
            last=bounds;lastPaint=(light,-1);
        }
        if(Native.IsWindowVisible(hwnd)&&Native.GetWindow(tray,2)==hwnd)return;
        if(!Native.IsWindow(tray)||!Native.SetWindowPos(hwnd,tray,bounds.L,bounds.T,bounds.W,bounds.H,0x0250))Hide();
    }
    int? positionError;
    static nint Previous(nint window)=>Native.GetWindow(window,3); // GW_HWNDPREV
    // Return this strip when the pair is already in place. Stop at the first
    // visible window so a menu always stays above us. Only use HWND_TOPMOST
    // when there is no visible window above the tray.
    internal static nint Anchor(nint tray,nint strip,nint sibling,
        Func<nint,nint> previous,Func<nint,bool> visible){
        nint current=tray,first=0;
        for(int i=0;i<256;i++){
            current=previous(current);
            if(current==0)return first!=0?first:-1;
            if(current==tray)return 0;
            if(!visible(current))continue;
            if(current==strip)return strip;
            if(first!=0)return first;
            if(current!=sibling)return current;
            first=current;
        }
        return first; // Bounded walk if the z-order is changing under us.
    }
    static int Premultiply(uint rgb,int a){
        int scaled(int shift)=>(int)((rgb>>shift)&255)*a/255;
        return (a<<24)|(scaled(16)<<16)|(scaled(8)<<8)|scaled(0);
    }
    bool Draw(Native.RectI b,bool horizontal,int opacity,bool? trayLight=null){
        if((long)b.W*b.H>4_194_304)return false;
        var target=GetDC(0);
        if(target==0)return false;
        var dc=CreateCompatibleDC(target);
        nint bmp=0,old=0;
        try{
            if(dc==0)return false;
            var header=new Header{Size=40,Width=b.W,Height=-b.H,Planes=1,Bits=32};
            bmp=CreateDIBSection(dc,ref header,0,out var data,0,0);
            if(bmp==0||data==0)return false;
            old=SelectObject(dc,bmp);
            if(old==0||old==-1)return false;
            int length=horizontal?b.W:b.H,depth=horizontal?b.H:b.W;
            var pixels=new int[b.W*b.H];
            if(trayLight is bool light)TrayContrast.Fill(pixels,b.W,b.H,light);
            else for(int i=0;i<length;i++){
                int line=Premultiply(0xffffff,Alpha(i/(length-1d),opacity));
                for(int j=0;j<depth;j++){
                    pixels[horizontal?j*b.W+i:i*b.W+j]=line;
                }
            }
            Marshal.Copy(pixels,0,data,pixels.Length);
            var origin=new Native.Pt(b.L,b.T);var size=new Native.Pt(b.W,b.H);var zero=new Native.Pt();
            var blend=new Blend{Alpha=255,Format=1};
            return UpdateLayeredWindow(hwnd,target,ref origin,ref size,dc,ref zero,0,ref blend,2);
        }finally{
            if(old!=0&&old!=-1)SelectObject(dc,old);
            if(bmp!=0)DeleteObject(bmp);
            if(dc!=0)DeleteDC(dc);
            ReleaseDC(0,target);
        }
    }
    internal void Hide(){if(hwnd!=0&&Native.IsWindowVisible(hwnd))Native.ShowWindow(hwnd,0);}
    public void Dispose(){
        if(hwnd!=0)DestroyWindow(hwnd);
        hwnd=0;last=default;lastPaint=default;
    }
}
