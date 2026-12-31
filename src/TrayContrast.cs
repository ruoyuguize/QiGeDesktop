using Microsoft.Win32;

namespace QiGe;

// The shell chooses its foreground from the Windows theme. A neutral layer
// underneath the glyphs limits the worst case on moving wallpapers without
// reading screen pixels, editing Windows settings or repainting the icons.
internal sealed class TrayContrast:IDisposable {
    internal static readonly string[] Modes={"auto","light","dark","off"};
    readonly TaskbarStrip panel=new();
    Native.RectI bar;
    Native.RectI? measured;
    int generation;
    long nextRead;
    bool reading,light;
    double scale;

    internal static bool Supports(TaskbarStyle style)=>
        style.Effect is "clear" or "blur" or "acrylic";
    internal static bool? Resolve(string mode){
        if(mode=="off")return null;
        if(mode!="auto")return mode=="light";
        try{
            return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "SystemUsesLightTheme",1) is not 0;
        }catch(Exception e) when(e is IOException or UnauthorizedAccessException or System.Security.SecurityException){
            return null;
        }
    }
    internal static Native.RectI? Bounds(Native.RectI bar,Native.RectI area,double dpi){
        // Never infer a width from the display resolution. Only use a real
        // notification rectangle at one end of this horizontal taskbar.
        if(bar.W<=bar.H||bar.H<16||area.W<8||area.W>bar.W/2||
           area.T>=bar.B||area.B<=bar.T||area.R<=bar.L||area.L>=bar.R||
           Math.Min(Math.Abs(area.L-bar.L),Math.Abs(area.R-bar.R))>bar.H)return null;
        int margin=(int)Math.Round(3*dpi),pad=(int)Math.Round(4*dpi);
        int indent=Math.Min(bar.H/7,(int)Math.Round(4*dpi));
        var b=new Native.RectI{L=Math.Max(bar.L+margin,area.L-pad),R=Math.Min(bar.R-margin,area.R+pad),
            T=bar.T+indent,B=bar.B-indent};
        return b.W>=12&&b.H>=12?b:null;
    }
    internal static void Fill(int[] pixels,int width,int height,bool light){
        double radius=Math.Min(width/2d,height*.27);
        for(int y=0;y<height;y++){
            double dy=Math.Max(0,radius-Math.Min(y+.5,height-y-.5));
            for(int x=0;x<width;x++){
                double dx=Math.Max(0,radius-Math.Min(x+.5,width-x-.5));
                double distance=radius-Math.Sqrt(dx*dx+dy*dy);
                int alpha=(int)Math.Round(158*Platform.Clamp(distance/1.6,0d,1d));
                // Premultiplied BGRA for a black or white background.
                pixels[y*width+x]=(alpha<<24)|(light?alpha*0x010101:0);
            }
        }
    }
    internal void Update(nint tray,Native.RectI current,double dpi,bool useLight){
        if(!current.Equals(bar)||scale!=dpi){Hide();bar=current;scale=dpi;}
        light=useLight;
        var notify=Native.FindWindowEx(tray,0,"TrayNotifyWnd",null);
        if(notify!=0){
            if(reading)generation++;
            measured=Native.IsWindowVisible(notify)&&Native.GetWindowRect(notify,out var b)?b:null;
        }else if(!reading&&Platform.GetTickCount64()>=nextRead){
            // Secondary taskbars only expose the clock via UI Automation.
            ReadClock(tray,bar,generation);
        }
        Paint(tray);
    }
    async void ReadClock(nint tray,Native.RectI sampled,int version){
        reading=true;
        try{
            var result=await Task.Run(()=>TaskbarIcons.Measure(tray,sampled,true));
            if(version!=generation)return;
            nextRead=Platform.GetTickCount64()+2000;
            if(!Native.GetWindowRect(tray,out var live)||!sampled.Equals(live)||!TaskbarStrip.Exposed(tray,live)){
                Hide();return;
            }
            measured=result;
            Paint(tray);
        }catch(Exception){
            if(version==generation){panel.Hide();measured=null;nextRead=Platform.GetTickCount64()+2500;}
        }finally{reading=false;}
    }
    void Paint(nint tray){
        if(measured is {} area&&Bounds(bar,area,scale) is {} bounds)
            panel.ShowBackground(tray,bounds,light);
        else panel.Hide();
    }
    internal void Hide(){
        if(bar.W!=0)generation++;
        bar=default;nextRead=0;measured=null;panel.Hide();
    }
    public void Dispose(){Hide();panel.Dispose();}

#if QIGE_CHECKS
    internal static void Checks(Action<bool,string> expect){
        var bar=new Native.RectI{L=0,T=1365,R=2560,B=1425};
        var tray=new Native.RectI{L=2199,T=1365,R=2560,B=1425};
        var secondary=new Native.RectI{L=-1920,T=1261,R=0,B=1321};
        var clock=new Native.RectI{L=-96,T=1261,R=-10,B=1321};
        expect(Bounds(bar,tray,1.25) is {L:2194,T:1370,R:2556,B:1420}&&
            Bounds(secondary,clock,1.25) is {L:-101,T:1266,R:-5,B:1316},
            "上移后的主屏托盘和负坐标副屏时钟按真实边界留出圆角");
        expect(Bounds(bar,clock,1.25)==null&&Bounds(bar,bar,1.25)==null&&
            Bounds(bar,new(){L=1200,R=1350,T=1365,B=1425},1)==null,"托盘边界失效时不覆盖应用图标或整条任务栏");
        expect(Resolve("off")==null&&Resolve("light")==true&&Resolve("dark")==false&&
            !Supports(new(){Effect="normal"})&&!Supports(new(){Effect="opaque"})&&Supports(new(){Line=false}),
            "托盘底色独立于分隔线开关，沿用系统背景和纯色时停用");
        var bits=new int[100*40];
        Fill(bits,100,40,true);
        bool pale=bits[0]==0&&(uint)bits[2050]==0x9E9E9E9E;
        Fill(bits,100,40,false);
        expect(pale&&bits[0]==0&&(uint)bits[2050]==0x9E000000,"托盘底色圆角透明，亮暗两种预乘颜色正确");
    }
#endif
}
