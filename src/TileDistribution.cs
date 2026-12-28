using Pixels=System.Drawing.Rectangle;

namespace QiGe;

internal static partial class TileAlignment {
    internal enum Mode { Horizontal, Vertical, Height }

    // Snapping uses physical pixels, including negative coordinates. A folded
    // neighbour keeps the footprint it will occupy when the pointer enters it.
    internal static Pixels Expanded(Pixels visible,int height,Pixels area,double scale){
        int h=Math.Min(area.Height,Px(height,scale));
        return new(visible.X,Math.Min(visible.Y,area.Bottom-h),visible.Width,h);
    }
    internal static Pixels EqualGaps(Pixels raw,Pixels aligned,int height,Pixels area,double scale,Pixels[] peers){
        var open=Expanded(raw,height,area,scale);
        int threshold=Px(8,scale);
        int Match(bool horizontal,int fallback){
            int Start(Pixels r)=>horizontal?r.Left:r.Top;
            int End(Pixels r)=>horizontal?r.Right:r.Bottom;
            bool SameLane(Pixels a,Pixels b)=>horizontal?a.Top<b.Bottom&&a.Bottom>b.Top:a.Left<b.Right&&a.Right>b.Left;
            int size=End(open)-Start(open);
            var lane=peers.Where(r=>SameLane(r,open)).OrderBy(Start).ToArray();
            if(lane.Length<2)return fallback;
            int i=Array.FindIndex(lane,r=>Start(r)>=Start(raw));
            int first=i<0?lane.Length-2:Math.Max(0,i-1);
            var a=lane[first];var b=lane[first+1];
            int gap=Start(b)-End(a);
            if(!SameLane(a,b)||gap<0)return fallback;
            // Continue a pair's spacing at either end, or split the free
            // space inside a pair. Compare edge gaps, not centre distances.
            int target;
            if(i<0)target=End(b)+gap;
            else if(i==0)target=Start(a)-gap-size;
            else if(gap>=size)target=End(a)+(gap-size)/2;
            else return fallback;
            return Math.Abs(target-Start(raw))<=threshold?target:fallback;
        }
        var candidate=new Pixels(Match(true,aligned.X),Match(false,aligned.Y),raw.Width,raw.Height);
        var footprint=Expanded(candidate,height,area,scale);
        return area.Contains(candidate)&&area.Contains(footprint)&&!peers.Any(r=>r.IntersectsWith(footprint))
            ?candidate:aligned;
    }
    internal static Pixels MatchHeight(Pixels rect,Pixels area,double scale,int side,Pixels[] peers){
        if(side==0)return rect;
        int distance=Px(8,scale)+1;
        var result=rect;
        foreach(var peer in peers){
            int delta=Math.Abs(peer.Height-rect.Height);
            if(delta>=distance)continue;
            int y=side<0?rect.Bottom-peer.Height:rect.Top;
            var candidate=new Pixels(rect.Left,y,rect.Width,peer.Height);
            if(!area.Contains(candidate)||peers.Any(r=>r.IntersectsWith(candidate)))continue;
            result=candidate;distance=delta;
        }
        return result;
    }

