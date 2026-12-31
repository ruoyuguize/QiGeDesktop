#if QIGE_CHECKS
namespace QiGe;

// All file operations are confined to the unique test root. No shell
// subscription, system preference changes or global key injection.
internal static class StabilityChecks {
    internal static async Task Run(string work,Action<bool,string> expect){
        var root=Directory.CreateDirectory(Path.Combine(work,"稳定性")).FullName;
        CheckCadence(expect);
        CheckProfile(root,expect);
        CheckQueue(root,expect);
        await CheckWatcher(root,expect);
        await CheckMapped(root,expect);
        CheckView(expect);
    }
    static void CheckCadence(Action<bool,string> expect){
        RetryDelay retry=new();
        expect(!retry.Pending&&retry.Ready(0)&&retry.Fail(10)==1000&&!retry.Ready(1009)&&retry.Ready(1010),
            "首次写入失败等一秒才重试");
        expect(Enumerable.Range(0,10).Select(_=>retry.Fail(1000)).SequenceEqual(new[]{2000,4000,8000,16000,30000,30000,30000,30000,30000,30000})&&
               !retry.Ready(30999)&&retry.Ready(31000),"连续失败退避上限为三十秒");
        retry.Reset();
        expect(!retry.Pending&&retry.Fail(500)==1000,"成功后新的故障从短延时开始");
        FolderDelay delay=new();
        delay.Notice(100,true);delay.Notice(450,true);
        expect(delay.Wait(650,false)==350&&delay.Wait(1000,false)==0,"桌面创建与改名在安静期后一次同步");
        for(int i=500;i<2000;i++)delay.Notice(i,true);
        expect(delay.Wait(1599,false)==1&&delay.Wait(1600,false)==0&&delay.Wait(1600,true)==200,
            "持续写入最多合并 1.5 秒，编辑拖动或原生菜单未结束时暂缓");
        delay.Reset();delay.Notice(2100,false);delay.Notice(2500,false);
        expect(delay.Wait(2650,false)==0,"普通文件内容变化不会不断推迟刷新");
        var sample=new ButtonSampling();
        int requests=0;
        for(int ms=0;ms<60000;ms+=630)if(sample.Take(ms))requests++;
        expect(requests>=30&&requests<=35,"稳定任务栏每分钟测量按钮范围不超过 35 次");
        sample.Wake(60000);
        expect(sample.Take(60000)&&!sample.Take(60080)&&sample.Take(60400)&&sample.Take(61000),
            "切换应用后立即测量并跟进动画，移动窗口时限制重复读取");
        var peers=SessionApps.Include(default,"DesktopMgr64",false);
        peers=SessionApps.Include(peers,"TranslucentTB.exe.backup",true);
        expect(!peers.Organizer&&!peers.Taskbar,"其他登录会话及近似名称不触发冲突");
        peers=SessionApps.Include(peers,"DESKTOPMGR",true);
        peers=SessionApps.Include(peers,"translucenttb",true);
        expect(peers.Organizer&&peers.Taskbar&&SessionApps.Include(default,"desktopmgr64",true).Organizer,
            "共享快照分别识别两种整理进程名与独立任务栏进程");
    }
    static void CheckProfile(string root,Action<bool,string> expect){
        string original=Store.Dir;
        try{
            Store.Dir=Path.Combine(root,"profile");
            string path=Store.Config,bak=path+".bak";
            var p=Profile.New();
            p.Tiles[0].X=314;p.Tiles[0].Locked=true;
            Store.Save(p);p.Tiles[0].X=628;Store.Save(p);
            using(var locked=File.Open(path,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){
                bool denied=false;
                try{Store.Load();}catch(IOException){denied=true;}
                expect(denied&&Store.Read(bak).Tiles[0].X==314&&Directory.GetFiles(Store.Dir,"*.damaged-*").Length==0,
                    "主布局被占用时不回滚旧数据，不误报损坏");
            }
            expect(Store.Load().Tiles[0].X==628,"占用解除后最新布局仍然可读");
            var good=File.ReadAllText(bak);
            File.WriteAllText(path,"{}");
            var restored=Store.Load();
            expect(restored.Tiles[0].X==314&&File.ReadAllText(bak)==good&&Store.Read(path).Tiles[0].Locked,
                "缺失格子列表的主配置视为损坏，恢复后立即存在两份有效配置");
            restored.Tiles[0].X=451;Store.Save(restored);
            expect(Store.Read(bak).Tiles[0].X==314&&Store.Read(path).Tiles[0].X==451&&
                Directory.GetFiles(Store.Dir,"*.damaged-*").Single().Length==path.Length+".damaged-".Length+18,
                "恢复后首次保存保留可用备份及损坏样本");
            File.Delete(path);
            expect(Store.Load().Tiles[0].X==314&&File.Exists(path)&&File.Exists(bak),
                "主文件缺失时从备份重建，保留备份");
            Store.Save(new Profile());
            expect(Store.Load().Tiles.Count==0,"明确保存零格布局时不自动添加格子");
            var tile=new Tile{Screen=null!,X=int.MaxValue,Y=int.MinValue,ReferenceWorkWidth=-1,ReferenceWorkHeight=int.MaxValue};
            new Profile{Tiles=new(){tile}}.Normalize();
            expect(tile.Screen==""&&tile.X==131072&&tile.Y==-131072&&tile.ReferenceWorkWidth==0&&tile.ReferenceWorkHeight==0,
                "异常显示器坐标在进入窗口定位前限制范围");
            string screens=Path.Combine(Store.Dir,"displays.json");
            var book=new ScreenLayoutBook{Enabled=false};
            book.Save(screens);book.Enabled=true;book.Save(screens);
            using(var locked=File.Open(screens,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){
                bool blocked=false;
                try{ScreenLayoutBook.Load(screens);}catch(IOException){blocked=true;}
                expect(blocked&&!ScreenLayoutBook.Read(screens+".bak").Enabled,
                    "多屏记录被占用时等待，不套用旧显示器组合");
            }
            expect(ScreenLayoutBook.Load(screens).Enabled,"解除占用后读取最新的多屏开关");
            File.WriteAllText(screens,"{}");
            var fallback=ScreenLayoutBook.Load(screens);
            fallback.Save(screens);
            expect(!fallback.Enabled&&!ScreenLayoutBook.Read(screens).Enabled&&!ScreenLayoutBook.Read(screens+".bak").Enabled,
                "缺少多屏记录字段时使用有效备份，明确的零条记录和关闭开关均保留");
            using var bar=new TaskbarController(true,new IconLease(),()=>{});
            bar.CheckSaving(expect);
            using var manager=new Manager(null,true);
            manager.CheckLayoutSaving(expect);
        }finally{Store.Dir=original;}
    }
    static void CheckQueue(string root,Action<bool,string> expect){
        var q=new FolderEvents();
        FileSystemEventArgs Change(string path)=>new(WatcherChangeTypes.Changed,root,path);
        FileSystemEventArgs Rename(string from,string to)=>new RenamedEventArgs(WatcherChangeTypes.Renamed,root,to,from);
        int posts=0;
        Parallel.For(0,10000,i=>{if(q.Enqueue(Change(i%2==0?"修改.txt":"修改.TXT")))Interlocked.Increment(ref posts);});
        var one=q.Take();
        expect(posts==1&&one.Events.Length==1&&!one.More&&!one.Rescan,"一万次同文件并发写入通知合并为一次调度和一次更新");
        q.Enqueue(Rename("旧名.txt","中间名.txt"));q.Enqueue(Rename("中间名.txt","新名.txt"));
        var chain=q.Take().Events.OfType<RenamedEventArgs>().ToArray();
        expect(chain.Length==2&&chain[0].OldName=="旧名.txt"&&chain[0].Name==chain[1].OldName&&chain[1].Name=="新名.txt",
            "合并文件通知时保留每一步改名和顺序");
        for(int i=0;i<10000;i++)q.Enqueue(Change(i+".txt"));
        q.Enqueue(Rename("a.txt","b.txt"));q.Enqueue(null);
        int count=0,rescans=0,disconnects=0,renames=0;
        bool bounded=true;
        while(true){
            var b=q.Take();
            count+=b.Events.Length;
            bounded&=b.Events.Length<=FolderEvents.Chunk;
            renames+=b.Events.OfType<RenamedEventArgs>().Count();
            if(b.Rescan)rescans++;
            if(b.Disconnected)disconnects++;
            if(!b.More)break;
        }
        expect(bounded&&count==FolderEvents.Limit+1&&renames==1&&rescans==1&&disconnects==1,
            "目录积压时按批让出界面线程，保留改名空间，溢出只补扫一次");
        q.Stop();
        expect(!q.Enqueue(Change("已暂停"))&&q.Take().Events.Length==0,"已停用监听器不再提交旧事件");
    }
    static async Task CheckWatcher(string root,Action<bool,string> expect){
        static async Task<bool> Until(Func<bool> condition){
            var sw=Stopwatch.StartNew();
            while(!condition()&&sw.ElapsedMilliseconds<5000)await Task.Delay(30);
            return condition();
        }
        var path=Path.Combine(root,"可移动目录");
        var names=new List<FileSystemEventArgs>();
        int rescans=0;
        var ui=Dispatcher.CurrentDispatcher;bool onUi=true;
        using var watch=new FolderWatch(path,ui,e=>{onUi&=ui.CheckAccess();names.Add(e);},()=>rescans++);
        watch.Connect(Platform.GetTickCount64());
        expect(await Until(()=>watch.Unavailable),"离线映射目录进入可恢复等待状态");
        Directory.CreateDirectory(path);
        watch.Connect(Platform.GetTickCount64()+31000);
        expect(await Until(()=>watch.Connected)&&!watch.Unavailable&&rescans==1,
            "目录重新可用后在后台重建监听并补扫");
        string before=Path.Combine(path,"a.txt"),after=Path.Combine(path,"b.txt");
        File.WriteAllText(before,"测试");
        File.Move(before,after);
        expect(await Until(()=>names.OfType<RenamedEventArgs>().Any(e=>e.OldFullPath==before&&e.FullPath==after))&&onUi,
            "真实临时目录监听新建和重命名，回到原界面线程处理");
        watch.Dispose();
        int seen=names.Count;
        File.AppendAllText(after,"结束");await Task.Delay(80);
        expect(names.Count==seen,"监听释放后迟到事件不会触碰已关闭的窗口");
    }
    static async Task CheckMapped(string root,Action<bool,string> expect){
        var dir=Directory.CreateDirectory(Path.Combine(root,"目录映射")).FullName;
        var names=new[]{"a.txt","b.url","c.txt","desktop.ini"};
        for(int i=0;i<names.Length;i++){
            var f=Path.Combine(dir,names[i]);
            File.WriteAllText(f,"test");
            File.SetLastWriteTimeUtc(f,new DateTime(2025,2,i+1,0,0,0,DateTimeKind.Utc));
        }
        using var manager=new Manager(null,true);
        var config=manager.Config=new Profile{AutoFold=false,FollowDesktopSize=false};
        var tile=config.NewGroup("只读枚举");
        tile.Folder=dir;tile.Folded=false;tile.Sort=0;
        tile.MappedOrder=new[]{"c.txt","b.url","a.txt"};
        var original=MappedContent.Capture(tile);
        Array.Reverse(tile.MappedOrder);
        expect(!original.Matches(tile)&&original.Read(default).Select(Path.GetFileName).SequenceEqual(names.Take(3).Reverse()),
            "映射目录后台读取使用独立的顺序副本，隐藏 desktop.ini");
        var visible=Files.Visible(dir);
        for(int sort=0;sort<=3;sort++){
            tile.Sort=sort;
            var snapshot=MappedContent.Capture(tile);
            var files=await Task.Run(()=>snapshot.Read(default));
            expect(files.SequenceEqual(TileWindow.DisplayOrder(visible,sort,tile.MappedOrder)),
                "映射目录后台排序与原有顺序一致 "+sort);
        }
        bool cancelled=false;
        try{original.Read(new CancellationToken(true));}catch(OperationCanceledException){cancelled=true;}
        expect(cancelled,"取消的目录扫描不再枚举文件");
        tile.Sort=0;
        var pane=new TileWindow(tile,config,manager);
        try{await pane.CheckMappedRefresh(expect);}
        finally{pane.Close();}
    }
    static void CheckView(Action<bool,string> expect){
        int attempts=0;
        int result=DesktopSnapshot.Stable(()=>++attempts<3?throw new InvalidOperationException():27);
        expect(result==27&&attempts==3,"排序中前两次读取不一致时仅接受第三次完整快照");
        attempts=0;
        try{DesktopSnapshot.Stable<int>(()=>{attempts++;throw new InvalidOperationException();});}
        catch(InvalidOperationException){}
        expect(attempts==3,"桌面持续不可用时停止单次读取，不无限阻塞");
#if QIGE_VIRTUAL
        expect(VirtualIcons.AcceptSnapshot(true,true,7,7,101,101)&&
            !VirtualIcons.AcceptSnapshot(true,false,7,7,101,101)&&!VirtualIcons.AcceptSnapshot(false,true,7,7,101,101)&&
            !VirtualIcons.AcceptSnapshot(true,true,7,8,101,101)&&!VirtualIcons.AcceptSnapshot(true,true,7,7,101,102)&&
            !VirtualIcons.AcceptSnapshot(true,true,7,7,0,0),
            "退出纯净模式、暂停重开、桌面视图替换后拒绝旧图标列表");
        expect(!VirtualIcons.Awaiting(0,0)&&VirtualIcons.Awaiting(1,0)&&VirtualIcons.Awaiting(27,26)&&
            !VirtualIcons.Awaiting(27,27),"确认前保留在用分组快照，避免模式连切中途撤销");
#endif
    }
}

internal sealed partial class TileWindow {
    internal async Task CheckMappedRefresh(Action<bool,string> expect){
        Cards.First().Mark(true);
        BeginFolderRead();
        var current=folderRequest;
        BeginFolderRead();
        expect(current!=null&&folderRequest==current&&folderAgain,
            "同目录刷新合并，读取中的连续事件只保留一次跟进");
        Tile.Sort=3;
        BeginFolderRead();
        expect(folderRequest!=null&&folderRequest!=current&&!folderAgain,
            "读取中修改排序取消原请求");
        for(int i=0;folderRequest!=null&&i<200;i++)await Task.Delay(20);
        expect(folderRequest==null&&Path.GetFileName(Cards.First().Path)=="c.txt"&&
            Path.GetFileName(Cards.Single(c=>c.Marked).Path)=="a.txt",
            "映射格子只应用最新排序，按完整文件路径保留选中项");
        foreach(var card in Cards)card.Mark(false);
        BeginFolderRead();
        Fold(true);
        ReleaseIdleCards();
        await Task.Delay(60);
        expect(folderRequest==null&&folderStale&&cardsDormant&&!Cards.Any()&&iconViews.Count==0,
            "扫描中折叠后可以释放卡片，迟到结果不重建隐藏控件");
        Fold(false);
        expect(!folderStale&&Cards.Count()==3,"映射格重新展开可读取最新内容");
        var old=Cards.First().Path;
        var renamed=Path.Combine(Tile.Folder,"改名.txt");
        BeginFolderRead();
        File.Move(old,renamed);
        ShowMappedRename(old,renamed);
        expect(folderRequest==null&&Cards.First().Path==renamed&&Cards.All(c=>c.Path!=old),
            "映射文件改名即时更新，取消改名前发出的目录读取");
        Cards.First().Mark(true);
        BeginFolderRead();
        for(int i=0;folderRequest!=null&&i<200;i++)await Task.Delay(20);
        expect(folderRequest==null&&Cards.Single(c=>c.Marked).Path==renamed&&Cards.Count()==3,
            "重新读取目录后仍选中改名后的原件");
    }
}

internal sealed partial class Manager {
    internal void CheckLayoutSaving(Action<bool,string> expect){
        Config=Profile.New();
        Config.Tiles[0].X=345;
        Store.Save(Config);
        using(var locked=File.Open(Store.Config,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){
            Config.Tiles[0].X=456;
            dirty=true;
            Flush();
            expect(SavePending&&save.IsEnabled&&dirty,"格子布局写入被占用时保留待保存状态并启动定时重试");
            Config.Tiles[0].X=567;
        }
        expect(Store.Read(Store.Config).Tiles[0].X==345,"格子保存失败后原配置仍可用");
        Flush();
        expect(!SavePending&&!save.IsEnabled&&!dirty&&Store.Read(Store.Config).Tiles[0].X==567&&
            Store.Read(Store.Config+".bak").Tiles[0].X==345&&save.Interval.TotalMilliseconds==260,
            "解除占用后保存最后一次调整，不写入中间位置，恢复普通保存间隔");
    }
}

internal sealed partial class TaskbarController {
    internal void CheckSaving(Action<bool,string> expect){
        string file=TaskbarOptions.FileName;
        Options.Enabled=false;dirty=true;Save();
        using(var locked=File.Open(file,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){
            Options.Enabled=true;dirty=true;Save();
            expect(saveRetry.Pending&&dirty&&Failed&&Status.Contains("重试")&&Options.Enabled,
                "任务栏配置被占用时保留内存设置并提示自动重试");
        }
        expect(!TaskbarOptions.Read(file).Enabled,"任务栏保存失败不损坏上次配置");
        Save();
        expect(!dirty&&!saveRetry.Pending&&TaskbarOptions.Read(file).Enabled,
            "解除占用后保存最新任务栏配置并清除待重试状态");
    }
}
#endif
