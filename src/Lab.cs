using System.Globalization;
namespace QiGe;

internal sealed class Paper : FrameworkElement {
    internal Point Spot=new(.5,.46);
    internal Point? Last;
    internal int Pulse;
    static Color Mix(string s)=>B(s).Color;
    void Label(DrawingContext d,string s,double x,double y,double size,string color,bool bold=false){
        var f=new FormattedText(s,CultureInfo.GetCultureInfo("zh-CN"),FlowDirection.LeftToRight,
            new Typeface(Cn,FontStyles.Normal,bold?FontWeights.Bold:FontWeights.Medium,FontStretches.Normal),
            size,B(color),VisualTreeHelper.GetDpi(this).PixelsPerDip);
        d.DrawText(f,new Point(x-f.Width/2,y-f.Height/2));
    }
    public Paper(){ClipToBounds=true;Cursor=Cursors.Cross;}
    protected override void OnRender(DrawingContext d){
        double w=ActualWidth,h=ActualHeight; if(w<10||h<10)return;
        var sky=new LinearGradientBrush{StartPoint=new(.45,0),EndPoint=new(.55,1)};
        sky.GradientStops.Add(new(Mix("#102641"),0));sky.GradientStops.Add(new(Mix("#215B77"),.52));
        sky.GradientStops.Add(new(Mix("#70B9BD"),.83));sky.GradientStops.Add(new(Mix("#EFCCAC"),1));
        d.DrawRectangle(sky,null,new Rect(0,0,w,h));
        var random=new Random(22);
        for(int k=0;k<140;k++){
            double r=random.NextDouble()*1.5+.2;
            d.DrawEllipse(B(k%6==0?"#D9F9E3AC":"#679DDBEC"),null,new Point(random.NextDouble()*w,random.NextDouble()*h*.67),r,r);
        }
        for(int j=0;j<3;j++){
            var terrain=new StreamGeometry();
            using(var g=terrain.Open()){
                g.BeginFigure(new Point(0,h),true,true);
                for(int i=0;i<=96;i++){
                    double x=i/96.0;
                    var y=h*(.72+j*.078+.057*Math.Sin(x*9.3+j*1.9)+.03*Math.Sin(x*22.0+j)+random.NextDouble()*.02);
                    g.LineTo(new(x*w,y),true,false);
                }
                g.LineTo(new(w,h),true,false);
            }
            d.DrawGeometry(B(new[]{"#386B7E","#1F485F","#122F47"}[j]),null,terrain);
        }
        var pos=new Point(Spot.X*w,Spot.Y*h);
        for(int i=5;i>=1;i--)d.DrawEllipse(B("#12B6F6E9"),null,pos,38+i*12,38+i*12);
        d.DrawEllipse(null,new Pen(B("#889DF2DD"),1.5),pos,63,63);
        d.DrawEllipse(B(Pulse%2==0?"#FFDC94":"#75F1CC"),new Pen(B("#FFFFFCDF"),1.8),pos,39,39);
        Label(d,Pulse==0?"点我":Pulse.ToString(),pos.X,pos.Y,18,"#123A4B",true);
        Label(d,"点击或拖动光球",w/2,h*.46+108,17,"White",true);
        Label(d,"试着收起格子，再点击它原来的位置",w/2,h*.46+137,13,"#E9FAFF");
        if(Last is Point pt){
            d.DrawEllipse(null,new Pen(B("#E4FFFF"),2),pt,14,14);
            d.DrawEllipse(B("#EAFFFF"),null,pt,3,3);
        }
    }
}

