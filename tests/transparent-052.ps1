# Small non-activating, click-through reference swatches behind each bottom
# taskbar. Compare their visible parts to the pixels under the XAML background.
# -InsideTray uses the swatch's own painted pixel as the reference when a
# maximized window covers its exposed half. The display pixel is always
# sampled through the actual tray, and the swatch must be below that tray.
# No screenshots, clicks, desktop changes or external files are required.
#requires -Version 7.0
param([string]$Output,[switch]$InsideTray)
$ErrorActionPreference='Stop'
if(!('QiGeSwatches' -as [type])){
Add-Type @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
public static class QiGeSwatches {
    public struct Rect { public int L,T,R,B; }
    public struct Pt { public int x,y; }
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr d);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr p,IntPtr c,string cls,string name);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr CreateWindowEx(uint ex,string cls,string title,uint style,int x,int y,int w,int h,IntPtr parent,IntPtr menu,IntPtr instance,IntPtr data);
    [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr w);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr w,IntPtr after,int x,int y,int cx,int cy,uint flags);
    [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr w,uint key,byte alpha,uint flags);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Rect r);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Pt p);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h,int flag);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h,uint flag);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h,IntPtr dc);
    [DllImport("user32.dll")] static extern bool UpdateWindow(IntPtr h);
    [DllImport("user32.dll")] static extern int FillRect(IntPtr dc,ref Rect rect,IntPtr brush);
    [DllImport("gdi32.dll")] static extern IntPtr CreateSolidBrush(uint color);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] static extern uint GetPixel(IntPtr dc,int x,int y);
    [DllImport("dwmapi.dll")] static extern int DwmFlush();

    public class Sample {
        public string Tray;
        public int X,Y;
        public string Color,Exposed,Painted,UnderBar;
        public bool TrayAbove,Match;
    }
    static string RGB(uint n) => string.Format("#{0:X2}{1:X2}{2:X2}",n&255,(n>>8)&255,(n>>16)&255);
    static bool Below(IntPtr patch,IntPtr tray){
        var seen=new HashSet<IntPtr>();
        for(var w=GetWindow(patch,3);w!=IntPtr.Zero&&seen.Add(w)&&seen.Count<16384;w=GetWindow(w,3))
            if(w==tray)return true;
        // ForegroundStaging can omit the tray when walking up from the patch.
        // Confirm the same pair in the opposite direction before giving up.
        seen.Clear();
        for(var w=GetWindow(tray,2);w!=IntPtr.Zero&&seen.Add(w)&&seen.Count<16384;w=GetWindow(w,2))
            if(w==patch)return true;
        return false;
    }
    public static List<Sample> Measure(bool inside){
        var zero=IntPtr.Zero;
        var result=new List<Sample>();
        var old=SetThreadDpiAwarenessContext(new IntPtr(-4));
        try {
            foreach(string cls in new[]{"Shell_TrayWnd","Shell_SecondaryTrayWnd"}){
                IntPtr h=zero;
                while((h=FindWindowEx(zero,h,cls,null))!=zero){
                    Rect r;
                    if(!IsWindowVisible(h)||!GetWindowRect(h,out r)||r.R-r.L<600||r.B-r.T<24)continue;
                    int x=r.L+(r.R-r.L)*19/100;
                    int y=r.T;
                    // WS_EX_NOACTIVATE | LAYERED | TOOLWINDOW | TRANSPARENT
                    var patch=CreateWindowEx(0x080800A0,"STATIC","",0x80000000,x-7,y-12,14,24,zero,zero,zero,zero);
                    if(patch==zero)throw new InvalidOperationException("Create swatch");
                    try{
                        if(!SetLayeredWindowAttributes(patch,0,255,2)||!SetWindowPos(patch,h,x-7,y-12,14,24,0x50))
                            throw new InvalidOperationException("Place swatch");
                        UpdateWindow(patch);
                        foreach(uint c in new uint[]{0x1827DF,0x52C02E,0xE89135}){
                            IntPtr brush=CreateSolidBrush(c),dc=GetDC(patch);
                            Rect area=new Rect{R=14,B=24};
                            uint painted;
                            try{ FillRect(dc,ref area,brush);painted=GetPixel(dc,7,18); }
                            finally{ReleaseDC(patch,dc);DeleteObject(brush);}
                            DwmFlush();Thread.Sleep(90);
                            var at=WindowFromPoint(new Pt{x=x,y=y+6});
                            bool tray=(at==h||GetAncestor(at,2)==h)&&Below(patch,h);
                            dc=GetDC(zero);
                            try{
                                uint a=GetPixel(dc,x,y-6),b=GetPixel(dc,x,y+6);
                                result.Add(new Sample{Tray=cls,X=x,Y=y+6,Color=RGB(c),Exposed=RGB(a),Painted=RGB(painted),UnderBar=RGB(b),
                                    TrayAbove=tray,Match=tray&&(inside?painted:a)==c&&b==c});
                            }finally{ReleaseDC(zero,dc);}
                        }
                    }finally{DestroyWindow(patch);}
                }
            }
        }finally{SetThreadDpiAwarenessContext(old);}
        return result;
    }
}
'@
}
$observations=@([QiGeSwatches]::Measure($InsideTray.IsPresent))
$observations|Format-Table
if($Output){$observations|ConvertTo-Json|Set-Content -LiteralPath $Output -Encoding utf8}
if(!$observations.Count -or @($observations|Where-Object {-not $_.Match}).Count){
    throw 'No full match. Check Z order, tray content and background transparency.'
}
