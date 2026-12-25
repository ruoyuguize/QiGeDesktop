namespace QiGe;

// The wallpaper always remains Explorer's own surface. No parent changes,
// global input hooks, mouse forwarding or desktop-sized windows.
internal sealed partial class Manager {
    readonly Dictionary<string,LooseIcon> loose=new(StringComparer.OrdinalIgnoreCase);
    nint iconTop;
    bool fallback,draggingItem;
    internal string? IconWarning {get;private set;}
    internal bool RestoreIcons(){
        CancelWarmup();
        if(!lease.Release())return false;
        foreach(var icon in parked.Values)icon.Close();
        parked.Clear();
        foreach(var icon in loose.Values)icon.Close();
        loose.Clear();iconTop=0;return true;
    }
    internal void GroupIcons(bool enable){
        if(!enable&&!RestoreIcons())throw new IOException("系统图标还原失败，请检查桌面右键的“查看”。");
        fallback=false;IconWarning=null;Config.HideGroupedIcons=enable;
        Changed();SyncVirtual();Settings?.Reload();
    }
    void BackToNative(Exception error){
        Store.Log(error);fallback=true;
        IconWarning=RestoreIcons()?"已保留系统图标。"+error.Message:"请在桌面右键的“查看”中恢复图标。";
        Settings?.Reload();
    }
    void CheckIcons(){
        if(!lease.Owned||draggingItem)return;
        try{
            if(!lease.GuardReady||!DesktopView.Hidden())throw new InvalidOperationException("图标显示状态发生变化。");
        }catch(Exception e){BackToNative(e);}
    }
    internal static DesktopGlyph[] Remainder(DesktopGlyph[] source,HashSet<string> grouped){
        if(source.Length==0||source.Length>400)throw new InvalidOperationException("桌面图标数量不适合独立显示。");
        return source.Where(icon=>!grouped.Contains(icon.Path)).ToArray();
    }
    bool testingDesktop=false;
    string profileSwitch="";
    // Explicit integration check only. A temporary in-memory layout exercises
    // the live icon lease without touching any desktop file or sending input.
    internal async Task CheckDesktop(string log){
        if(!Preview||File.Exists(Store.Recovery)||DesktopView.Hidden()||Native.Tencent)
            throw new InvalidOperationException("桌面不适合执行临时验证。");
        host=Native.DesktopHost();
        DesktopIconPixels=DesktopView.IconPixels();
        var snapshot=DesktopSnapshot.Read();
        var selected=snapshot.First(g=>Files.Shortcut(g.Path));
        File.WriteAllText(log,$"图标数 {snapshot.Length}，图标大小 {DesktopIconPixels}，Wallpaper Engine {Native.Wallpaper}\n");
        void Report(string s)=>File.AppendAllText(log,s+Environment.NewLine);
        var tile=Config.Tiles[0];tile.Auto=false;tile.Folded=true;
        tile.X=Math.Max(0,Forms.Screen.PrimaryScreen!.WorkingArea.Width-390);tile.Y=12;
        var w=new TileWindow(tile,Config,this);
        Windows.Add(w);w.Show();w.Place();Layer();
        await Task.Delay(300);
        var samples=new List<(Native.Pt p,nint prev)>();
        var geometric=new List<Native.Pt>();
        Native.GetWindowRect(w.Hwnd,out var tileBounds);
        foreach(var screen in Forms.Screen.AllScreens){
            var a=screen.WorkingArea;
            for(int x=a.Left+12;x<a.Right;x+=32)for(int y=a.Top+8;y<a.Bottom;y+=32){
                var p=new Native.Pt(x,y);
                if(tileBounds.Contains(p))continue;
                if(snapshot.Any(g=>Math.Abs(x-g.X-DesktopIconPixels/2)<DesktopIconPixels/2+28&&
                    y>=g.Y-4&&y<=g.Y+DesktopIconPixels+45))continue;
                geometric.Add(p);
                if(!IsDesktopPoint(p))continue;
                samples.Add((p,Native.WindowFromPoint(p)));
            }
        }
        try{
            testingDesktop=true;
            var clock=Stopwatch.StartNew();
            BeginWarmup(true);await warmTask.WaitAsync(TimeSpan.FromSeconds(8));
            if(Complete||DesktopView.Hidden()||parked.Count!=snapshot.Length||parked.Values.Any(i=>i.IsVisible))
                throw new InvalidOperationException(IconWarning??"预加载时出现多余窗口或图标数异常");
            Report($"后台准备 {clock.ElapsedMilliseconds} ms，显示前准备了 {parked.Count} 个不可见图标，原生图标保持可用。");
            var count=IconCreations;
            clock.Restart();
            var input=new DataObject(DataFormats.FileDrop,new[]{selected.Path});
            if(DropItems(tile,input,DragDropEffects.Link,out var issue)!=DragDropEffects.Link)throw new IOException(issue);
            await Dispatcher.Yield(DispatcherPriority.Loaded);
            await handover;
            Report($"首次拖入到切换完成 {clock.Elapsed.TotalMilliseconds:F1} ms，新建窗口 {IconCreations-count}。{profileSwitch}");
            await Task.Delay(420);
            if(!Complete||!DesktopView.Hidden()||loose.Count!=snapshot.Length-1||loose.ContainsKey(selected.Path))
                throw new InvalidOperationException(IconWarning??"虚拟图标替换失败");
            Report("已分组 1 个，未分组图标独立显示 "+loose.Count+" 个");
            var own=loose.Values.Select(i=>i.Hwnd).ToHashSet();
            int hit=0,total=0;
            var rects=new List<Native.RectI>();
            foreach(var icon in loose.Values){
                Native.GetWindowRect(icon.Hwnd,out var rect);
                rects.Add(rect);
                if(rect.W>DesktopIconPixels+180||rect.H>DesktopIconPixels+180)throw new InvalidOperationException("图标窗口范围异常");
                var center=new Native.Pt(rect.L+rect.W/2,rect.T+DesktopIconPixels/2);
                var target=Native.WindowFromPoint(center);
                if(target==icon.Hwnd)hit++;
                if(own.Contains(target)||IsDesktopPoint(center))total++;
            }
            Report(total==0?"没有露出的桌面图标可测命中。":$"未被其他应用遮挡的图标命中 {hit}/{total}");
            int covered=geometric.Count(p=>rects.Any(r=>r.Contains(p)));
            Report($"双屏幕图标外及格子外坐标 {geometric.Count}，落入独立图标窗口矩形 {covered}");
            int through=samples.Count(s=>IsDesktopPoint(s.p));
            int unchanged=samples.Count(s=>Native.WindowFromPoint(s.p)==s.prev);
            int blocked=samples.Count(s=>own.Contains(Native.WindowFromPoint(s.p)));
            Report(samples.Count==0?"桌面空白区被遮挡，实机点击归属未验证。":$"原桌面空白点 {samples.Count}，仍属桌面 {through}，同一窗口 {unchanged}，被图标窗口遮挡 {blocked}");
            if(geometric.Count==0||covered!=0||blocked>0||through!=samples.Count||hit!=total)
                throw new InvalidOperationException("图标或空白区域命中异常");
            var next=snapshot.First(g=>g.Path!=selected.Path&&Files.Shortcut(g.Path));
            var untouched=loose.Where(k=>k.Key!=next.Path).ToDictionary(k=>k.Key,k=>k.Value.Hwnd);
            var saved=loose[next.Path].Hwnd;
            var reads=SnapshotReads;
            clock.Restart();
            LinkItems(tile,new[]{next.Path},out _);
            double hideTime=clock.Elapsed.TotalMilliseconds;
            if(loose.ContainsKey(next.Path)||Native.IsWindowVisible(saved))throw new InvalidOperationException("未立即隐藏目标图标");
            await Dispatcher.Yield(DispatcherPriority.Loaded);
            Report($"再次拖入到目标窗口隐藏 {hideTime:F1} ms，本轮同步共 {clock.Elapsed.TotalMilliseconds:F1} ms");
            if(!Complete||IconCreations!=count||SnapshotReads!=reads||
               untouched.Any(pair=>loose[pair.Key].Hwnd!=pair.Value||!Native.IsWindowVisible(pair.Value)))
                throw new InvalidOperationException(IconWarning??"拖入影响了其他窗口");
            Report($"其余 {untouched.Count} 个窗口句柄和显示状态不变，新增桌面枚举 0 次，新建窗口 0 个。");
            RemovePath(tile,next.Path);await Dispatcher.Yield(DispatcherPriority.Loaded);
            if(!Complete||loose[next.Path].Hwnd!=saved)throw new InvalidOperationException("未能复用移出图标");
            CancelWarmup();BeginWarmup();await warmTask.WaitAsync(TimeSpan.FromSeconds(8));
            if(!Complete||loose.Count!=snapshot.Length-1)throw new InvalidOperationException(IconWarning??"图标状态刷新失败");
            Report("原生图标隐藏期间重新枚举与刷新正常。");
            Config.RemoveRef(tile,selected.Path);SyncVirtual();
            if(Complete||DesktopView.Hidden()||loose.Count!=0)throw new InvalidOperationException("解除分组后图标未恢复");
        }finally{
            RestoreIcons();w.Close();Windows.Clear();testingDesktop=false;
            await Task.Delay(350);
            var after=DesktopSnapshot.Read();
            int same=snapshot.Intersect(after).Count();
            Report($"原位置及名称不变 {same}/{snapshot.Length}，系统隐藏 {DesktopView.Hidden()}，待恢复标记 {File.Exists(Store.Recovery)}");
            if(same!=snapshot.Length||DesktopView.Hidden()||File.Exists(Store.Recovery))throw new InvalidOperationException("原桌面未完全还原");
        }
        Report(samples.Count>0?"PASS":"PASS 分组与恢复，桌面被遮挡时只验证窗口范围");
    }
    // Short-lived reuse for a drop immediately followed by a drag back out.
    // Never keep a second window for every file already in the user's tiles.
    readonly Dictionary<string,LooseIcon> parked=new(StringComparer.OrdinalIgnoreCase);
    long lastPark;
    void ReleaseParked(){
        if(parked.Count==0||preparing||draggingItem||Platform.GetTickCount64()-lastPark<8000)return;
        foreach(var icon in parked.Values)icon.Close();
        parked.Clear();
    }
    DesktopGlyph[]? snapshot;
    int generation;
    bool preparing;
    Task warmTask=Task.CompletedTask;
    Task handover=Task.CompletedTask;
    int transition;
    int SnapshotReads,IconCreations;
    bool Available=>!quitting&&!Paused&&!Hidden&&Config.HideGroupedIcons&&host!=0&&!fallback&&!Conflict;
    void CancelWarmup(){
        generation++;transition++;preparing=false;snapshot=null;
    }
    static Task<DesktopGlyph[]> ReadDesktopAsync(){
        var ready=new TaskCompletionSource<DesktopGlyph[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var sta=new Thread(()=>{
            try{
                var list=DesktopSnapshot.Read();
                if(list.Length>400)throw new InvalidOperationException("桌面项目过多，已保留系统图标。");
                if(Files.Desktop(false).Except(list.Select(g=>g.Path),StringComparer.OrdinalIgnoreCase).Any())
                    throw new InvalidOperationException("桌面项目尚未完整载入。");
                ready.TrySetResult(list);
            }catch(Exception e){ready.TrySetException(e);}
        }){IsBackground=true,Name="栖格桌面图标读取"};
        sta.SetApartmentState(ApartmentState.STA);sta.Start();
        return ready.Task;
    }
    internal void PreviewIncoming(){
        if(!Available||Complete||Preview||preparing)return;
        // Explorer can move its icons without a file notification. Take a
        // fresh snapshot while Explorer's drag is still in progress.
        if(parked.Count==0||Platform.GetTickCount64()-lastSample>1200)BeginWarmup(true);
    }
    long lastSample;
    void BeginWarmup(bool incomingDrop=false){
        if(!Available||preparing||(Preview&&!testingDesktop))return;
        warmTask=PrepareDesktop(++generation,incomingDrop);
    }
    HashSet<string> GroupedPaths()=>Windows.Where(w=>!w.Tile.Mapped&&w.IsVisible)
        .SelectMany(w=>w.Tile.Paths.Count<=500?w.Tile.Paths.AsEnumerable():Files.Sorted(TileFiles.Visible(w.Tile),w.Tile.Sort).Take(500))
        .ToHashSet(StringComparer.OrdinalIgnoreCase);
    async Task PrepareDesktop(int id,bool incomingDrop){
        preparing=true;
        try{
            if(!Complete&&DesktopView.Hidden())return;
            SnapshotReads++;
            var glyphs=await ReadDesktopAsync();
            if(id!=generation||!Available)return;
            if(glyphs.Length==0){RestoreIcons();return;}
            foreach(var g in glyphs)if(g.Path.StartsWith("::"))Files.ShellNames[g.Path]=g.Name;
            var visible=Remainder(glyphs,GroupedPaths());
            // With no desktop files in tiles, leave Explorer in charge. A drag entering
            // a tile requests a fresh snapshot before the first drop.
            if(!Complete&&!incomingDrop&&visible.Length==glyphs.Length){
                snapshot=glyphs;lastSample=Platform.GetTickCount64();
                preparing=false;
                if(loose.Count!=0)SyncVirtual();
                return;
            }
            if(!Complete)lease.Prepare();
            var all=Task.WhenAll(visible.Where(g=>!loose.ContainsKey(g.Path)&&!parked.ContainsKey(g.Path))
                .Select(g=>Files.IconAsync(g.Path)));
            // Do not hold up unrelated icons indefinitely for a slow shell extension.
            await Task.WhenAny(all,Task.Delay(1600));
            if(id!=generation||!Available)return;
            var names=glyphs.Select(g=>g.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach(var p in parked.Keys.Where(p=>!names.Contains(p)).ToArray()){
                parked[p].Close();parked.Remove(p);
            }
            if(!Complete){
                int n=0;
                foreach(var g in visible){
                    if(!parked.ContainsKey(g.Path)){
                        var i=NewIcon(g);parked.Add(g.Path,i);
                        i.Prepare(g);
                        if(++n%2==0)await Dispatcher.Yield(DispatcherPriority.Background);
                        if(id!=generation||!Available)return;
                    }
                }
                var limit=Stopwatch.StartNew();
                while(!lease.GuardReady&&limit.ElapsedMilliseconds<1800){
                    await Task.Delay(12);
                    if(id!=generation||!Available)return;
                }
            }
            snapshot=glyphs;lastPark=lastSample=Platform.GetTickCount64();
            preparing=false;
            if(draggingItem){QueueSync();return;}
            SyncVirtual();
        }catch(Exception e){if(id==generation&&Available)BackToNative(e);}
        finally{if(id==generation)preparing=false;}
    }
    LooseIcon NewIcon(DesktopGlyph g){IconCreations++;return new LooseIcon(this,g);}
    void Park(string path){
        if(!loose.Remove(path,out var icon))return;
        if(icon.Hwnd==iconTop)iconTop=loose.Values.LastOrDefault()?.Hwnd??0;
        icon.Hide();parked[path]=icon;lastPark=Platform.GetTickCount64();
    }
    void SyncVirtual(){
        if((Preview&&!testingDesktop)||quitting||draggingItem)return;
        try{
            if(!Available){RestoreIcons();return;}
            if(preparing)return;
            if(snapshot==null){BeginWarmup();return;}
            var grouped=GroupedPaths();
            var keep=Remainder(snapshot,grouped);
            if(keep.Length==snapshot.Length){
                transition++;
                if(!lease.Release())throw new IOException("系统图标还原失败。");
                foreach(var key in loose.Keys.ToArray())Park(key);
                iconTop=0;return;
            }
            var names=keep.Select(g=>g.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach(var key in loose.Keys.Where(k=>!names.Contains(k)).ToArray()){
                if(grouped.Contains(key))Park(key);
                else{loose[key].Close();loose.Remove(key);}
            }
            bool first=!Complete;
            var timing=Stopwatch.StartNew();
            foreach(var glyph in keep){
                if(!loose.TryGetValue(glyph.Path,out var icon)){
                    if(!parked.Remove(glyph.Path,out icon))icon=NewIcon(glyph);
                    loose.Add(glyph.Path,icon);
                    icon.Show();
                }
                icon.Place(glyph);
            }
            var show=timing.Elapsed.TotalMilliseconds;
            var positions=new List<Native.RectI>();
            foreach(var i in loose.Values){
                if(!Native.GetWindowRect(i.Hwnd,out var r)||r.W<=0||r.H<=0||
                   positions.Any(a=>Math.Abs(r.L-a.L)<DesktopIconPixels/2&&Math.Abs(r.T-a.T)<DesktopIconPixels/2))
                    throw new InvalidOperationException("桌面图标位置无法区分。");
                positions.Add(r);
            }
            Layer();
            var layer=timing.Elapsed.TotalMilliseconds;
            if(fallback)return;
            if(Native.DesktopHost()!=host||first&&Native.Tencent||loose.Values.Any(i=>!i.IsVisible||i.Hwnd==0||!Native.IsWindowVisible(i.Hwnd)))
                throw new InvalidOperationException("桌面环境正在切换。");
            var valid=timing.Elapsed.TotalMilliseconds;
            if(first)handover=CompleteHandover(++transition,timing,show,layer,valid);
        }catch(Exception e){BackToNative(e);}
    }
    async Task CompleteHandover(int id,Stopwatch clock,double show,double layer,double valid){
        // Let WPF submit the fully populated small windows before removing
        // native icons. No application-wide or desktop-sized loading layer.
        await Dispatcher.Yield(DispatcherPriority.Loaded);
        if(id!=transition||!Available||Complete)return;
        try{
            if(Native.DesktopHost()!=host||loose.Values.Any(i=>!Native.IsWindowVisible(i.Hwnd)))
                throw new InvalidOperationException("切换时桌面环境发生变化。");
            lease.Acquire();
            profileSwitch=$"图标就位 {show:F1} ms，层级 {layer-show:F1} ms，核验 {valid-layer:F1} ms，渲染和系统切换 {clock.Elapsed.TotalMilliseconds-valid:F1} ms";
            Settings?.RefreshCounts();
        }catch(Exception e){BackToNative(e);}
    }
    // Maintain just one contiguous band above Explorer. Do not raise windows
    // in front of ordinary applications, even when the user clicks the desktop.
    void LayerIcons(){
        iconTop=0;
        if(loose.Count==0)return;
        nint previous=host;
        foreach(var icon in loose.Values){
            if(!icon.IsVisible)icon.Show();
            if(Native.IsIconic(icon.Hwnd))Native.ShowWindow(icon.Hwnd,4);
            var prior=Native.GetWindow(previous,3);
            if(prior!=icon.Hwnd&&!Native.SetWindowPos(icon.Hwnd,prior,0,0,0,0,0x13)){
                BackToNative(new InvalidOperationException("未能将图标放到桌面层。"));return;
            }
            previous=icon.Hwnd;
        }
        iconTop=previous;
    }
    // Capture starts on one of our own items and ends on release. A blank
    // desktop drop unlinks only; other applications never receive file data.
    internal void BindDrag(FrameworkElement item,Tile? from,string path){
        Native.Pt? press=null;
        bool dragging=false;
        TileWindow? hover=null;
        void Reset(){
            if(dragging)draggingItem=false;
            press=null;dragging=false;item.ClearValue(FrameworkElement.CursorProperty);
            hover?.DragHint(false);hover=null;
        }
        TileWindow? At(Native.Pt p){
            nint window=Native.WindowFromPoint(p);
            return Windows.FirstOrDefault(w=>w.IsVisible&&w.Hwnd==window&&!w.Tile.Mapped);
        }
        item.MouseLeftButtonDown+=(_,e)=>{
            e.Handled=true;
            if(e.ClickCount==2){Native.Open(path);return;}
            Window.GetWindow(item)?.Activate();
            if(Native.GetCursorPos(out var p)&&item.CaptureMouse())press=p;
        };
        item.MouseMove+=(_,e)=>{
            if(press==null)return;
            if(e.LeftButton!=MouseButtonState.Pressed){item.ReleaseMouseCapture();return;}
            if(!Native.GetCursorPos(out var p))return;
            if(!dragging&&Math.Abs(p.X-press.Value.X)<5&&Math.Abs(p.Y-press.Value.Y)<5)return;
            draggingItem=dragging=true;
            var next=At(p);
            if(next!=hover){hover?.DragHint(false);hover=next;hover?.DragHint(true);}
            item.Cursor=next!=null||IsDesktopPoint(p)?Cursors.Hand:Cursors.No;
        };
        item.LostMouseCapture+=(_,_)=>Reset();
        item.MouseLeftButtonUp+=(_,e)=>{
            if(press==null)return;
            e.Handled=true;
            bool finish=Native.GetCursorPos(out var p)&&dragging;
            var target=finish?At(p):null;
            item.ReleaseMouseCapture();
            if(!finish||Paused||quitting)return;
            if(target!=null){
                if(target.Tile==from)return;
                LinkItems(target.Tile,new[]{path},out var error);
                if(error.Length>0)Warn(error);
            }else if(IsDesktopPoint(p)){
                if(from!=null)RemovePath(from,path);
                else if(loose.TryGetValue(path,out var icon))icon.MoveNear(p);
            }
        };
    }
    bool IsDesktopPoint(Native.Pt p){
        var hwnd=Native.WindowFromPoint(p);
        if(host==0||hwnd==0)return false;
        var root=Native.GetAncestor(hwnd,2);
        if(hwnd==host||root==host)return true;
        // When Explorer hides the list view, the window under a wallpaper
        // can belong to a different desktop host. Exclude app windows and
        // Explorer directory windows, including on a secondary display.
        if(root==0||Native.ClassName(root) is not ("Progman" or "WorkerW"))return false;
        Native.GetWindowThreadProcessId(host,out var shellPid);
        Native.GetWindowThreadProcessId(root,out var pid);
        return pid!=0&&pid==shellPid;
    }
}

// One small layered window per ungrouped icon. Transparent corners and all
// space between these windows belong to the desktop, even on a second screen.
internal sealed class LooseIcon:Window {
    internal nint Hwnd {get;private set;}
    readonly Image image=new(){Stretch=Stretch.Uniform};
    readonly int px;
    DesktopGlyph? last;
    internal LooseIcon(Manager manager,DesktopGlyph glyph){
        Title="栖格桌面图标";ShowInTaskbar=false;ShowActivated=false;
        WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
        AllowsTransparency=true;Background=Brushes.Transparent;
        WindowStartupLocation=WindowStartupLocation.Manual;UseLayoutRounding=true;
        px=manager.DesktopIconPixels;Width=px+24;Height=px+38;Left=glyph.X;Top=glyph.Y;
        var symbol=Glyph(glyph.Path.StartsWith("::")?"\uE770":"\uE8A5",26,"White");
        var grid=new Grid();grid.Children.Add(symbol);grid.Children.Add(image);
        image.Width=image.Height=px;
        RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
        Files.FillIcon(image,glyph.Path,symbol);
        var name=Txt(glyph.Name,12,"White");name.TextAlignment=TextAlignment.Center;
        name.TextTrimming=TextTrimming.CharacterEllipsis;name.MaxHeight=34;
        name.Effect=new System.Windows.Media.Effects.DropShadowEffect{ShadowDepth=1,BlurRadius=3,Opacity=1};
        grid.Background=B("#01000000");grid.HorizontalAlignment=HorizontalAlignment.Center;
        name.HorizontalAlignment=HorizontalAlignment.Center;name.Background=B("#01000000");
        var card=Box(Stack(grid,name.Gap(2)),"Transparent",5,0);
        card.ToolTip=glyph.Name;
        card.MouseEnter+=(_,_)=>grid.Background=B("#38FFFFFF");
        card.MouseLeave+=(_,_)=>grid.Background=B("#01000000");
        manager.BindDrag(card,null,glyph.Path);
        card.MouseRightButtonUp+=(_,e)=>{
            e.Handled=true;
            var menu=MenuOf(MI("打开",()=>Native.Open(glyph.Path)));
            if(!glyph.Path.StartsWith("::"))menu.Items.Add(MI("打开所在位置",()=>Native.Reveal(glyph.Path)));
            var targets=MI("加入虚拟格子",()=>{});
            foreach(var t in manager.Config.Tiles.Where(t=>!t.Mapped))
                targets.Items.Add(MI(t.Title,()=>{manager.LinkItems(t,new[]{glyph.Path},out var error);if(error.Length>0)Warn(error);}));
            menu.Items.Add(targets);menu.Items.Add(new Separator());
            menu.Items.Add(MI("设置中心",()=>manager.ShowSettings()));
            menu.Items.Add(MI("恢复原生图标",()=>manager.GroupIcons(false)));
            menu.Items.Add(MI("退出栖格桌面",manager.Quit));
            menu.PlacementTarget=this;menu.Placement=PlacementMode.MousePoint;menu.IsOpen=true;
        };
        Content=card;
        SourceInitialized+=(_,_)=>{Hwnd=Native.Handle(this);HwndSource.FromHwnd(Hwnd)?.AddHook(NoActivate);};
        Closed+=(_,_)=>Hwnd=0;
    }
    static nint NoActivate(nint h,int msg,nint wp,nint lp,ref bool handled){
        if(msg!=0x21)return 0;handled=true;return 3;
    }
    internal void Prepare(DesktopGlyph glyph){
        Opacity=0;
        Show();Place(glyph);UpdateLayout();Hide();
        Opacity=1;
    }
    internal void Place(DesktopGlyph glyph){
        if(last==glyph)return;
        if(!Forms.Screen.AllScreens.Any(s=>s.Bounds.Contains(glyph.X,glyph.Y)))
            throw new InvalidOperationException("图标超出当前显示器。");
        last=glyph;
        Position(glyph.X,glyph.Y);
    }
    internal void MoveNear(Native.Pt p)=>Position(p.X-px/2,p.Y-px/2);
    void Position(int x,int y){
        var screen=Forms.Screen.FromPoint(new System.Drawing.Point(x+px/2,y+px/2));
        var wa=screen.WorkingArea;
        var scale=Native.GetDpiForWindow(Hwnd)/96.0;
        var size=px/scale;
        image.Width=image.Height=size;
        Width=Math.Max(size+8,72);Height=size+37;
        var width=(int)Math.Round(Width*scale);
        var height=(int)Math.Round(Height*scale);
        x=Platform.Clamp(x-(width-px)/2,wa.Left,Math.Max(wa.Left,wa.Right-width));
        y=Platform.Clamp(y,wa.Top,Math.Max(wa.Top,wa.Bottom-height));
        if(!Native.SetWindowPos(Hwnd,0,x,y,width,height,0x14))
            throw new InvalidOperationException("无法放置桌面图标。");
    }
}
