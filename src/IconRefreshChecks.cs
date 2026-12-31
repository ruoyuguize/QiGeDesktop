#if QIGE_CHECKS
namespace QiGe;

internal static partial class Files {
    internal static async Task CheckIconQueue(string dir,Action<bool,string> expect){
        var file=Path.Combine(dir,"图标请求.txt");
        File.WriteAllText(file,"fixture");
        var a=new Image();var b=new Image();
        Task<ImageSource?> required;
        // Prevent workers from dequeuing while testing a burst of UI events.
        // No waiting on a task or pumping of dispatcher messages under lock.
        lock(Pictures){
            int before=waiting.Count;
            FillIcon(a,file,null,35);FillIcon(a,file,null,35);
            FillIcon(b,file,null,35);
            var shared=(IconRequest)a.Tag;
            expect(b.Tag==shared&&shared.Views==2&&waiting.Count==before+1,
                "相同路径、尺寸与箭头共用一个读取任务，重复刷新不增加订阅");
            ReleaseIcon(a);
            expect(shared.Views==1&&!shared.Withdrawn&&shared.Waiting!=null,
                "两个格子同时显示一个文件时，收起一个格子仍为另一个读取图标");
            ReleaseIcon(b);
            expect(shared.Withdrawn&&shared.Waiting==null&&shared.Entry.Pending==null&&waiting.Count==before,
                "最后一个引用释放后撤销尚未开始的读取");
            for(int i=0;i<500;i++)FillIcon(a,Path.Combine(dir,"跳过"+i+".txt"),null,32);
            expect(working<=IconWorkers&&waiting.Count==before+1&&a.Tag is IconRequest {Views:1},
                "快速滚过 500 项只保留最后的等待读取，活动读取最多三个");
            ReleaseIcon(a);
            FillIcon(a,file,null,35);
            var invalid=(IconRequest)a.Tag;
            InvalidateIcon(file);
            FillIcon(a,file,null,35);
            expect(invalid.Entry.Invalid&&invalid.Withdrawn&&a.Tag!=invalid&&waiting.Count==before+1,
                "同名文件更新后丢弃旧读取，下次立即使用新缓存");
            required=IconAsync(file,35);
            ReleaseIcon(a);
            expect(waiting.Count==before+1&&!required.IsCompleted,
                "视口离开不会取消其他调用者明确要求的读取");
        }
        var bitmap=await required;
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        expect(bitmap!=null&&a.Source==null&&a.Tag==null&&b.Source==null&&b.Tag==null,
            "迟到图标不会写回已释放的控件");
        FillIcon(a,file,null,35);
        expect(a.Source==bitmap,"再次进入视口直接使用同尺寸缓存");
        FillIcon(a,file,null,47);
        FillIcon(a,file,null,35);
        await IconAsync(file,47);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        expect(a.Source==bitmap&&a.Tag is IconEntry {Pixels:35},
            "快速切换尺寸后旧结果不会覆盖当前图标");
        lock(Pictures){
            var cached=a.Tag as IconEntry;
            var unrelated=LookupIcon(Path.Combine(dir,"子目录","文件.txt"),35,false);
            InvalidateDirectory(dir);
            expect(cached is {Invalid:true}&&!unrelated.Invalid,
                "目录重连时失效同目录图标缓存，不改变其他目录或子目录");
        }
        ReleaseIcon(a);
    }
}

internal sealed partial class TileWindow {
    internal static async Task CheckCardRefresh(string work,Action<bool,string> expect){
        var dir=Directory.CreateDirectory(Path.Combine(work,"局部刷新")).FullName;
        await Files.CheckIconQueue(dir,expect);
        var files=Enumerable.Range(0,501).Select(i=>Path.Combine(dir,$"条目-{i:000}.txt")).ToArray();
        using var manager=new Manager(null,true);
        var config=manager.Config=new Profile{FollowDesktopSize=false,IconSize=34,AutoFold=false};
        var tile=config.NewGroup("刷新测试");
        tile.Folded=false;tile.Width=360;tile.Height=240;
        var pane=new TileWindow(tile,config,manager,staged:true);
        try{
            pane.CheckCardDiff(files,expect);
            await pane.CheckLargeViewport(files,expect);
        }finally{pane.Close();}
        await Task.Run(()=>CheckMappedPage(dir,files,expect));
    }

