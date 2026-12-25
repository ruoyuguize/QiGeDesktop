namespace QiGe;

// Used only by --verify. All coordinates are physical pixels on the current
// monitor, including negative coordinates on a monitor left of the primary.
internal static class WallpaperChecks {
    static Native.RectI Bounds(TileWindow window){
        if(!Native.GetWindowRect(window.Hwnd,out var r)||r.W<=0||r.H<=0)
            throw new InvalidOperationException("无法取得测试格子的窗口范围。");
        return r;
    }
    static bool CorrectSize(TileWindow w,Native.RectI r,int height){
        var dpi=VisualTreeHelper.GetDpi(w);
        return Math.Abs(r.W-w.Tile.Width*dpi.DpiScaleX)<=2&&Math.Abs(r.H-height*dpi.DpiScaleY)<=2;
    }
    static Native.Pt Center(Native.RectI r)=>new(r.L+r.W/2,r.T+r.H/2);
    static Native.Pt[] Corners(Native.RectI r)=>[
        new(r.L+2,r.T+2),new(r.R-3,r.T+2),new(r.L+2,r.B-3),new(r.R-3,r.B-3)
    ];

    internal static async Task Run(Lab lab,Action<bool,string> expect){
        if(lab.Tiles.Count!=2||!lab.Area(out var area)){
            expect(false,"壁纸交互检查需要两个测试格子和可见的模拟壁纸。");
            return;
        }
        var owner=Native.Handle(lab);
        var tiles=lab.Tiles;
        var saved=tiles.Select(w=>(Window:w,Rect:Bounds(w),w.Tile.Auto,w.Tile.Radius,w.Tile.Folded,w.IsVisible)).ToArray();
        void CheckPaper(string name,Native.Pt[] points){
            int hits=lab.Measure(points);
            expect(points.Length>0&&hits==points.Length,$"{name}，壁纸命中及按下释放 {hits}/{points.Length}");
        }
        await lab.IsolatedCheck(async ()=>{
            try{
                foreach(var w in tiles){
                    w.Tile.Auto=false;
                    w.Tile.Radius=30;
                    if(!w.IsVisible)w.Show();
                    w.Fold(false);
                }
                lab.ArrangeTiles();
                await Task.Delay(230);
                var full=tiles.Select(Bounds).ToArray();
                bool expanded=tiles.Select((w,i)=>CorrectSize(w,full[i],w.Tile.Height)&&
                    Native.WindowFromPoint(Center(full[i]))==w.Hwnd).All(b=>b);
                expect(expanded,"双格展开后各自的窗口尺寸与中央命中正确");
                var left=full[0];var right=full[1];
                var gap=(from col in Enumerable.Range(0,9)
                         from row in Enumerable.Range(1,5)
                         select new Native.Pt(left.R+2+(right.L-left.R-5)*col/8,
                             left.T+left.H*row/6)).ToArray();
                CheckPaper("两格之间及边缘外侧",gap);
                CheckPaper("展开时四个透明圆角",full.SelectMany(Corners).ToArray());

                // A genuine free press, an intermediate point inside the first
                // tile, then a release on paper below it. The capture itself is
                // simulated so the test cannot interfere with a user's drag.
                var start=Center(area);var over=Center(left);
                var end=new Native.Pt(over.X,area.T+area.H*3/4);
                bool route=Native.WindowFromPoint(start)==owner&&Native.WindowFromPoint(over)==tiles[0].Hwnd&&
                           Native.WindowFromPoint(end)==owner;
                expect(route&&lab.CapturedGesture(start,over,end,false),"模拟已捕获的壁纸拖动越过格子，释放仅计一次拖动");
                expect(route&&lab.CapturedGesture(start,over,end,true),"模拟拖动中失去捕获，后续释放不产生点击");

                foreach(var w in tiles)w.Fold(true);
                await Task.Delay(220);
                var bars=tiles.Select(Bounds).ToArray();
                bool folded=tiles.Select((w,i)=>CorrectSize(w,bars[i],TileWindow.Bar)&&
                    bars[i].H<full[i].H&&Native.WindowFromPoint(Center(bars[i]))==w.Hwnd).All(b=>b);
                expect(folded,"双格收起后仅保留标题栏高度，标题仍可点击");
                CheckPaper("收起时四个透明圆角",bars.SelectMany(Corners).ToArray());
                var exposed=(from r in bars
                             from col in Enumerable.Range(1,7)
                             from dy in new[]{1,5,18,40}
                             select new Native.Pt(r.L+r.W*col/8,r.B+dy)).ToArray();
                CheckPaper("标题栏下沿及原内容区域",exposed);
                foreach(var w in tiles)w.Hide();
                await Task.Delay(120);
                expect(tiles.All(w=>!w.IsVisible&&!Native.IsWindowVisible(w.Hwnd)),"隐藏两格后无可见格子窗口");
                CheckPaper("隐藏后原标题栏与内容区域",bars.Concat(full).Select(Center).Concat(exposed).ToArray());
                // Exercise the exact ungrouped icon implementation on top of the
                // simulated wallpaper, independent of desktop occlusion.
                using var preview=new Manager(null,true);
                var glyph=new DesktopGlyph(Environment.SystemDirectory,"演示",start.X-24,start.Y-24);
                var icon=new LooseIcon(preview,glyph){Owner=lab,Topmost=lab.Topmost};
                try{
                    icon.Show();icon.Place(glyph);
                    await Task.Delay(230);
                    Native.GetWindowRect(icon.Hwnd,out var r);
                    expect(Native.WindowFromPoint(start)==icon.Hwnd&&!icon.ShowInTaskbar,"未分组图标中心可以点击，无任务栏按钮");
                    var side=(from x in new[]{r.L-2,r.L+1,r.R-2,r.R+1}
                              from dy in new[]{2,10,20,28,40}
                              select new Native.Pt(x,r.T+dy)).ToArray();
                    CheckPaper("独立图标两侧及窗口内部透明间隙",side);
                }finally{icon.Close();}
                await Task.Delay(100);
                CheckPaper("分组后露出的原图标中心",[start]);
            }finally{
                foreach(var state in saved){
                    var w=state.Window;
                    if(w.Hwnd==0)continue;
                    w.Tile.Radius=state.Radius;
                    w.Tile.Auto=state.Auto;
                    if(state.IsVisible)w.Show();else w.Hide();
                    w.Fold(state.Folded);
                    w.MoveRaw(state.Rect.L,state.Rect.T);
                }
            }
        });
    }
}
