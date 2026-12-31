namespace QiGe;

// Position and fullscreen checks continue at the controller's fast cadence.
// Only the expensive UI Automation button measurement can back off.
internal struct ButtonSampling {
    long next,activeUntil;
    internal void Wake(long now){
        next=now;activeUntil=now+1400;
    }
    internal bool Take(long now){
        if(now<next)return false;
        next=now+(now<activeUntil?360:1650);
        return true;
    }
}

// One pair of small input-transparent windows per exposed tray. Geometry
// comes from that tray's actual button group, never from a desktop-wide bar.
internal sealed class TaskbarBand:IDisposable {
    readonly nint tray;
    readonly TaskbarLift lift;
    readonly TaskbarStrip upper=new(),lower=new();
    readonly TrayContrast background=new();
    internal bool? TrayLight {get;set;}
    Native.RectI bar;
    Native.RectI? group;
    TaskbarStyle? style;
    TaskbarCoverage coverage;
    int raised,misses;
    double scale;
    bool reading,disposed,drawFailed;
    ButtonSampling sampling;
    int geometry;
    internal bool Waiting=>misses>2;
    internal bool Unsupported=>lift.Unsupported;
    internal TaskbarLayoutGuard LayoutGuard=>lift.LayoutGuard;
    internal bool Moved=>!Native.GetWindowRect(tray,out var live)||!live.Equals(bar);
    internal TaskbarBand(nint tray,IconLease lease,TaskbarLift.Observer observer){
        this.tray=tray;lift=new TaskbarLift(tray,lease,observer);
    }
    internal static (Native.RectI Top,Native.RectI Bottom) Layout(
        Native.RectI bar,Native.RectI buttons,TaskbarStyle style,int raised,double scale,bool bottomDock,bool fitInside=false){
        bool horizontal=bar.W>=bar.H;
        int start=horizontal?bar.L:bar.T,end=horizontal?bar.R:bar.B;
        int near=horizontal?bar.T:bar.L,depth=horizontal?bar.H:bar.W;
        int a=horizontal?buttons.L:buttons.T,b=horizontal?buttons.R:buttons.B;
        if(depth<8||b<=start||a>=end||b<=a||scale<=0)return default;
        int Px(int dip)=>(int)Math.Round(scale*dip,MidpointRounding.AwayFromZero);
        // Keep the tips of the fade just beyond the first and last button.
        a=Math.Max(start,a-Px(24)); b=Math.Min(end,b+Px(24));
        if(b-a<2)return default;
        int center=near+depth/2-(horizontal?raised:0);
        bool small=depth<Px(42);
        int half=Px(small?8:12);
        int thick=Platform.Clamp(Px(style.LineThickness),1,Math.Max(1,depth/10));
        int upperGap=Px(style.LineTopGap),lowerGap=Px(style.LineBottomGap);
        int before=Math.Max(near,center-half-upperGap-thick);
        if(horizontal&&bottomDock){
            // The background moves with the native tray. Its upper corner
            // can now extend above the old desktop work area.
            int highlight=Math.Max(near-raised,center-Px(small?14:20));
            before=highlight-upperGap-thick;
            if(fitInside)before=Math.Max(near,before);
        }
        // Reserve the native running-app dots beneath the glyphs.
        int indicators=horizontal?Px(small?6:8):0;
        int after=Math.Min(near+depth-thick,center+half+lowerGap+indicators);
        Native.RectI Line(int n)=>horizontal?
            new Native.RectI{L=a,R=b,T=n,B=n+thick}:
            new Native.RectI{T=a,B=b,L=n,R=n+thick};
        return (Line(before),Line(after));
    }
    void Hide(){upper.Hide();lower.Hide();drawFailed=false;}
    internal void PreviewLines(bool canLift,bool protect,bool preventRedock){
        // The active scene is edited in place. Reuse the last measured group
        // while dragging instead of performing a UIA traversal per slider tick.
        if(style!=null&&!disposed&&Native.GetWindowRect(tray,out var live)&&live.Equals(bar))
            Update(live,style,canLift,coverage,protect,preventRedock,true);
    }
    internal bool Update(Native.RectI rect,TaskbarStyle next,bool canLift,TaskbarCoverage state,bool protect,bool preventRedock,bool previewOnly=false,bool activated=false){
        if(disposed)return true;
        var dpi=Math.Max(1d,Native.GetDpiForWindow(tray)/96d);
        if(scale!=dpi||!rect.Equals(bar)&&(rect.L!=bar.L||rect.W!=bar.W||rect.H!=bar.H||rect.H>=rect.W)){
            group=null;Hide();background.Hide();misses=0;geometry++;
        }
        bar=rect;coverage=state;scale=dpi;
        // A menu can cover the tray's center while Explorer re-docks it.
        // Exposure controls painting only, never the native position.
        bool allow=canLift&&coverage==TaskbarCoverage.Clear&&TaskbarLift.Distance(tray,bar)>=0;
        raised=lift.Set(allow?TaskbarLift.Limit(bar,next.IconLift,scale):0,ref bar,protect,preventRedock);
        if(coverage==TaskbarCoverage.Fullscreen||!TaskbarStrip.Exposed(tray,bar)){
            if(style!=null)geometry++;
            style=null;misses=0;Hide();background.Hide();
            return true;
        }
        bool resumed=style==null;
        style=next;
        if(canLift&&TrayLight is bool light&&TrayContrast.Supports(next))
            background.Update(tray,bar,dpi,light);
        else background.Hide();
        if(!next.Line||next.LineOpacity==0){
            group=null;Hide();misses=0;return true;
        }
        if(group.HasValue)Paint();
        long now=Platform.GetTickCount64();
        if(activated||resumed||group==null&&misses==0)sampling.Wake(now);
        if(!reading&&(!previewOnly||!group.HasValue)&&sampling.Take(now))ReadAsync();
        return !drawFailed;
    }
    async void ReadAsync(){
        reading=true;
        var sampled=bar;
        var version=geometry;
        try{
            // UI Automation can block on Explorer. One outstanding read per
            // tray at most, outside the STA used for tile input and drawing.
            var result=await Task.Run(()=>TaskbarIcons.Measure(tray,sampled));
            if(disposed||geometry!=version||style==null||!sampled.Equals(bar)||!style.Line||style.LineOpacity==0)return;
            if(!Native.GetWindowRect(tray,out var live)||!live.Equals(bar)||!TaskbarStrip.Exposed(tray,bar)){
                Hide();return;
            }
            if(!result.HasValue){
                if(++misses==1)sampling.Wake(Platform.GetTickCount64());
                else{group=null;Hide();}
                return;
            }
            if(!result.Equals(group))sampling.Wake(Platform.GetTickCount64());
            group=result;misses=0;Paint();
        }catch(Exception ex){
            if(!disposed&&geometry==version&&++misses==1){Store.Log(ex);sampling.Wake(Platform.GetTickCount64());}
            else if(!disposed&&geometry==version){group=null;Hide();}
        }finally{reading=false;}
    }
    void Paint(){
        if(style==null||group==null)return;
        var dock=TaskbarLift.Shift(bar,raised);
        var (a,b)=Layout(dock,group.Value,style,raised,scale,TaskbarStrip.IsBottom(tray,dock),
            coverage==TaskbarCoverage.WorkArea);
        drawFailed=false;
        if(style.LineTop)drawFailed|=!upper.Show(tray,bar,a,style.LineOpacity,lower.Handle);
        else upper.Hide();
        if(style.LineBottom)drawFailed|=!lower.Show(tray,bar,b,style.LineOpacity,upper.Handle);
        else lower.Hide();
    }
    public void Dispose(){
        disposed=true;background.Dispose();lift.Restore();upper.Dispose();lower.Dispose();
    }

#if QIGE_CHECKS
    internal static void Checks(Action<bool,string> expect){
        var bar=new Native.RectI{L=0,T=1032,R=1920,B=1080};
        var icons=new Native.RectI{L=674,T=1032,R=1247,B=1080};
        var preset=new TaskbarStyle{LineThickness=2,LineTopGap=2,LineBottomGap=5,IconLift=4};
        var offsetBar=TaskbarLift.Shift(bar,-12);
        expect(TaskbarLift.AtOriginalDock(bar,bar,12,false)&&
               !TaskbarLift.AtOriginalDock(offsetBar,bar,12,false)&&
               !TaskbarLift.AtOriginalDock(TaskbarLift.Shift(bar,-3),bar,12,false),
               "右键激活、菜单关闭失焦均按真实位置校正，忽略正常上移和外部偏移");
        expect(!TaskbarLift.AtOriginalDock(bar,bar,0,false)&&
               !TaskbarLift.AtOriginalDock(bar,bar,12,true)&&
               !TaskbarLift.AtOriginalDock(new(){L=0,T=1048,R=1920,B=1080},bar,12,false),
               "暂停上移、主动贴底或任务栏改变高度时忽略位置通知");
        var leftDisplay=new Native.RectI{L=-1920,T=1032,R=0,B=1080};
        expect(!TaskbarLift.AtOriginalDock(leftDisplay,bar,12,false)&&
               TaskbarLift.AtOriginalDock(leftDisplay,leftDisplay,12,false),
               "双屏连续激活仅处理匹配原坐标的任务栏");
        var (top,bottom)=Layout(bar,icons,preset,4,1,true);
        var monitor=new System.Drawing.Rectangle(0,0,1920,1080);
        var maximized=new Native.RectI{L=0,T=0,R=1920,B=1032};
        var full=new Native.RectI{L=0,T=0,R=1920,B=1080};
        var offscreen=new Native.RectI{L=-1928,T=-8,R=8,B=1040};
        var half=new Native.RectI{L=0,T=0,R=960,B=1032};
        var smallWindow=new Native.RectI{L=90,T=90,R=700,B=890};
        bool covered=true;
        foreach(var offset in new[]{0,4,8,12,16}){
            var actual=TaskbarLift.Shift(bar,-offset);
            covered&=TaskbarScene.Classify(monitor,actual,maximized,true)==TaskbarCoverage.WorkArea&&
                TaskbarScene.Classify(monitor,actual,full,false)==TaskbarCoverage.Fullscreen&&
                TaskbarScene.Classify(monitor,actual,half,false)==TaskbarCoverage.WorkArea;
        }
        expect(covered,"最大化、贴靠与无边框全屏判断不随实际任务栏位置振荡");
        expect(TaskbarScene.Classify(monitor,bar,offscreen,true)==TaskbarCoverage.Clear&&
               TaskbarScene.Classify(monitor,bar,smallWindow,false)==TaskbarCoverage.Clear,
               "副屏最大化的隐藏边框、普通窗口不影响主屏图标上移");
        expect(TaskbarLift.KnownOffset(0,12,8,1200)&&TaskbarLift.KnownOffset(8,12,8,60)&&
               !TaskbarLift.KnownOffset(8,12,8,1200)&&!TaskbarLift.KnownOffset(9,12,8,10),
               "允许 Explorer 归零与短时异步上次位置，拒绝其他软件设置的偏移");
        var fit=new TaskbarStyle{IconLift=12,LineTopGap=8,LineBottomGap=4,LineThickness=1};
        var clipped=Layout(bar,icons,fit,0,1,true,true);
        var normal=Layout(bar,icons,fit,12,1,true);
        expect(clipped.Top.T==bar.T&&clipped.Bottom.B<=bar.B&&normal.Top.T==1015&&
               fit.IconLift==12&&fit.LineTopGap==8&&fit.LineBottomGap==4,
               "最大化时双线收进任务栏，解除后恢复原间距与上移偏好");
        expect(top.L==650&&top.R==1271&&bottom.L==top.L&&bottom.R==top.R&&
               top.T==1028&&top.B==bar.T-2&&bottom.T==1077&&bottom.H==2&&top.H==2,
               "上白线与选中底板间隔 2px，双线跟随 13 个按钮并保留下方指示点");
        var dockedTop=Layout(bar,icons,preset,4,1,false);
        expect(dockedTop.Top.T>=bar.T&&dockedTop.Bottom.Equals(bottom),"顶部停靠不越屏，调整上白线不影响下白线");
        icons.L+=22;icons.R-=22;
        var fewer=Layout(bar,icons,preset,4,1,true);
        expect(top.W-fewer.Top.W==44&&bottom.W-fewer.Bottom.W==44&&
               top.L+top.R==fewer.Top.L+fewer.Top.R,"少一个可见按钮时双线同步收短 44px");
        bool independent=true;
        for(int a=0;a<=8;a++)for(int b=0;b<=6;b++){
            preset.LineTopGap=a;preset.LineBottomGap=b;
            var actual=Layout(bar,icons,preset,4,1,true);
            independent&=actual.Top.B==bar.T-a&&actual.Bottom.T==bar.T+40+b;
        }
        expect(independent,"上方 9 档与下方 7 档组合独立生效，默认高度和上移量下逐像素可调");
        preset.LineTopGap=1;preset.LineBottomGap=1;preset.LineThickness=3;
        var tight=Layout(bar,icons,preset,4,1,true);
        expect(tight.Top.B>top.B&&tight.Bottom.T<bottom.T&&tight.Top.H==3&&tight.Bottom.H==3,
               "同时调整间距和粗细，两线向按钮组内收");
        expect(TaskbarLift.Limit(bar,22,1)==16&&TaskbarLift.Limit(new(){L=-1920,T=1048,R=0,B=1080},16,1)==16&&
               TaskbarLift.Limit(new(){L=-1920,T=0,R=-1872,B=1080},8,1)==0,"底部普通和小型任务栏均整排移动，竖向保持原位");
        var screen=new System.Drawing.Rectangle(-1920,-1080,1920,1080);
        var baseBar=new Native.RectI{L=-1920,R=0,T=-48,B=0};
        var intact=true;
        for(int px=0;px<=16;px++){
            var moved=TaskbarLift.Shift(baseBar,-px);
            int diff=TaskbarLift.Distance(moved,screen,1);
            intact&=diff==px&&TaskbarLift.Shift(moved,diff).Equals(baseBar)&&moved.H==48&&
                moved.T+4==-44-px&&moved.B-4==-4-px;
        }
        expect(intact&&TaskbarLift.Distance(TaskbarLift.Shift(baseBar,-17),screen,1)<0&&
            TaskbarLift.Distance(TaskbarLift.Shift(baseBar,6),screen,1)<0,
            "副屏负坐标从 0 到 16 px 整排可逆，不接管越界或自动隐藏中的任务栏");
        var safe=true;
        foreach(var factor in new[]{1d,1.25,1.5,2d})foreach(int h in new[]{32,48})foreach(int up in new[]{0,4,8,12,16})
        foreach(int gap in new[]{0,5,12})foreach(int thick in new[]{1,2,4}){
            preset.LineTopGap=Math.Min(8,gap);preset.LineBottomGap=gap;preset.LineThickness=thick;
            var area=new Native.RectI{L=-1920,R=0,T=-120,B=-120+(int)(h*factor)};
            var lift=TaskbarLift.Limit(area,up,factor);
            var pair=Layout(area,new(){L=-1918,R=-1201},preset,lift,factor,true);
            int edge=area.T+area.H/2-lift-(int)Math.Round((h==32?14:20)*factor,MidpointRounding.AwayFromZero);
            safe&=pair.Top.L==area.L&&pair.Top.B<=edge&&pair.Top.B>=area.T-lift-8*factor&&
                  pair.Bottom.B<=area.B&&
                  pair.Top.B<pair.Bottom.T&&pair.Top.W==pair.Bottom.W&&pair.Top.H==pair.Bottom.H;
        }
        expect(safe,"双屏负坐标、四档 DPI、两种高度及极限组合的上白线避开选中底板，外侧间隙不超过 8 DIP");
        var side=Layout(new(){L=-48,R=0,T=0,B=1080},new(){T=220,B=860},preset,0,1,false);
        expect(side.Top.L>=-48&&side.Bottom.R<=0&&side.Top.R<side.Bottom.L&&side.Top.H==side.Bottom.H,
               "任务栏靠左右侧时按按钮区长度显示竖线");
        expect(Layout(bar,default,preset,0,1,true).Top.W==0&&Layout(bar,default,preset,0,1,true).Bottom.W==0,
               "按钮测量缺失不回退到全宽图层");
    }
#endif
}
