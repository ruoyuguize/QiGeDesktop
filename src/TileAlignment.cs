using Pixels=System.Drawing.Rectangle;

namespace QiGe;

// Window rectangles are physical pixels in the virtual desktop. Saved dimensions
// and offsets are DIPs relative to the chosen monitor's work area.
internal static partial class TileAlignment {
    internal const int Gap=12;
    static int Px(int value,double scale)=>(int)Math.Round(value*scale);

    internal static Pixels Resolve(Tile tile,Pixels area,double scale,System.Drawing.Point shift=default){
        int width=Math.Min(area.Width,Px(tile.Width,scale));
        int height=Math.Min(area.Height,Px(tile.Folded?TileWindow.Bar:tile.Height,scale));
        int x=(int)Platform.Clamp(Math.Round(((double)tile.X+shift.X)*scale),0,area.Width-width);
        int y=(int)Platform.Clamp(Math.Round(((double)tile.Y+shift.Y)*scale),0,area.Height-height);
        return new(area.Left+x,area.Top+y,width,height);
    }

    internal static bool Capture(Tile tile,string screen,Pixels area,double scale,Pixels rect,bool moving=false,
                                 System.Drawing.Point shift=default){
        var expected=Resolve(tile,area,scale,shift);
        var old=(tile.Screen,tile.X,tile.Y,tile.Width,tile.Height);
        bool switched=!string.IsNullOrEmpty(tile.Screen)&&!Profile.Eq(tile.Screen,screen);
        tile.Screen=screen;
        // An expanded tile close to the bottom edge may be temporarily shifted up.
        // Don't turn that projection, or a reduced work area, into a permanent edit.
        if(switched||rect.X!=expected.X)
            tile.X=(int)Math.Round(Platform.Clamp(rect.X-area.Left,0,Math.Max(0,area.Width-rect.Width))/scale);
        if(switched||rect.Y!=expected.Y)
            tile.Y=(int)Math.Round(Platform.Clamp(rect.Y-area.Top,0,Math.Max(0,area.Height-rect.Height))/scale);
        if(!moving&&!switched){
            if(Math.Abs(rect.Width-expected.Width)>1)
                tile.Width=Platform.Clamp((int)Math.Round(rect.Width/scale),206,3000);
            if(!tile.Folded&&Math.Abs(rect.Height-expected.Height)>1)
                tile.Height=Platform.Clamp((int)Math.Round(rect.Height/scale),130,2200);
        }
        return old!=(tile.Screen,tile.X,tile.Y,tile.Width,tile.Height);
    }

    internal static Pixels Snap(Pixels raw,Pixels area,double scale,IEnumerable<Pixels> others,bool enabled){
        if(!enabled)return raw;
        int gap=Px(Gap,scale),distance=Px(8,scale),w=raw.Width,h=raw.Height;
        int x=raw.Left,y=raw.Top,dx=distance+1,dy=distance+1;
        // Each axis chooses the closest line to the original cursor position.
        // Computing a fresh result from raw avoids accumulating snap offsets.
        void X(int target){
            int d=Math.Abs(target-raw.Left);
            if(d<dx&&target>=area.Left&&target+w<=area.Right){x=target;dx=d;}
        }
        void Y(int target){
            int d=Math.Abs(target-raw.Top);
            if(d<dy&&target>=area.Top&&target+h<=area.Bottom){y=target;dy=d;}
        }
        X(area.Left);X(area.Right-w);Y(area.Top);Y(area.Bottom-h);
        foreach(var other in others){
            if(!area.IntersectsWith(other))continue;
            X(other.Left);X(other.Right-w);X(other.Left+(other.Width-w)/2);
            Y(other.Top);Y(other.Bottom-h);Y(other.Top+(other.Height-h)/2);
            if(raw.Top<=other.Bottom+gap+distance&&raw.Bottom>=other.Top-gap-distance){
                X(other.Right);X(other.Left-w);
                X(other.Right+gap);X(other.Left-w-gap);
            }
            if(raw.Left<=other.Right+gap+distance&&raw.Right>=other.Left-gap-distance){
                Y(other.Bottom);Y(other.Top-h);
                Y(other.Bottom+gap);Y(other.Top-h-gap);
            }
        }
        return new(x,y,w,h);
    }

    internal static void Checks(Action<bool,string> expect){
#if QIGE_CHECKS
        DistributionChecks(expect);
        WorkAreaChecks.Run(expect);
#endif
        Pixels area=new(-1920,-120,1920,1080);
        Pixels peer=new(-1400,100,360,240);
        Pixels Align(int x,int y,bool enabled=true)=>Snap(new(x,y,240,160),area,1.5,new[]{peer},enabled);
        expect(Align(-1913,-112)==new Pixels(-1920,-120,240,160)&&Align(-247,792)==new Pixels(-240,800,240,160),
            "四边吸附采用显示器工作区，支持副屏负坐标");
        expect(Align(-1394,174).Left==peer.Left&&Align(-1286,174).Right==peer.Right&&
               Align(-1333,145)==new Pixels(-1340,140,240,160),"格子左右边缘及两条中心线对齐");
        expect(Align(-1017,103)==new Pixels(-1022,100,240,160)&&Align(-1404,362).Top==358&&
               Align(-1038,99).Left==peer.Right,"相邻格子贴边或留出 12 DIP 间距");
        expect(Align(-1017,103,false)==new Pixels(-1017,103,240,160)&&Align(-850,533)==new Pixels(-850,533,240,160),
            "关闭吸附、按下 Alt 或超出阈值时保留原坐标");
        var t=new Tile{Screen="A",X=33,Y=42,Width=310,Height=230};
        var target=new Pixels(-1650,120,465,345);
        expect(Capture(t,"B",area,1.5,target,true)&&t.Screen=="B"&&t.X==180&&t.Y==160&&
               Resolve(t,area,1.5)==target,"跨屏移动保存相对位置和展开尺寸");
        t.Folded=true;
        var bar=new Pixels(target.Left,area.Bottom-66,target.Width,66);
        expect(Capture(t,"B",area,1.5,bar,true)&&Resolve(t,area,1.5)==bar&&t.Height==230,
            "收起后拖至屏幕底部保留展开高度");
        t.Folded=false;
        var open=Resolve(t,area,1.5);
        bool same=!Capture(t,"B",area,1.5,open);
        t.Folded=true;
        expect(open.Bottom==area.Bottom&&same&&Resolve(t,area,1.5)==bar,"展开时临时上移，退出重载后保留收起位置");
        t.Folded=false;
        var resized=new Pixels(-1750,80,500,275);
        expect(Capture(t,"B",area,1.25,resized)&&t.Width==400&&t.Height==220&&
            Resolve(t,area,1.25)==resized&&!Capture(t,"B",area,1.25,resized),"125% 缩放保存位置、大小，重复退出无漂移");
    }
}
