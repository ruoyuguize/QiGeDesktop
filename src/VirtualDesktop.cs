namespace QiGe;

// The wallpaper always remains Explorer's own surface. No parent changes,
// global input hooks, mouse forwarding or desktop-sized windows.
internal sealed partial class Manager {
    readonly Dictionary<string,LooseIcon> loose=new(StringComparer.OrdinalIgnoreCase);
    bool fallback,draggingItem;
    internal string? IconWarning {get;private set;}
    internal bool RestoreIcons(){
        StopSelection();CancelWarmup();
        if(!lease.Release())return false;
        ClearDrops();
        foreach(var icon in parked.Values)icon.Close();
        parked.Clear();
        foreach(var icon in loose.Values)icon.Close();
        loose.Clear();return true;
    }
    internal void GroupIcons(bool enable){
        if(!enable&&!RestoreIcons())throw new IOException("系统图标还原失败，请检查桌面右键的“查看”。");
        if(!enable)FinishStartup();
        fallback=false;IconWarning=null;failures=0;waitingForExplorer=false;Config.HideGroupedIcons=enable;
        Changed();SyncVirtual();Settings?.Reload();
    }
    internal void SetDesktopSort(string mode,bool descending){
        mode=DesktopOrder.Normalize(mode);
        descending&=mode!="system";
        if(Config.DesktopSort==mode&&Config.DesktopSortDescending==descending)return;
        Config.DesktopSort=mode;
        Config.DesktopSortDescending=descending;
        Changed();
        // A slow enumeration for the previous column must never win the race.
        ClearDrops();CancelWarmup();BeginWarmup();
    }
    internal void RepackDesktop(){
        if(Complete&&Config.SortsDesktop&&!draggingItem)SyncVirtual();
    }
    long retryAfter;
    int failures;
    void BackToNative(Exception error){
        // Explorer can publish directory events before the shell view has settled.
        // Never switch on a partial snapshot. Retry with a fresh generation.
        if(failures==0)Store.Log(error);
        fallback=true;
        bool restored=RestoreIcons();
        failures=Math.Min(failures+1,6);
        retryAfter=Platform.GetTickCount64()+Math.Min(6000,750L<<(failures-1));
        IconWarning=restored?"暂时保留系统图标，稍后自动重试。"+error.Message:"请在桌面右键的“查看”中恢复图标。";
        Settings?.RefreshCounts();
    }
    void ApplyMetrics(DesktopMetrics layout){
        if(layout==DesktopLayout)return;
        int oldSize=DesktopIconPixels;
        DesktopLayout=layout;
        ClearDrops();
        if(oldSize!=DesktopIconPixels&&Config.FollowDesktopSize)
            foreach(var w in Windows)w.Refresh();
    }
    bool ReadDesktopState(out bool countChanged){
        var state=DesktopView.WithView(view=>{
            view.GetCurrentFolderFlags(out var flags);
            // FileSystemWatcher may run before Explorer drops a removed folder.
            // Reuse this view query rather than enumerating all icons on a timer.
            int count=-1;
            if(Complete&&snapshot!=null)view.ItemCount(2,out count);
            return (hidden:(flags&0x1000)!=0,layout:DesktopView.Metrics(view,flags),count);
        });
        countChanged=state.count>=0&&snapshot!=null&&state.count!=snapshot.Length;
        ApplyMetrics(state.layout);
        return state.hidden;
    }
    void CheckIcons(){
        if(draggingItem||(Preview&&!testingDesktop)||Hidden||Conflict||host==0)return;
        if(!Config.HideGroupedIcons){
            if(Config.FollowDesktopSize&&pollCount%4==0)ApplyMetrics(DesktopView.ReadMetrics());
            return;
        }
        if(fallback){
            if(Platform.GetTickCount64()<retryAfter)return;
            if(!RestoreIcons()){retryAfter=Platform.GetTickCount64()+30000;return;}
            fallback=false;
            SyncVirtual();
            return;
        }
        if(!lease.Owned){
            // The user may have hidden icons before launch, then enabled them later.
            if(waitingForExplorer&&!preparing&&pollCount%4==0)BeginWarmup();
            else if(!preparing&&pollCount%4==0&&DesktopView.ReadMetrics()!=DesktopLayout)BeginWarmup();
            return;
        }
        try{
            if(!lease.GuardReady)throw new InvalidOperationException("图标保护进程已退出。");
            var old=DesktopLayout;
            bool countChanged=false;
            bool hidden=pollCount%2==0&&!preparing?ReadDesktopState(out countChanged):DesktopView.Hidden();
            if(hidden){
                if(countChanged||old!=DesktopLayout){CancelWarmup();BeginWarmup();}
                return;
            }
            // Explorer's “Show desktop icons” clears FWF_NOICONS. Drop the old
            // lease, re-enumerate and acquire again only if groups still need it.
            if(!RestoreIcons())throw new InvalidOperationException("无法释放旧的图标保护标记。");
            BeginWarmup();
        }catch(Exception e){BackToNative(e);}
    }
    bool waitingForExplorer;
    void Reconciled(){
        FinishStartup();
        failures=0;
        if(IconWarning==null)return;
        IconWarning=null;
        Settings?.RefreshCounts();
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
        DesktopLayout=DesktopView.ReadMetrics();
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
            var input=new DataObject(DataFormats.FileDrop,new[]{selected.Path});
            if(w.ExternalDrag(input,DragDropEffects.Link)!=DragDropEffects.Link||!w.ShowingHint||tile.Folded)
                throw new InvalidOperationException("外部快捷方式未点亮格子。");
            w.DragHint(false);
            if(w.ShowingHint||w.ExternalDrag(input,DragDropEffects.Move)!=DragDropEffects.None||w.ShowingHint)
                throw new InvalidOperationException("离开或拒绝移动时仍显示亮边。");
            w.DragHint(true);
            if(!w.ShowingHint)throw new InvalidOperationException("内部拖动未点亮格子。");
            w.DragHint(false);w.Fold(true);
            Report("真实快捷方式数据检查通过，支持引用时展开并高亮，离开及仅移动时清除。");
            var image=new Image{Source=await Files.IconAsync(selected.Path,DesktopIconPixels)};
            var start=new Native.Pt(tileBounds.L+20,tileBounds.T+18);
            var preview=new DragPreview(selected.Path,image,start);
            try{
                await Task.Delay(90);
                var handle=Native.Handle(preview);
                if(!Native.IsDesktopTool(handle)||!Native.GetWindowRect(handle,out var a)||!Native.IsWindowVisible(handle)||image.Source==null)
                    throw new InvalidOperationException("预览未显示或缺少图片。");
                var end=new Native.Pt(start.X+80,start.Y);
                preview.Follow(end);
                await Task.Delay(90);
                if(!Native.GetWindowRect(handle,out var b)||b.L-a.L!=80||b.Contains(end)||
                    Native.WindowFromPoint(new Native.Pt(b.L+b.W/2,b.T+b.H/2))==handle)
                    throw new InvalidOperationException("拖动预览未跟随指针或拦截了命中。");
                Report("快捷方式预览移动 80 像素，预览窗口不拦截命中。");
            }finally{preview.Close();}
            var count=IconCreations;
            clock.Restart();
            if(DropItems(tile,input,DragDropEffects.Link,out var issue)!=DragDropEffects.Link)throw new IOException(issue);
            await Dispatcher.Yield(DispatcherPriority.Loaded);
            await handover;
            Report($"首次拖入到切换完成 {clock.Elapsed.TotalMilliseconds:F1} ms，新建窗口 {IconCreations-count}。{profileSwitch}");
            await Task.Delay(420);
            if(!Complete||!DesktopView.Hidden()||loose.Count!=snapshot.Length-1||loose.ContainsKey(selected.Path))
                throw new InvalidOperationException(IconWarning??"虚拟图标替换失败");
            Report("已分组 1 个，未分组图标独立显示 "+loose.Count+" 个");
            if(Windows.Any(w=>!Native.IsDesktopTool(w.Hwnd))||loose.Values.Any(i=>!Native.IsDesktopTool(i.Hwnd)))
                throw new InvalidOperationException("桌面图标或窗格缺少工具窗口标志");
            Report($"已核对 {Windows.Count} 个窗格和 {loose.Count} 个图标的 Alt+Tab 排除标志。");
            var own=loose.Values.Select(i=>i.Hwnd).ToHashSet();
            int hit=0,total=0;
            var rects=new List<Native.RectI>();
            foreach(var icon in loose.Values){
                Native.GetWindowRect(icon.Hwnd,out var rect);
                rects.Add(rect);
                if(Math.Abs(icon.RenderedPixels-DesktopIconPixels)>1)
                    throw new InvalidOperationException($"图标渲染尺寸异常 {icon.RenderedPixels:F1}，预期 {DesktopIconPixels}");
                if(rect.W>DesktopIconPixels+180||rect.H>DesktopIconPixels+180)throw new InvalidOperationException("图标窗口范围异常");
                var center=new Native.Pt(rect.L+rect.W/2,rect.T+DesktopIconPixels/2);
                var target=Native.WindowFromPoint(center);
                if(target==icon.Hwnd)hit++;
                if(own.Contains(target)||IsDesktopPoint(center))total++;
            }
            Report(total==0?"没有露出的桌面图标可测命中。":$"未被其他应用遮挡的图标命中 {hit}/{total}");
            Report($"已核验 {loose.Count} 个未分组图标，渲染宽度 {DesktopIconPixels} px，系统 {DesktopLayout.Size}，DPI {DesktopLayout.Dpi}，网格 {DesktopLayout.StepX} × {DesktopLayout.StepY}。");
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
            // Simulate a transient placement failure while the lease is live.
            // The queued removal must survive the pause in synchronization.
            HandleLayerFailure(1400);
            if(!Complete||!layerRetry.IsEnabled)throw new InvalidOperationException("未能安排层级重试");
            DropOnDesktop(tile,next.Path,new Native.Pt(next.X+DesktopIconPixels/2+3,next.Y+DesktopIconPixels/2+5));
            await Dispatcher.Yield(DispatcherPriority.Loaded);
            for(int i=0;i<50&&layerRetry.IsEnabled;i++)await Task.Delay(20);
            if(!Complete||layerRetry.IsEnabled||!loose.TryGetValue(next.Path,out var returned)||
                returned.Hwnd!=saved||!Native.IsWindowVisible(saved)||IconCreations!=count||SnapshotReads!=reads)
                throw new InvalidOperationException("层级重试后未能复用移出图标");
            Report("重试期间移出格子的图标已重新可见，复用原窗口，无额外枚举。");
            if(DesktopLayout.Snap&&!DesktopLayout.Auto){
                int half=DesktopIconPixels/2;
                var anchor=returned.Placed??throw new InvalidOperationException("移出后无坐标");
                var cursor=new Native.Pt(anchor.X+half+5,anchor.Y+half+3);
                DropOnDesktop(null,next.Path,cursor);
                var first=returned.Placed??throw new InvalidOperationException("拖动后无坐标");
                if(first.X!=anchor.X||first.Y!=anchor.Y)throw new InvalidOperationException("小幅拖动未吸附原位置");
                foreach(var display in Forms.Screen.AllScreens){
                    var area=display.WorkingArea;
                    cursor=new Native.Pt(area.Left+area.Width/2+7,area.Top+area.Height/2+11);
                    DropOnDesktop(null,next.Path,cursor);
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    var drop=returned.Placed!;
                    Native.GetWindowRect(saved,out var actual);
                    if(!area.Contains(drop.X,drop.Y)||Math.Abs(actual.L+actual.W/2-drop.X-half)>1||
                       Math.Abs(actual.T-drop.Y)>1||Math.Abs(returned.RenderedPixels-DesktopIconPixels)>1)
                        throw new InvalidOperationException("跨屏落点或图标大小错误");
                    DropOnDesktop(null,next.Path,new Native.Pt(drop.X+half-4,drop.Y+half+2));
                    if(returned.Placed!=drop)throw new InvalidOperationException("跨屏吸附不稳定");
                }
                Report($"临时图标依次移至 {Forms.Screen.AllScreens.Length} 个屏幕，落点吸附且物理尺寸保持一致。");
            }
            var stored=returned.Placed;
            CancelWarmup();BeginWarmup();await warmTask.WaitAsync(TimeSpan.FromSeconds(8));
            if(!Complete||loose.Count!=snapshot.Length-1)throw new InvalidOperationException(IconWarning??"图标状态刷新失败");
            if(returned.Placed!=stored)throw new InvalidOperationException("重新枚举后丢失图标位置");
            Report("原生图标隐藏期间重新枚举与刷新正常。");
            // Exercise the real Explorer flag used by View > Show desktop icons.
            if(DesktopView.Hidden(false))throw new InvalidOperationException("无法显示原生图标。");
            CheckIcons();
            await warmTask.WaitAsync(TimeSpan.FromSeconds(12));await handover;
            if(!Complete||!DesktopView.Hidden()||loose.ContainsKey(selected.Path)||loose.Count!=snapshot.Length-1)
                throw new InvalidOperationException(IconWarning??"系统重新显示图标后未恢复去重。");
            Report("重新显示原生图标后自动恢复去重，已入格快捷方式未重复出现。");
            // Simulate a stale view after a directory removal with no later notification.
            int priorReads=SnapshotReads;
            this.snapshot=this.snapshot!.Append(snapshot[0]).ToArray();
            CheckIcons();await warmTask.WaitAsync(TimeSpan.FromSeconds(10));
            if(!Complete||SnapshotReads<=priorReads||this.snapshot?.Length!=snapshot.Length||
               loose.Count!=snapshot.Length-1)throw new InvalidOperationException("桌面项目数量变化未自动刷新");
            Report("模拟移除目录后图标快照滞后，已按资源管理器数量自动刷新。");
            await CheckDesktopSelection(tile,Report);
            await CheckDesktopSort(tile,selected.Path,Report);
            tile.Locked=true;
            var title=tile.Title;
            w.BeginEdit();Rename(tile,"锁定后改名");
            if(w.IsBusy||tile.Title!=title)throw new InvalidOperationException("锁定后仍可编辑标题。");
            Report("锁定时禁止就地编辑和管理器改名。");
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
    // Check the actual visible windows, not just the array returned by Sort.
    // The temporary manager never persists the selected mode or its groups.
    async Task CheckDesktopSort(Tile tile,string selected,Action<string> report){
        var screens=Forms.Screen.AllScreens.OrderByDescending(s=>s.Primary).ThenBy(s=>s.Bounds.Left)
            .ThenBy(s=>s.Bounds.Top).ToArray();
        string[] VisualOrder(){
            if(!Complete||snapshot==null)throw new InvalidOperationException(IconWarning??"排序接管失败");
            var result=loose.Select(p=>{
                if(!Native.GetWindowRect(p.Value.Hwnd,out var r)||!Native.IsWindowVisible(p.Value.Hwnd))
                    throw new InvalidOperationException("排序后的图标不可见");
                return (path:p.Key,screen:Array.FindIndex(screens,s=>s.Bounds.Contains(r.L+r.W/2,r.T+r.H/2)),r.L,r.T);
            }).OrderBy(i=>i.screen).ThenBy(i=>i.L).ThenBy(i=>i.T).Select(i=>i.path).ToArray();
            if(!result.SequenceEqual(Remainder(snapshot,GroupedPaths()).Select(g=>g.Path),StringComparer.OrdinalIgnoreCase))
                throw new InvalidOperationException("屏幕实际排列与排序结果不符");
            if(loose.ContainsKey(DesktopOrder.Computer)&&!Profile.Eq(result[0],DesktopOrder.Computer))
                throw new InvalidOperationException("此电脑未排在第一位");
            return result;
        }
        foreach(string mode in new[]{"name","size","modified"}){
            foreach(bool descending in new[]{false,true}){
                SetDesktopSort(mode,descending);
                await warmTask.WaitAsync(TimeSpan.FromSeconds(10));
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                var paths=VisualOrder();
                if(paths.Contains(selected)||tile.Paths.Count!=1||tile.Paths[0]!=selected)
                    throw new InvalidOperationException("桌面排序改变了格内项目");
                if(mode=="name")continue;
                var values=paths.Where(File.Exists).Select(p=>mode=="size"?new FileInfo(p).Length:File.GetLastWriteTimeUtc(p).Ticks).ToArray();
                if(!values.SequenceEqual(descending?values.OrderByDescending(x=>x):values.OrderBy(x=>x)))
                    throw new InvalidOperationException("桌面文件实际属性顺序不符 "+mode);
            }
            report($"桌面排序 {mode} 升降序核对通过，{loose.Count} 个图标，格内项目不变。");
        }
        if(loose.ContainsKey(DesktopOrder.Computer)){
            var first=loose[DesktopOrder.Computer].Placed!;
            Config.Assign(tile,DesktopOrder.Computer);SyncVirtual();
            var order=VisualOrder();
            var filled=loose[order[0]].Placed!;
            if(loose.ContainsKey(DesktopOrder.Computer)||filled.X!=first.X||filled.Y!=first.Y)
                throw new InvalidOperationException("此电脑入格后没有补位");
            Config.RemoveRef(tile,DesktopOrder.Computer);SyncVirtual();VisualOrder();
            report("此电脑固定首位，入格后不重复且其余图标补位，移出后恢复首位。");
        }
        Config.RemoveRef(tile,selected);SyncVirtual();VisualOrder();
        SetDesktopSort("system",false);
        await warmTask.WaitAsync(TimeSpan.FromSeconds(10));
        if(Complete||DesktopView.Hidden()||loose.Count!=0)throw new InvalidOperationException("关闭排序后未恢复原生图标");
        report("格子清空后仍按设置排序，切回系统排列恢复原生图标。");
        SetDesktopSort("name",false);
        await warmTask.WaitAsync(TimeSpan.FromSeconds(10));await handover;
        VisualOrder();
        await CheckDesktopSelection(tile,report);
        Config.Assign(tile,selected);SyncVirtual();VisualOrder();
        SetDesktopSort("system",false);
        await warmTask.WaitAsync(TimeSpan.FromSeconds(10));
        if(!Complete||loose.ContainsKey(selected))throw new InvalidOperationException("关闭排序后丢失去重");
        report("空格子开启排序正常，已有分组时关闭排序仍然去重。");
    }
    // Short-lived reuse for a drop immediately followed by a drag back out.
    // Never keep a second window for every file already in the user's tiles.
    readonly Dictionary<string,LooseIcon> parked=new(StringComparer.OrdinalIgnoreCase);
    long lastPark;
    void ReleaseParked(){
        if(parked.Count==0||preparing||layerRetry.IsEnabled||draggingItem||Platform.GetTickCount64()-lastPark<8000)return;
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
        layerRetry.Stop();layerAttempts=0;
    }
    static Task<DesktopGlyph[]> ReadDesktopAsync(string mode,bool descending){
        var ready=new TaskCompletionSource<DesktopGlyph[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var sta=new Thread(()=>{
            try{
                var list=DesktopSnapshot.Read();
                if(list.Length>400)throw new InvalidOperationException("桌面项目过多，已保留系统图标。");
                if(Files.Desktop(false).Except(list.Select(g=>g.Path),StringComparer.OrdinalIgnoreCase).Any())
                    throw new InvalidOperationException("桌面项目尚未完整载入。");
                ready.TrySetResult(DesktopOrder.Sort(list,mode,descending));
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
        if(!Available||preparing||layerRetry.IsEnabled||(Preview&&!testingDesktop))return;
        warmTask=PrepareDesktop(++generation,incomingDrop);
    }
    HashSet<string> GroupedPaths()=>Windows.Where(w=>!w.Tile.Mapped&&w.IsVisible)
        .SelectMany(w=>w.Tile.Paths.Count<=500?w.Tile.Paths.AsEnumerable():Files.Sorted(TileFiles.Visible(w.Tile),w.Tile.Sort).Take(500))
        .ToHashSet(StringComparer.OrdinalIgnoreCase);
    async Task PrepareDesktop(int id,bool incomingDrop){
        preparing=true;
        try{
            waitingForExplorer=!Complete&&ReadDesktopState(out _);
            if(waitingForExplorer){FinishStartup();return;}
            // Start the guard in parallel with the first desktop read.
            if(Starting)lease.Prepare();
            SnapshotReads++;
            DesktopGlyph[] glyphs;
            for(int attempt=0;;attempt++){
                try{glyphs=await ReadDesktopAsync(Config.DesktopSort,Config.DesktopSortDescending);break;}
                catch(InvalidOperationException) when(attempt<3){
                    await Task.Delay(200<<attempt);
                    if(id!=generation||!Available)return;
                }
            }
            if(id!=generation||!Available)return;
            if(glyphs.Length==0){RestoreIcons();Reconciled();return;}
            foreach(var g in glyphs)if(g.Path.StartsWith("::"))Files.ShellNames[g.Path]=g.Name;
            var visible=Remainder(glyphs,GroupedPaths());
            // An explicit sort also applies when the last item leaves its tile.
            if(!Config.SortsDesktop&&!Complete&&!incomingDrop&&visible.Length==glyphs.Length){
                snapshot=glyphs;lastSample=Platform.GetTickCount64();
                preparing=false;
                Reconciled();if(loose.Count!=0)SyncVirtual();
                return;
            }
            if(!Complete)lease.Prepare();
            var all=Task.WhenAll(visible.Where(g=>!loose.ContainsKey(g.Path)&&!parked.ContainsKey(g.Path))
                .Select(g=>Files.IconAsync(g.Path,DesktopIconPixels)));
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
                if(!lease.GuardReady)throw new InvalidOperationException("保护进程未就绪，保留系统图标。");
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
        SetSelected(path,false);
        if(!loose.Remove(path,out var icon))return;
        if(loose.Count==0)StopSelection();
        icon.Hide();parked[path]=icon;lastPark=Platform.GetTickCount64();
    }
    void SyncVirtual(){
        if((Preview&&!testingDesktop)||quitting||draggingItem)return;
        try{
            if(!Available){RestoreIcons();return;}
            if(preparing||layerRetry.IsEnabled)return;
            if(snapshot==null){BeginWarmup();return;}
            var grouped=GroupedPaths();
            var keep=Remainder(snapshot,grouped);
            EndSelection(true);
            if(!Config.SortsDesktop&&keep.Length==snapshot.Length){
                StopSelection();
                transition++;
                if(!lease.Release())throw new IOException("系统图标还原失败。");
                ClearDrops();
                foreach(var key in loose.Keys.ToArray())Park(key);
                Reconciled();Settings?.RefreshStatus();return;
            }
            keep=ArrangeIcons(snapshot,keep);
            var names=keep.Select(g=>g.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach(var key in loose.Keys.Where(k=>!names.Contains(k)).ToArray()){
                if(grouped.Contains(key))Park(key);
                else{SetSelected(key,false);loose[key].Close();loose.Remove(key);}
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
            if(!Layer())return;
            var layer=timing.Elapsed.TotalMilliseconds;
            if(Native.DesktopHost()!=host||first&&Native.Tencent||loose.Values.Any(i=>!i.IsVisible||i.Hwnd==0||!Native.IsWindowVisible(i.Hwnd)))
                throw new InvalidOperationException("桌面环境正在切换。");
            var valid=timing.Elapsed.TotalMilliseconds;
            if(first)handover=CompleteHandover(++transition,timing,show,layer,valid);
            else WatchSelection();
        }catch(Exception e){BackToNative(e);}
    }
    async Task CompleteHandover(int id,Stopwatch clock,double show,double layer,double valid){
        // Let WPF submit the fully populated small windows before removing
        // native icons. No application-wide or desktop-sized loading layer.
        await Dispatcher.Yield(DispatcherPriority.Loaded);
        if(id!=transition||!Available||Complete)return;
        try{
            if(layerRetry.IsEnabled)return;
            if(Native.DesktopHost()!=host||loose.Values.Any(i=>!Native.IsWindowVisible(i.Hwnd))||
               Windows.Any(w=>!w.IsVisible||!Native.IsWindowVisible(w.Hwnd)))
                throw new InvalidOperationException("切换时桌面环境发生变化。");
            if(!Layer())return;
            lease.Acquire();WatchSelection();Reconciled();
            profileSwitch=$"图标就位 {show:F1} ms，层级 {layer-show:F1} ms，核验 {valid-layer:F1} ms，渲染和系统切换 {clock.Elapsed.TotalMilliseconds-valid:F1} ms";
            Settings?.RefreshCounts();
        }catch(Exception e){BackToNative(e);}
    }
    // A transient Z-order failure must not tear down the snapshot, guard and
    // every prepared window. Retry on a later dispatcher turn with fresh HWNDs.
    int layerAttempts;
    internal static int LayerRetryMs(int index)=>index switch{0=>40,1=>100,2=>220,_=>0};
    void HandleLayerFailure(int error){
        int delay=LayerRetryMs(layerAttempts);
        if(delay>0&&Available&&snapshot!=null&&Native.DesktopHost()==host&&
            loose.Values.All(i=>i.Hwnd!=0&&Native.IsWindow(i.Hwnd))){
            // Before takeover Explorer still draws these icons. Keep our own
            // copies out of view until the whole band can be placed safely.
            if(!Complete){
                transition++;
                foreach(var key in loose.Keys.ToArray())Park(key);
            }
            layerAttempts++;
            layerRetry.Interval=TimeSpan.FromMilliseconds(delay);
            layerRetry.Start();
            return;
        }
        string reason=error==0?"桌面窗口顺序发生变化":$"系统错误 {error}";
        BackToNative(new InvalidOperationException(
            $"未能将图标放到桌面层。{reason}，尝试 {layerAttempts+1} 次。"));
    }
    void RetryLayer(){
        if(draggingItem&&Available)return;
        layerRetry.Stop();
        if(!Available)return;
        // A drop or removal during the wait may have changed the membership,
        // even if we already own the lease. Reuse the snapshot and windows.
        SyncVirtual();
    }
    // Capture starts on one of our own items and ends on release. A blank
    // desktop drop unlinks only; other applications never receive file data.
    internal static bool OpenOnClick(int clicks,ModifierKeys keys)=>clicks==2&&keys==ModifierKeys.None;
    internal void BindDrag(IconCard item,Image image,TileWindow? pane){
        var from=pane?.Tile;
        string path=item.Path;
        Native.Pt? press=null;
        bool dragging=false,collapse=false;
        string[] dragPaths=Array.Empty<string>();
        TileWindow? hover=null;
        DragPreview? preview=null;
        Window? source=null;
        void Cancel(object sender,KeyEventArgs e){
            if(e.Key!=Key.Escape)return;
            e.Handled=true;
            item.ReleaseMouseCapture();
        }
        void Reset(){
            if(source!=null)source.PreviewKeyDown-=Cancel;
            source=null;
            if(dragging){
                draggingItem=false;
                item.ClearValue(UIElement.OpacityProperty);
                ToolTipService.SetIsEnabled(item,true);
                preview?.Close();preview=null;
            }
            press=null;dragging=false;collapse=false;dragPaths=Array.Empty<string>();item.ClearValue(FrameworkElement.CursorProperty);
            hover?.DragHint(false);hover=null;
        }
        TileWindow? At(Native.Pt p){
            nint window=Native.WindowFromPoint(p);
            return Windows.FirstOrDefault(w=>w.IsVisible&&w.Hwnd==window&&!w.Tile.Mapped);
        }
        item.MouseLeftButtonDown+=(_,e)=>{
            e.Handled=true;
            var keys=SelectionKeys();
            collapse=pane!=null?pane.PressIcon(item,keys):PressIcon(path,keys);
            var owner=Window.GetWindow(item);
            owner?.Activate();item.Focus();
            if(!item.Marked)return;
            if(OpenOnClick(e.ClickCount,keys)){Native.Open(path);return;}
            if(Native.GetCursorPos(out var p)&&item.CaptureMouse()){
                press=p;source=owner;
                if(source!=null)source.PreviewKeyDown+=Cancel;
            }
        };
        item.MouseMove+=(_,e)=>{
            if(press==null)return;
            if(e.LeftButton!=MouseButtonState.Pressed){item.ReleaseMouseCapture();return;}
            if(from?.Mapped==true)return;
            if(!Native.GetCursorPos(out var p))return;
            if(!dragging&&Math.Abs(p.X-press.Value.X)<5&&Math.Abs(p.Y-press.Value.Y)<5)return;
            if(!dragging){
                draggingItem=dragging=true;
                ToolTipService.SetIsEnabled(item,false);
                dragPaths=pane!=null?pane.SelectionFor(item):SelectionFor(path);
                preview=new DragPreview(path,image,p,dragPaths.Length);
                item.Opacity=.4;
            }else preview?.Follow(p);
            var next=At(p);
            if(next!=hover){hover?.DragHint(false);hover=next;hover?.DragHint(true);}
            item.Cursor=next!=null||IsIconDropPoint(p)?Cursors.Hand:Cursors.No;
        };
        item.LostMouseCapture+=(_,_)=>Reset();
        item.Unloaded+=(_,_)=>{if(item.IsMouseCaptured)item.ReleaseMouseCapture();else if(press!=null)Reset();};
        item.MouseLeftButtonUp+=(_,e)=>{
            if(press==null)return;
            e.Handled=true;
            bool finish=Native.GetCursorPos(out var p)&&dragging;
            var target=finish?At(p):null;
            var paths=dragPaths;
            if(!dragging&&collapse){
                if(pane!=null)pane.SelectOnly(item);else SelectOnly(path);
            }
            item.ReleaseMouseCapture();
            if(!finish||Paused||quitting)return;
            if(target!=null){
                if(target.Tile==from)return;
                LinkItems(target.Tile,paths,out var error);
                if(error.Length>0)Warn(error);
            }else if(IsIconDropPoint(p)){
                if(from==null)MoveSelection(paths,path,p);
                else DropOnDesktop(from,path,p,paths);
            }
        };
    }
    bool IsIconDropPoint(Native.Pt p){
        var hit=Native.WindowFromPoint(p);
        return loose.Values.Any(i=>i.Hwnd==hit)||IsDesktopPoint(p);
    }
    bool IsDesktopPoint(Native.Pt p)=>IsDesktopWindow(Native.WindowFromPoint(p));
    bool IsDesktopWindow(nint hwnd){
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
    readonly Image image=new(){Stretch=Stretch.Uniform,SnapsToDevicePixels=true};
    readonly Grid grid=new();
    readonly Manager owner;
    readonly TextBlock symbol;
    readonly TextBlock name;
    readonly string path;
    readonly IconCard card;
    internal bool Marked=>card.Marked;
    internal void Mark(bool value)=>card.Mark(value);
    internal void ReloadIcon()=>Files.FillIcon(image,path,symbol,owner.DesktopIconPixels);
    DesktopMetrics layout;
    DesktopGlyph? last;
    uint dpi;
    internal double RenderedPixels=>image.ActualWidth*VisualTreeHelper.GetDpi(image).DpiScaleX;
    internal DesktopGlyph? Placed=>last;
    internal LooseIcon(Manager manager,DesktopGlyph glyph){
        Title="栖格桌面图标";ShowInTaskbar=false;ShowActivated=false;
        WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
        AllowsTransparency=true;Background=Brushes.Transparent;
        WindowStartupLocation=WindowStartupLocation.Manual;UseLayoutRounding=true;
        owner=manager;layout=manager.DesktopLayout;
        int px=layout.Pixels;
        Width=layout.CardWidth;Height=px+layout.LabelHeight;Left=glyph.X;Top=glyph.Y;
        symbol=Glyph(glyph.Path.StartsWith("::")?"\uE770":"\uE8A5",26,"White");
        grid.Children.Add(symbol);grid.Children.Add(image);
        image.Width=image.Height=px;
        RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
        path=glyph.Path;ReloadIcon();
        name=Txt(glyph.Name,12,"White");name.TextAlignment=TextAlignment.Center;
        name.TextTrimming=TextTrimming.CharacterEllipsis;name.MaxHeight=34;
        name.Effect=new System.Windows.Media.Effects.DropShadowEffect{ShadowDepth=1,BlurRadius=3,Opacity=1};
        grid.Background=B("#01000000");grid.HorizontalAlignment=HorizontalAlignment.Center;
        name.HorizontalAlignment=HorizontalAlignment.Center;name.Background=B("#01000000");
        card=new IconCard(path,Stack(grid,name.Gap(2))){ToolTip=glyph.Name};
        manager.BindDrag(card,image,null);
        PreviewKeyDown+=(_,e)=>manager.OnIconKey(this,e);
        card.MouseRightButtonUp+=(_,e)=>{
            e.Handled=true;
            ShellMenu.Show(this,manager.SelectionFor(path));
        };
        Content=card;
        SourceInitialized+=(_,_)=>{Hwnd=Native.Handle(this);Native.DesktopWindow(Hwnd);HwndSource.FromHwnd(Hwnd)?.AddHook(NoActivate);};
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
        if(last==glyph&&layout==owner.DesktopLayout&&dpi==Native.GetDpiForWindow(Hwnd))return;
        int px=owner.DesktopIconPixels;
        var screen=Forms.Screen.AllScreens.FirstOrDefault(s=>s.Bounds.Contains(glyph.X+px/2,glyph.Y+px/2));
        if(screen==null)
            throw new InvalidOperationException("图标超出当前显示器。");
        if(layout.Pixels!=px)ReloadIcon();
        layout=owner.DesktopLayout;
        name.Text=glyph.Name;
        var wa=screen.WorkingArea;
        int width=layout.CardWidth,height=px+layout.LabelHeight;
        int x=Platform.Clamp(glyph.X-(width-px)/2,wa.Left,Math.Max(wa.Left,wa.Right-width));
        int y=Platform.Clamp(glyph.Y,wa.Top,Math.Max(wa.Top,wa.Bottom-height));
        // Move first. GetDpiForWindow otherwise returns the source monitor's scale.
        if(Forms.Screen.FromHandle(Hwnd).DeviceName!=screen.DeviceName)
            Native.SetWindowPos(Hwnd,0,x,y,width,height,0x14);
        dpi=Native.GetDpiForWindow(Hwnd);
        var scale=Math.Max(1,dpi/96.0);
        var size=px/scale;
        grid.Width=grid.Height=image.Width=image.Height=size;
        symbol.FontSize=Math.Min(26,size);
        Width=width/scale;Height=height/scale;
        if(!Native.SetWindowPos(Hwnd,0,x,y,width,height,0x14))
            throw new InvalidOperationException("无法放置桌面图标。");
        last=glyph;
    }
}