    static void CheckMappedPage(string dir,string[] files,Action<bool,string> expect){
        var rng=new Random(67);
        var paths=files.Concat(Enumerable.Range(0,400).SelectMany(i=>
            new[]{Path.Combine(dir,$"命名{i}.lnk"),Path.Combine(dir,$"命名{i}.url")}))
            .OrderBy(_=>rng.Next()).ToArray();
        var order=paths.Where((_,i)=>i%3==0).Select(p=>Path.GetFileName(p).ToUpperInvariant())
            .Concat(new[]{"条目-007.txt","条目-007.txt"}).ToArray();
        var entries=paths.Select(p=>(FileSystemInfo)new FileInfo(p)).ToArray();
        foreach(int mode in new[]{0,1,2,3}){
            var page=new MappedContent(dir,mode,order);
            bool equal=true;
            foreach(int n in new[]{0,1,499,500,501,502,1002,paths.Length}){
                var actual=page.OrderPage(entries.Take(n));
                var full=DisplayOrder(paths.Take(n),mode,order).Take(501);
                equal&=actual.SequenceEqual(full);
            }
            expect(equal,"大目录截取与完整稳定排序一致，含边界、同名和相等时间，排序 "+mode);
        }
        var unordered=new MappedContent(dir,0,null);
        int visited=0;
        var result=unordered.OrderPage(entries.Select(f=>{visited++;return f;}));
        expect(visited==501&&result.SequenceEqual(paths.Take(501)),
            "未指定手动顺序的映射目录读到第 501 项即停止");
        var newest=new MappedContent(dir,3,null);
        File.SetLastWriteTimeUtc(files.Last(),DateTime.UtcNow.AddDays(1));
        expect(newest.Read(default).First()==files.Last(),"实际目录中最后出现的最新文件可排到第一项");
    }

    void CheckCardDiff(string[] files,Action<bool,string> expect){
        RenderContents(files);
        var initial=Cards.ToArray();
        expect(initial.Length==500&&items.Children.Count==501&&notice!=null&&
            initial[0].Caption!=null&&initial[499].Caption==null&&
            System.Windows.Automation.AutomationProperties.GetName(initial[499])==Files.Title(files[499]),
            "500 项上限与提示独立，末页保留可访问名称但不预先排版");
        SelectOnly(initial[3]);RenderContents(files.ToArray());
        expect(initial.SequenceEqual(Cards)&&CardAt(3).Marked&&pivot==files[3]&&items.Children.Count==501,
            "相同清单保留全部控件、选择、锚点和唯一溢出提示");
        var list=files.Take(500).ToArray();
        list[50]=files[500];
        RenderContents(list);
        expect(CardCount==500&&items.Children.Count==500&&notice==null&&
            initial.Intersect(Cards).Count()==499&&CardAt(50).Path==files[500]&&CardAt(3).Marked,
            "单项替换只重建该文件并移除过期溢出提示");
        list[3]=list[3].ToUpperInvariant();
        RenderContents(list);
        var renamed=CardAt(3);
        expect(renamed!=initial[3]&&renamed.Marked&&renamed.Path==list[3]&&pivot==list[3],
            "仅大小写更改时刷新文件操作目标，保留选择与锚点");
        Array.Reverse(list);RenderContents(list);
        expect(CardAt(496)==renamed&&Cards.Select(c=>c.Path).SequenceEqual(list)&&renamed.Marked,
            "整页重排保持选择、控件身份和新顺序一致");
        RenderContents(list.Where(p=>p!=renamed.Path).ToArray());
        expect(pivot==null&&!SelectedPaths().Any(),"移除选中项后不再保留失效锚点");
        var name="::qige-check-"+Guid.NewGuid();
        try{
            Files.ShellNames[name]="旧名称";RenderContents(new[]{name});
            Files.ShellNames[name]="新名称";RenderContents(new[]{name});
            expect(CardAt(0).Caption?.Text=="新名称","系统项目路径不变时仍同步显示名称");
        }finally{Files.ShellNames.TryRemove(name,out _);}
        RenderContents(Array.Empty<string>(),"读取暂时失败");
        expect(CardCount==0&&notice?.Text=="读取暂时失败"&&items.Children.Count==1,
            "映射目录错误时移除过期卡片且只显示一条提示");
        RenderContents(files);
        expect(CardCount==500&&notice!=null&&items.Children[500]==notice&&notice.Text.Contains("500"),
            "映射目录恢复后清除错误提示，溢出提示始终位于末尾");
    }