    // Menu operations use the saved DIP units. Validate the whole group before
    // committing so a locked tile or a small screen cannot cause partial edits.
    internal static string? Arrange(Tile[] tiles,Tile source,Mode mode,int width,int height){
        if(!tiles.Contains(source))return "当前格子所在的显示器不可用。";
        if(tiles.Length<(mode==Mode.Height?2:3))
            return mode==Mode.Height?"同一屏幕至少需要两个格子。":"同一屏幕至少需要三个格子才能等距排列。";
        if(tiles.All(t=>t.Locked||mode==Mode.Height&&t==source))
            return "请先解锁需要调整的格子。";
        if(mode==Mode.Height){
            if(source.Height>height)return "当前格子的展开高度超出屏幕工作区。";
            Pixels Bounds(Tile t,int h)=>new(Math.Min(t.X,width-t.Width),Math.Min(t.Y,height-h),t.Width,h);
            var before=tiles.Select(t=>Bounds(t,t.Height)).ToArray();
            var after=tiles.Select(t=>Bounds(t,t.Locked?t.Height:source.Height)).ToArray();
            static int Overlap(Pixels a,Pixels b){var r=Pixels.Intersect(a,b);return r.Width*r.Height;}
            for(int i=0;i<tiles.Length;i++)
                for(int j=0;j<i;j++)
                    if(Overlap(after[i],after[j])>Overlap(before[i],before[j]))
                        return "统一高度后格子会重叠。请先移动格子，或选择较矮的格子作为参照。";
            foreach(var t in tiles)if(!t.Locked&&t!=source){
                t.Height=source.Height;
                t.Y=Math.Min(t.Y,height-t.Height);
            }
            return null;
        }

        bool horizontal=mode==Mode.Horizontal;
        int limit=horizontal?width:height;
        int Size(Tile t)=>horizontal?t.Width:t.Height;
        int Start(Tile t)=>Platform.Clamp(horizontal?t.X:t.Y,0,Math.Max(0,limit-Size(t)));
        var row=tiles.OrderBy(Start).ToArray();
        int last=row.Length-1;
        var prefix=new int[row.Length];
        for(int i=1;i<=last;i++)prefix[i]=prefix[i-1]+Size(row[i-1]);
        int spare=limit-prefix[last]-Size(row[last]);
        if(spare<0)return horizontal?"格子总宽度超出屏幕工作区，请先缩窄格子。":"格子展开后的总高度超出屏幕工作区，请先降低高度。";
        // Subtract widths/heights first. Equal gaps then form a straight
        // arithmetic progression with any locked tiles as fixed anchors.
        int Offset(int i)=>Start(row[i])-prefix[i];
        int firstLock=Array.FindIndex(row,t=>t.Locked);
        int lastLock=Array.FindLastIndex(row,t=>t.Locked);
        double gap=(Offset(last)-Offset(0))/(double)last;
        if(gap<0)gap=Math.Min(Gap,spare/(double)last);
        double origin;
        const string blocked="锁定的格子限制了可用空间。请先解锁或移动其他格子。";
        if(firstLock<0)origin=Platform.Clamp(Offset(0),0,spare-last*gap);
        else{
            int anchor=Offset(firstLock);
            if(lastLock!=firstLock)gap=(Offset(lastLock)-anchor)/(double)(lastLock-firstLock);
            else{
                if(firstLock>0)gap=Math.Min(gap,anchor/(double)firstLock);
                if(firstLock<last)gap=Math.Min(gap,(spare-anchor)/(double)(last-firstLock));
            }
            if(gap<0)return blocked;
            origin=anchor-firstLock*gap;
        }
        var positions=new int[row.Length];
        for(int i=0;i<=last;i++){
            int p=prefix[i]+(int)Math.Round(origin+i*gap);
            if(p<0||p+Size(row[i])>limit||row[i].Locked&&p!=Start(row[i]))return blocked;
            positions[i]=p;
        }
        for(int i=0;i<=last;i++)if(!row[i].Locked){
            if(horizontal)row[i].X=positions[i];else row[i].Y=positions[i];
        }
        return null;
    }

#if QIGE_CHECKS
    static void DistributionChecks(Action<bool,string> expect){
        Pixels area=new(-1700,-100,1700,1000);
        Pixels a=new(-1300,120,300,210),b=new(-960,120,200,210),c=new(-720,120,150,210);
        bool Snaps(Pixels expected,Pixels left,Pixels right){
            var raw=expected;raw.X+=9;
            return EqualGaps(raw,raw,140,area,1.5,new[]{right,left})==expected;
        }
        expect(Snaps(a,b,c)&&Snaps(b,a,c)&&Snaps(c,a,b),
            "150% 负坐标屏幕，不同宽度的格子可在左端、中间和右端等距吸附");
        var far=b;far.X+=13;
        expect(EqualGaps(far,far,140,area,1.5,new[]{a,c})==far,"超过等距阈值时不吸附");
        Pixels top=new(-800,40,270,140),middle=new(-800,220,270,220),bottom=new(-800,480,270,190);
        bool Vertical(Pixels target,Pixels first,Pixels second){
            var raw=new Pixels(target.X,target.Y+6,target.Width,TileWindow.Bar);
            var result=EqualGaps(raw,raw,target.Height,area,1,new[]{first,second});
            return result.Top==target.Top&&result.Height==TileWindow.Bar;
        }
        expect(Vertical(top,middle,bottom)&&Vertical(middle,top,bottom)&&Vertical(bottom,top,middle),
            "垂直等距吸附按展开高度计算，保留收起状态");
        Pixels near=new(-1600,120,220,216);
        expect(MatchHeight(near,area,1,1,new[]{a}).Top==near.Top&&MatchHeight(near,area,1,1,new[]{a}).Height==210&&
            MatchHeight(near,area,1,-1,new[]{a}).Bottom==near.Bottom&&MatchHeight(near,area,1,-1,new[]{a}).Height==210&&
            MatchHeight(near,area,1,0,new[]{a})==near,"上下边缩放等高吸附，固定对边，左右缩放不改高度");
        var edge=new Pixels(-1600,695,220,205);
        expect(MatchHeight(edge,area,1,1,new[]{a})==edge,"等高吸附不能越过工作区");
        var x=new Tile{X=30,Y=20,Width=300,Height=180,Folded=true};
        var y=new Tile{X=380,Y=280,Width=240,Height=200,Locked=true};
        var z=new Tile{X=800,Y=580,Width=260,Height=240};
        var tiles=new[]{z,x,y};
        expect(Arrange(tiles,y,Mode.Horizontal,1250,900)==null&&y.X==380&&y.X-x.X-x.Width==z.X-y.X-y.Width,
            "右键水平等距保持锁定格子位置，按真实宽度计算间距");
        expect(Arrange(tiles,y,Mode.Vertical,1250,900)==null&&y.Y==280&&y.Y-x.Y-x.Height==z.Y-y.Y-y.Height&&x.Folded,
            "右键垂直等距保持顺序和收起状态");
        expect(Arrange(tiles,x,Mode.Height,1250,900)==null&&z.Height==x.Height&&y.Height==200&&x.Folded,
            "右键等高以当前格子的展开高度为准，跳过锁定格子");
        var prior=(x.Y,y.Y,z.Y);
        expect(Arrange(tiles,x,Mode.Vertical,1250,330)!=null&&prior==(x.Y,y.Y,z.Y),
            "屏幕容纳不下所有展开格子时，拒绝整组修改");
        var lower=new Tile{X=x.X,Y=x.Y+200,Height=160};
        x.Height=260;
        expect(Arrange(new[]{x,lower},x,Mode.Height,1250,420)!=null&&lower.Height==160,
            "统一高度会加重重叠时保持原有布局");
    }
#endif
}