internal sealed class Lab : Window {
    internal readonly Paper Scene=new();
    internal readonly List<TileWindow> Tiles=new();
    readonly Profile model=new(){AutoFold=false,IconSize=32,Opacity=88};
    readonly TextBlock info=Txt("鼠标左键点击空白区域，观察计数。",13,Muted);
    readonly List<TextBlock> values=new();
    readonly bool testing;
    internal int Down,Up,Clicks,Doubles,Drags,GridClicks;
    Point? origin;
    bool moving,dragging,ready,running,measuring;
    internal int MessageHits {get;private set;}
    internal Lab(bool test=false){
        testing=test;
        Base(this,"壁纸交互测试  /  栖格桌面",1100,732);MinWidth=940;MinHeight=610;
        var root=new DockPanel{Background=B(BackgroundColor)};
        var head=Docked(Stack(Txt("壁纸交互测试",21,Ink,true),Txt("模拟桌面    /    仅在这个窗口内计数",12,Muted).Gap(4)),
            Row(Txt("自动收起",13,Muted).Gap(right:9),Switch("自动收起",false,v=>{model.AutoFold=v;foreach(var w in Tiles){w.Tile.Auto=null;w.Refresh();}}),
            Btn("重置",Reset).Gap(left:16),Btn("检查点击区域",async()=>{try{await Probe();}catch(Exception e){info.Text=e.Message;}},true).Gap(left:10)));
        var bar=Box(head,"White",0,0);bar.Padding=M(25,17,25,17);DockPanel.SetDock(bar,Dock.Top);root.Children.Add(bar);
        var foot=Stack(info,Txt("双击计入两次单击。自动检查只向本测试窗口发送消息，不操作系统鼠标，不代表 Wallpaper Engine 实测。",12,Muted).Gap(5)).Gap(13,14,24,24);
        DockPanel.SetDock(foot,Dock.Bottom);root.Children.Add(foot);
        var metrics=new UniformGrid{Columns=6};
        foreach(var label in new[]{"按下","释放","有效点击","双击","拖动","图标按下"}){
            var t=Txt("0",22,Accent,true);values.Add(t);
            var cell=Stack(Txt(label,12,Muted),t.Gap(2));cell.Margin=M(26,11,4,8);
            metrics.Children.Add(cell);
        }
        DockPanel.SetDock(metrics,Dock.Bottom);root.Children.Add(metrics);
        root.Children.Add(Scene);Content=root;
        SourceInitialized+=(_,_)=>HwndSource.FromHwnd(Native.Handle(this))!.AddHook(PaperInput);
        LocationChanged+=(_,_)=>ArrangeTiles();
        Scene.SizeChanged+=(_,_)=>ArrangeTiles();
        ContentRendered+=(_,_)=>InitTiles();
        StateChanged+=(_,_)=>Dispatcher.InvokeAsync(ArrangeTiles);
        Closed+=(_,_)=>ready=false;
        KeyDown+=(_,e)=>{if(e.Key==Key.Escape)Close();};
    }
    long lastPress=-10000;
    Point lastPoint;
    // Reads only this window's client messages, never system-wide.
    nint PaperInput(nint hwnd,int msg,nint wParam,nint lParam,ref bool handled){
        if(!ready||running&&!measuring)return 0;
        if(msg is 0x0215 or 0x001F) {origin=null;dragging=moving=false;return 0;}
        if(msg!=0x0201&&msg!=0x0203&&msg!=0x0202&&msg!=0x0200)return 0;
        if(origin==null&&(msg==0x0200||msg==0x0202))return 0;
        var source=HwndSource.FromHwnd(hwnd);
        if(source==null)return 0;
        int x=(short)((long)lParam&65535),y=(short)(((long)lParam>>16)&65535);
        var root=(Visual)source.RootVisual;
        var local=source.CompositionTarget.TransformFromDevice.Transform(new Point(x,y));
        var p=root.TransformToDescendant(Scene).Transform(local);
        if(msg==0x0201||msg==0x0203){
            if(p.X<0||p.Y<0||p.X>=Scene.ActualWidth||p.Y>=Scene.ActualHeight)return 0;
            var now=Platform.GetTickCount64();
            var delta=lastPoint-p;
            bool pair=msg==0x0203||(now-lastPress<=Forms.SystemInformation.DoubleClickTime&&
                Math.Abs(delta.X)<=Forms.SystemInformation.DoubleClickSize.Width/2.0&&
                Math.Abs(delta.Y)<=Forms.SystemInformation.DoubleClickSize.Height/2.0);
            lastPress=pair?-10000:now;lastPoint=p;
            Pressed(p,pair?2:1);
        }else if(msg==0x0202)Released(p);
        else Moved(p);
        handled=true;return 0;
    }
    internal void InitTiles(){
        if(ready)return;
        foreach(var t in new[]{new Tile{Title="开发工具",Width=262,Height=226},new Tile{Title="项目资料",Width=262,Height=226,Tone=1,Folded=true}}){
            model.Tiles.Add(t);
            var w=new TileWindow(t,model,null,this){Owner=this};
            Tiles.Add(w);w.Show();
        }
        ready=true;ArrangeTiles();
    }
    internal bool Area(out Native.RectI r){
        r=default;if(!IsLoaded||!Scene.IsLoaded||WindowState==WindowState.Minimized)return false;
        var a=Scene.PointToScreen(new(0,0));var b=Scene.PointToScreen(new(Scene.ActualWidth,Scene.ActualHeight));
        r=new(){L=(int)a.X,T=(int)a.Y,R=(int)b.X,B=(int)b.Y};return r.W>0&&r.H>0;
    }
    internal void ArrangeTiles(){
        if(!ready||!Area(out var r))return;
        var dpi=VisualTreeHelper.GetDpi(this).DpiScaleX;
        for(int i=0;i<Tiles.Count;i++){
            var t=Tiles[i];var margin=(int)(22*dpi);
            t.MoveRaw(i==0?r.L+margin:r.R-(int)(t.Width*dpi)-margin,r.T+margin);
        }
    }
    internal void Pressed(Point p,int n){
        if(running&&!measuring)return;
        origin=p;Down++;dragging=false;
        if(n%2==0)Doubles++;
        moving=(p-new Point(Scene.Spot.X*Scene.ActualWidth,Scene.Spot.Y*Scene.ActualHeight)).Length<48;
        if(!testing&&!measuring)Native.SetCapture(Native.Handle(this));
        Scene.Last=p;UpdateStats();
    }
    internal void Moved(Point p){
        if(origin is not Point start)return;
        if((p-start).Length>5)dragging=true;
        if(moving&&dragging)Scene.Spot=new(Platform.Clamp(p.X/Scene.ActualWidth,.055,.945),Platform.Clamp(p.Y/Scene.ActualHeight,.12,.88));
        Scene.Last=p;Scene.InvalidateVisual();
    }
    internal void Released(Point p){
        if(origin==null)return;
        Moved(p);Up++;
        if(dragging)Drags++;else{Clicks++;Scene.Pulse++;}
        info.Text=(dragging?"拖动已释放":"壁纸区域收到点击")+"     X "+(int)p.X+"    Y "+(int)p.Y;
        moving=dragging=false;origin=null;if(!testing&&!measuring)Native.ReleaseCapture();UpdateStats();
    }
    internal void Inside(){GridClicks++;info.Text="格内图标已响应。壁纸点击数应保持不变。";UpdateStats();}
    internal void Folded(){if(!running)info.Text="格子高度已变化，请在刚刚露出的区域再次点击。";}
    void UpdateStats(){
        if(measuring)return;
        int i=0;foreach(int x in new[]{Down,Up,Clicks,Doubles,Drags,GridClicks})values[i++].Text=x.ToString();
        Scene.InvalidateVisual();
    }
    void Reset(){
        if(running||Tiles.Count<2)return;
        Down=Up=Clicks=Doubles=Drags=GridClicks=Scene.Pulse=0;
        Scene.Spot=new(.5,.46);Scene.Last=null;
        foreach(var w in Tiles){w.Width=w.Tile.Width=262;w.Tile.Height=226;}
        Tiles[0].Fold(false);Tiles[1].Fold(true);ArrangeTiles();
        UpdateStats();info.Text="计数已清零，格子已归位。";
    }
    internal async Task IsolatedCheck(Func<Task> check){
        if(!testing||!ready||running||origin!=null)throw new InvalidOperationException("需要空闲的独立测试窗口。");
        running=true;
        try{await check();}finally{running=false;}
    }
    T MeasureInput<T>(Func<T> sample){
        var initial=(Down,Up,Clicks,Doubles,Drags,GridClicks,Scene.Pulse,Scene.Last,Scene.Spot,info.Text,
                     lastPress,lastPoint,origin,moving,dragging);
        measuring=true;
        try{return sample();}
        finally{
            measuring=false;
            (Down,Up,Clicks,Doubles,Drags,GridClicks,Scene.Pulse,Scene.Last,Scene.Spot,info.Text,
             lastPress,lastPoint,origin,moving,dragging)=initial;
            UpdateStats();
        }
    }
    // Checks the client-message path separately from hit testing. Always address our own HWND.
    internal int Measure(IEnumerable<Native.Pt> samples)=>MeasureInput(()=>{
        var mine=Native.Handle(this);
        if(mine==0||Native.GetWindowThreadProcessId(mine,out var pid)==0||pid!=Platform.GetCurrentProcessId())return 0;
        int passed=0;
        foreach(var pt in samples){
            var p=pt;
            if(Native.WindowFromPoint(p)!=mine||!Native.ScreenToClient(mine,ref p))continue;
            int oldD=Down,oldU=Up,oldC=Clicks;
            nint pos=(p.Y<<16)|(p.X&0xffff);
            Native.SendMessage(mine,0x201,1,pos);
            Native.SendMessage(mine,0x202,0,pos);
            if(Down==oldD+1&&Up==oldU+1&&Clicks==oldC+1)passed++;
        }
        return passed;
    });
    // Replay a stream that the paper already owns. Test the real decoder and drag
    // state machine without taking OS capture or dispatching input to another app.
    internal bool CapturedGesture(Native.Pt start,Native.Pt over,Native.Pt end,bool cancel){
        if(!testing||!running||origin!=null)return false;
        var mine=Native.Handle(this);
        bool Feed(int msg,Native.Pt p){
            if(!Native.ScreenToClient(mine,ref p))return false;
            bool handled=false;
            PaperInput(mine,msg,msg==0x0202?0:1,(p.Y<<16)|(p.X&0xffff),ref handled);
            return handled;
        }
        Point Local(Native.Pt p)=>Scene.PointFromScreen(new Point(p.X,p.Y));
        Point Ball()=>new(Scene.Spot.X*Scene.ActualWidth,Scene.Spot.Y*Scene.ActualHeight);
        return MeasureInput(()=>{
            var begin=Local(start);
            Scene.Spot=new(begin.X/Scene.ActualWidth,begin.Y/Scene.ActualHeight);
            int d=Down,u=Up,c=Clicks,g=GridClicks,r=Drags;
            lastPress=-10000;
            if(!Feed(0x0201,start)||!moving||!Feed(0x0200,over)||!dragging||(Ball()-Local(over)).Length>2)return false;
            if(cancel){
                bool ignored=false;
                PaperInput(mine,0x0215,0,0,ref ignored); // WM_CAPTURECHANGED
            }
            bool accepted=Feed(0x0202,end);
            return Down==d+1&&Clicks==c&&GridClicks==g&&origin==null&&!dragging&&!moving&&
                (cancel?!accepted&&Up==u&&Drags==r:
                    accepted&&Up==u+1&&Drags==r+1&&(Ball()-Local(end)).Length<=2);
        });
    }
    internal async Task<(int hit,int uncovered,int blocked)> Probe(){
        if(!ready||running||!Area(out var area))return (-1,-1,-1);
        running=true;var a=Tiles[0];var b=Tiles[1];bool f=a.Tile.Folded,s=b.Tile.Folded,auto=model.AutoFold;
        bool? fa=a.Tile.Auto,fb=b.Tile.Auto;
        Native.GetWindowRect(a.Hwnd,out var startA);Native.GetWindowRect(b.Hwnd,out var startB);
        double width=a.Width;int height=a.Tile.Height;
        try{
            model.AutoFold=false;a.Tile.Auto=false;b.Tile.Auto=false;
            a.Width=262;a.Tile.Height=226;
            a.Fold(false);b.Fold(true);
            ArrangeTiles();await Task.Delay(230);
            if(!ready)return(-1,-1,-1);
            var owner=Native.Handle(this);
            Native.GetWindowRect(a.Hwnd,out var rc);
            var samples=Enumerable.Range(0,100).Select(i=>new Native.Pt(
                rc.L+(i%10+1)*rc.W/11,rc.T+(int)(rc.H*.27)+(int)(i/10*rc.H*.07))).ToArray();
            int blocked=samples.Count(p=>Native.WindowFromPoint(p)==a.Hwnd);
            var blank=Enumerable.Range(0,100).Select(i=>new Native.Pt(
                area.L+(int)(area.W*(.38+i%10*.025)),area.T+(int)(area.H*(.07+i/10*.09))));
            int hit=blank.Count(p=>Native.WindowFromPoint(p)==owner);
            MessageHits=Measure(blank);
            a.Fold(true);await Task.Delay(250);
            int uncovered=samples.Count(p=>Native.WindowFromPoint(p)==owner);
            MessageHits+=Measure(samples);
            var ok=hit==100&&blocked==100&&uncovered==100&&MessageHits==200;
            info.Text=(ok?"窗口检查通过":"检查未通过，请确认测试窗口未被遮挡")+"    空白 "+hit+"/100    格内 "+blocked+"/100    收起后 "+uncovered+"/100    消息 "+MessageHits+"/200    未通过率 "+((200-MessageHits)/2.0).ToString("0.#")+"%";
            info.Foreground=B(ok?Accent:"#9D5723");
            return(hit,uncovered,blocked);
        }finally{
            model.AutoFold=auto;running=false;a.Tile.Auto=fa;b.Tile.Auto=fb;
            if(ready){
                a.Width=width;a.Tile.Height=height;
                var text=info.Text;a.Fold(f);b.Fold(s);a.MoveRaw(startA.L,startA.T);b.MoveRaw(startB.L,startB.T);info.Text=text;
            }
        }
    }
}
