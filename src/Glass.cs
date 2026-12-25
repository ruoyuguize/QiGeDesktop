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
    internal static Brush Edge(bool frosted,int opacity)=>
        opacity<=0?Brushes.Transparent:B(frosted?"#85FFFFFF":"#42FFFFFF");

    // WPF layered windows use a different composition path from the settings window.
    // Clear both the effect and the clip on opt-out, including at 100% transparency.
    [StructLayout(LayoutKind.Sequential)]
    struct Accent {public int state,flags;public uint color;public int animation;}
    [StructLayout(LayoutKind.Sequential)]
    struct Attribute {public int id;public nint data;public nuint length;}
    [DllImport("user32.dll")] static extern bool SetWindowCompositionAttribute(nint hwnd,ref Attribute attribute);
    [DllImport("gdi32.dll")] static extern nint ExtCreateRegion(nint transform,int bytes,[In] int[] data);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(nint obj);
    [DllImport("user32.dll")] static extern int SetWindowRgn(nint hwnd,nint region,bool redraw);
    internal sealed class TileBackdrop {
        bool active,unsupported;
        (int,int,double) clip;

        // The acrylic mask is binary. Sample the WPF outer curve at physical
        // pixel centres, mirroring each corner to avoid a one-pixel overshoot.
        // Encode only the rounded rows and one middle band in RGNDATA.
        static nint RoundedRegion(int width,int height,double radius){
            const int header=8; // RGNDATAHEADER in 32-bit words
            int rows=Math.Min(height/2,(int)Math.Ceiling(radius));
            var data=new int[header+(2*rows+1)*4];
            int end=header;
            void Band(int inset,int top,int bottom){
                if(bottom<=top)return;
                data[end++]=inset;data[end++]=top;
                data[end++]=width-inset;data[end++]=bottom;
            }
            for(int y=0;y<rows;y++){
                double dy=Math.Max(0,radius-y-.5);
                int inset=(int)Math.Ceiling(radius-Math.Sqrt(radius*radius-dy*dy)-.5);
                if(inset==0)break;
                Band(inset,y,y+1);
            }
            int cap=(end-header)/4;
            Band(0,cap,height-cap);
            for(int y=cap-1;y>=0;y--)Band(data[header+y*4],height-y-1,height-y);
            data[0]=header*4;data[1]=1; // RDH_RECTANGLES
            data[2]=(end-header)/4;data[3]=(end-header)*4;
            data[6]=width;data[7]=height;
            return ExtCreateRegion(0,end*4,data);
        }
        void ClearClip(nint hwnd){
            if(clip==default)return;
            clip=default; // SetWindowRgn can synchronously send window messages.
            SetWindowRgn(hwnd,0,true);
        }
        internal void Update(nint hwnd,bool enabled,int radius){
            if(hwnd==0||(unsupported&&enabled))return;
            enabled&=!SystemParameters.HighContrast;
            if(active!=enabled){
                var policy=new Accent{state=enabled?4:0,color=enabled?0x18000000u:0};
                var data=new Attribute{id=19,length=(nuint)Marshal.SizeOf<Accent>()};
                data.data=Marshal.AllocHGlobal((int)data.length);
                try{
                    Marshal.StructureToPtr(policy,data.data,false);
                    if(!SetWindowCompositionAttribute(hwnd,ref data)&&enabled){unsupported=true;return;}
                    active=enabled;
                }catch(EntryPointNotFoundException){unsupported=true;return;}
                finally{Marshal.FreeHGlobal(data.data);}
            }
            if(!active||radius==0){
                ClearClip(hwnd);
                return;
            }
            if(!Native.GetWindowRect(hwnd,out var rect)||rect.W<=0||rect.H<=0)return;
            double pixels=Math.Min(Math.Min(rect.W,rect.H)*.5,radius*Native.GetDpiForWindow(hwnd)/96d);
            var next=(rect.W,rect.H,pixels);
            if(clip==next)return;
            var region=RoundedRegion(rect.W,rect.H,pixels);
            if(region!=0){
                clip=next;
                // The system owns the region only on success.
                if(SetWindowRgn(hwnd,region,true)!=0)return;
                DeleteObject(region);
            }
            // A square or stale blur area would extend outside the tint.
            // Fall back to the WPF surface alone for this window.
            unsupported=true;
            Update(hwnd,false,0);
        }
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