internal sealed partial class TileWindow {
    MenuItem AlignmentMenu(){
        var group=MI("\uE8A9","格子对齐",()=>{});
        void Add(string icon,string title,TileAlignment.Mode mode){
            var item=MI(icon,title,()=>AlignScreen(mode));
            item.ToolTip="只调整同一屏幕的格子，锁定的格子保持不动。";
            group.Items.Add(item);
        }
        Add("\uE8AB","水平等距",TileAlignment.Mode.Horizontal);
        Add("\uE8AA","垂直等距",TileAlignment.Mode.Vertical);
        Add("\uE74B","与当前格子等高",TileAlignment.Mode.Height);
        return group;
    }
    void AlignScreen(TileAlignment.Mode mode){
        if(closed||Hwnd==0)return;
        var screen=Forms.Screen.FromHandle(Hwnd);
        var area=screen.WorkingArea;
        var scale=WindowScale();
        var windows=Manager.Windows.Where(w=>w.IsVisible&&!w.closed&&w.Hwnd!=0&&
            (string.IsNullOrEmpty(w.Tile.Screen)||Profile.Eq(w.Tile.Screen,screen.DeviceName))&&
            Profile.Eq(Forms.Screen.FromHandle(w.Hwnd).DeviceName,screen.DeviceName)).ToArray();
        string? error=TileAlignment.Arrange(windows.Select(w=>w.Tile).ToArray(),Tile,mode,
            (int)Math.Floor(area.Width/scale),(int)Math.Floor(area.Height/scale));
        if(error!=null){Warn(error);return;}
        foreach(var w in windows)if(!w.Tile.Locked)w.Place();
        Manager.LayoutMoved();
    }
}