    async Task CheckLargeViewport(string[] files,Action<bool,string> expect){
        // The staged HWND is transparent, does not activate or accept input.
        foreach(var file in files)File.WriteAllText(file,"");
        Show();Place();UpdateLayout();
        async Task Settle(){
            UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            UpdateLayout();
        }
        await Settle();
        var first=CardAt(0);var last=CardAt(499);
        double extent=scroll.ExtentHeight;
        var slot=LayoutInformation.GetLayoutSlot(last);
        expect(loadedIcons.Start==0&&loadedIcons.End>0&&loadedIcons.End<50&&last.Caption==null&&
            first.ActualHeight==last.ActualHeight&&first.ActualWidth==last.ActualWidth,
            "大格子首屏只读取可见行与缓冲行，未排版行仍可定位");
        scroll.ScrollToBottom();await Settle();
        expect(loadedIcons.End==500&&loadedIcons.Start>450&&first.Image.Tag==null&&first.Image.Source==null&&
            last.Caption?.Text==Files.Title(files[499])&&LayoutInformation.GetLayoutSlot(last)==slot&&
            scroll.ExtentHeight==extent,"滚到底部释放首屏位图，补齐末行文字，保持卡片和滚动范围稳定");
        var replacement=files.Take(500).ToArray();
        replacement[499]=files[500];
        RenderContents(replacement);await Settle();
        var current=CardAt(499);
        expect(current.Path==files[500]&&last.Image.Tag==null&&current.Caption!=null&&
            current.Image.Tag!=null&&loadedIcons.End==500,
            "视口坐标未变时替换末项也会重新加载并撤销旧任务");
        var previous=current.Image.Tag;
        Files.InvalidateIcon(current.Path);RenderContents(replacement);await Settle();
        expect(current==CardAt(499)&&current.Image.Tag!=null&&current.Image.Tag!=previous,
            "同路径内容失效后复用卡片并更新可见图标");
        Profile.IconSize=40;Profile.Opacity=30;
        StyleChanged();IconOptionsChanged();await Settle();
        expect(CardCount==500&&current==CardAt(499)&&folderRequest==null&&
            loadedIcons.End>0&&first.Image.Width==40,
            "设置图标尺寸时保留已有清单，不触发目录扫描");
        scroll.ScrollToVerticalOffset(scroll.ExtentHeight/2);await Settle();
        var middle=CardAt(loadedIcons.Start);
        expect(first.Image.Width==40&&middle.Image.Width==40&&middle.Caption?.Effect!=null&&
            middle.Caption.Effect==first.Caption?.Effect&&middle.Height==first.Height&&
            loadedIcons.Start>0&&loadedIcons.End<500,"大小与明暗改变后，新出现的行也使用相同尺寸与对比度");
        scroll.ScrollToTop();scroll.ScrollToBottom();scroll.ScrollToTop();await Settle();
        expect(loadedIcons.Start==0&&CardAt(0)==first&&current.Image.Tag==null&&
            first.Image.Tag!=null,"连续快速滚动以最终视口为准，不残留末页图标");
        Fold(true);ReleaseIdleCards();
        expect(cardsDormant&&CardCount==0&&first.Image.Tag==null&&first.Image.Source==null,
            "大格子长时间收起后释放视口和所有卡片");

        // Keep opacity zero and hit testing disabled. Exercise the production
        // timer with the pointer already outside, without generating input.
        Tile.Paths.AddRange(files.Take(3));
        Tile.Auto=true;Profile.CloseMs=150;Tile.Frosted=false;
        Staged=false;
        try{
            Fold(false);var reused=CardAt(0);
            expect(pending.IsEnabled&&!opening,"首次展开且指针在格外时启动自动收起计时");
            Fold(true);Fold(false);
            expect(pending.IsEnabled&&!opening&&CardAt(0)==reused,
                "快速再次展开复用卡片时无需等待下一次鼠标移出");
            Fold(true);Tile.Auto=false;Fold(false);
            expect(!pending.IsEnabled&&!Tile.Folded,"关闭自动收起的格子再次展开后保持打开");
            Fold(true);Tile.Auto=true;DragHint(true);
            expect(!Tile.Folded&&!pending.IsEnabled,"拖动经过格子展开时，悬停期间不启动收起计时");
            DragHint(false);
            expect(pending.IsEnabled&&!opening,"拖动离开后重新启动自动收起计时");
        }finally{Fold(true);Staged=true;}
    }
}
#endif
