using System.Windows.Automation;

namespace QiGe;
// Noninteractive tests, using only demo windows and a scratch folder. No system input.
internal static class Checks {
    internal static IEnumerable<T> Children<T>(DependencyObject root) where T:DependencyObject{
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){
            var element=VisualTreeHelper.GetChild(root,i);
            if(element is T match)yield return match;
            foreach(var child in Children<T>(element))yield return child;
        }
    }
    static async Task CommandDialogs(Window owner,string work,string output,Action<bool,string> expect){
        var prompt=RecycleBin.Confirmation(owner,new[]{@"D:\示例文件\计算器.lnk",@"D:\示例文件\画图.lnk"});
        prompt.ContentRendered+=(_,_)=>{
            SavePicture((FrameworkElement)prompt.Content,Path.Combine(output,"delete-prompt.png"));
            expect(Children<Button>(prompt).Single(b=>b.IsDefault).IsCancel,"Delete 确认默认取消");
            prompt.DialogResult=false;
        };
        expect(prompt.ShowDialog()==false,"取消 Delete 确认不会执行文件操作");
        string? link=null;
        var chooser=AppShortcuts.Picker(owner,app=>link=AppShortcuts.Create(app,work));
        chooser.ContentRendered+=async (_,_)=>{
            try{
                TextBox Field(string label)=>Children<TextBox>(chooser).Single(b=>AutomationProperties.GetName(b)==label);
                var field=Field("搜索应用名称");
                var name=Field("快捷方式名称");
                var create=Children<Button>(chooser).Single(b=>b.IsDefault);
                var list=Children<ListBox>(chooser).Single();
                field.Text="ChatGPT";
                for(int i=0;i<150&&list.ItemsSource==null&&chooser.IsVisible;i++)await Task.Delay(50);
                if(!chooser.IsVisible)return;
                expect(list.ItemsSource!=null,"新建应用快捷方式在后台读取本机应用列表");
                field.Text="";
                var apps=list.Items.OfType<AppShortcuts.AppEntry>().ToArray();
                var duplicate=apps.FirstOrDefault(a=>a.DuplicateName);
                if(duplicate!=null){
                    field.Text=duplicate.Name;
                    list.SelectedItem=duplicate;list.ScrollIntoView(duplicate);chooser.UpdateLayout();
                    expect(list.Items.Count>=2&&Children<TextBlock>(list).Any(t=>t.IsVisible&&t.Text==duplicate.Location),
                        "同名应用可在列表内看见不同目标");
                    SavePicture((FrameworkElement)chooser.Content,Path.Combine(output,"shortcut-duplicate.png"));
                    field.Text=duplicate.Location;
                    expect(list.Items.Contains(duplicate),"按显示路径查找不改动原始目标");
                    field.Text=duplicate.Target;
                    expect(list.Items.Contains(duplicate),"按应用标识或目标路径查找同名项");
                }
                field.Text=Guid.NewGuid().ToString("N");
                expect(list.Items.Count==0&&!create.IsEnabled&&!name.IsEnabled,"搜索无匹配时清空旧选择并禁用创建");
                field.Text="ChatGPT";
                var match=list.Items.OfType<AppShortcuts.AppEntry>().FirstOrDefault(a=>a.Name=="ChatGPT");
                if(match!=null){
                    list.SelectedItem=match;
                    expect(name.Text==match.Name&&name.IsEnabled&&create.IsEnabled,"选中应用后填充可编辑名称");
                    name.Text=".lnk";expect(!create.IsEnabled,"拒绝只有扩展名的快捷方式");
                    name.Text=new string('x',252);expect(!create.IsEnabled,"拒绝过长的快捷方式名称");
                    name.Text="ChatGPT 自定义";
                    chooser.UpdateLayout();
                    SavePicture((FrameworkElement)chooser.Content,Path.Combine(output,"shortcut-picker.png"));
                    Children<Button>(chooser).Single(b=>b.IsDefault).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
            }finally{if(chooser.IsVisible)chooser.DialogResult=false;}
        };
        if(chooser.ShowDialog()==true){
            var icon=link==null?null:await Files.IconAsync(link,60) as BitmapSource;
            expect(link==Path.Combine(work,"ChatGPT 自定义.lnk")&&File.Exists(link)&&icon!=null,
                "应用选择器试建 ChatGPT 快捷方式及读取图标");
            expect(link!=null&&MissingShortcut.Inspect(link)==null,"已安装的 ChatGPT 应用快捷方式不提示删除");
            if(icon!=null){
                var encoder=new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(icon));
                using var image=File.Create(Path.Combine(output,"app-icon.png"));
                encoder.Save(image);
            }
        }
    }
    static void FileChecks(Manager m,string work,Action<bool,string> expect){
        var a=m.Config.Tiles[0];var b=m.Config.Tiles[1];
        var folder=Path.Combine(work,"桌面样本");Directory.CreateDirectory(folder);
        string doc=Path.Combine(folder,"资料.bin"),link=Path.Combine(folder,"示例.lnk");
        string elsewhere=Path.Combine(work,"资料.bin");
        var data=new byte[65539];new Random(93).NextBytes(data);File.WriteAllBytes(doc,data);File.WriteAllText(elsewhere,"other");
        dynamic creator=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true)!)!;
        dynamic shortcut=creator.CreateShortcut(link);shortcut.TargetPath=doc;shortcut.Save();
        var linkBytes=File.ReadAllBytes(link);var originalTime=File.GetLastWriteTimeUtc(doc);
        void CheckMenu(string[] selection,string name){
            try{
                var timer=Stopwatch.StartNew();
                int verbs=ShellMenu.Build(selection,0,default);
                expect(verbs>0,$"{name}，{verbs} 条命令，构建耗时 {timer.ElapsedMilliseconds} ms");
            }
            catch(Exception ex){expect(false,$"{name} 0x{ex.HResult:X8} {ex.Message}");}
        }
        CheckMenu(new[]{doc},"单文件使用原生菜单");
        CheckMenu(new[]{link},"快捷方式本身使用原生菜单");
        CheckMenu(new[]{DesktopOrder.Computer},"此电脑使用虚拟项目原生菜单");
        CheckMenu(new[]{doc,link},"格内多项原生菜单覆盖同目录的文件和快捷方式");
        CheckMenu(new[]{doc,elsewhere},"格内多项原生菜单覆盖跨目录的同名文件");
        CheckMenu(new[]{doc},"再次打开文件原生菜单");
        CheckMenu(new[]{link},"再次打开快捷方式原生菜单");
        var entry=new AppShortcuts.AppEntry("示例链接",link);
        var copy=AppShortcuts.Create(entry,work);
        expect(File.ReadAllBytes(copy).SequenceEqual(linkBytes)&&
            (string)creator.CreateShortcut(copy).TargetPath==doc,"新建快捷方式保留原始目标与参数");
        bool rejected=false;
        try{AppShortcuts.Create(entry,work);}catch(IOException){rejected=true;}
        expect(rejected&&File.ReadAllBytes(copy).SequenceEqual(linkBytes),"同名快捷方式拒绝覆盖");
        var names=AppShortcuts.DisplayList(new[]{new AppShortcuts.AppEntry("Demo","b"),new("demo","a"),new("Other","c")});
        expect(names.Count(a=>a.DuplicateName)==2&&names.Single(a=>!a.DuplicateName).Name=="Other",
            "同名应用忽略大小写区分，单独的应用保留单行");
        var safe=AppShortcuts.Create(entry with{Name="  CON.lnk "},work);
        var nested=AppShortcuts.Create(entry with{Name=@"..\a/b:1"},work);
        expect(Path.GetFileName(safe)=="_CON.lnk"&&Path.GetDirectoryName(nested)==work&&
            File.ReadAllBytes(nested).SequenceEqual(linkBytes),"快捷方式保留名和路径分隔符不会写到指定目录外");
        bool Rejects(string name,string target){
            try{AppShortcuts.Create(new(name,target),work);return false;}catch(IOException){return true;}
        }
        expect(Rejects(" ... ",link)&&Rejects(new string('A',256),link)&&Rejects("无效目标","")&&
            Rejects("不存在",Path.Combine(work,"missing.lnk")),"无效名称、目标或已移除的应用链接无法创建");
        var pair=new[]{link,copy};
        var stamps=pair.Select(RecycleBin.Identify).ToArray();
        expect(RecycleBin.Matches(pair,stamps)&&!RecycleBin.Matches(new[]{copy,link},stamps)&&
            RecycleBin.Identify(folder)!=stamps[0],"Delete 区分同内容的链接副本与文件夹");
        var swapPath=Path.Combine(work,"替换测试.txt");
        File.WriteAllText(swapPath,"original");
        var beforeSwap=new[]{RecycleBin.Identify(swapPath)};
        File.Move(swapPath,swapPath+".old");File.WriteAllText(swapPath,"original");
        expect(!RecycleBin.Matches(new[]{swapPath},beforeSwap),"确认期间同名同内容文件被替换时拒绝继续删除");
        var beforeEdit=new[]{RecycleBin.Identify(swapPath)};
        File.AppendAllText(swapPath," edited");
        expect(!RecycleBin.Matches(new[]{swapPath},beforeEdit),"确认期间文件内容修改后需重新选择");
        expect(RecycleBin.Check(new[]{link,copy})==null&&RecycleBin.Check(new[]{link,DesktopOrder.Computer})!=null&&
            RecycleBin.Check(new[]{Path.GetPathRoot(doc)!})!=null,"Delete 允许普通快捷方式，拒绝系统图标混选和磁盘根目录");
        var refs=Profile.New();var paths=refs.Tiles[0].Paths;
        paths.AddRange(new[]{doc,link,elsewhere});
        var swap=link+"~RF8dfe28.TMP";
        expect(!refs.RenameReference(link,swap)&&paths[1]==link,"快捷方式写入临时副本时保留原路径和顺序");
        paths[1]=swap;
        expect(refs.RepairShortcutReferences()&&paths[1]==link&&!refs.RepairShortcutReferences(),
            "旧布局中的失效替换副本仅修正一次");
        expect(refs.RenameReference(link,link+".new")&&paths[1]==link+".new"&&paths[2]==elsewhere,
            "实际重命名保留格内顺序");
        paths[1]=swap;refs.Excluded.Add(link);
        expect(!refs.RepairShortcutReferences()&&paths[1]==swap,"用户主动排除的快捷方式不重新分组");
        refs.Excluded.Clear();
        File.WriteAllText(swap,"kept");
        expect(!refs.RepairShortcutReferences()&&paths[1]==swap&&File.ReadAllText(swap)=="kept"&&
               Profile.ReplacementSource(link+"~RFabcdef0.TMP")==null&&Profile.ReplacementSource(doc+"~RFabcdef.TMP")==null,
               "忽略仍存在的临时项、相似名称和非快捷方式");
        File.Move(swap,Path.Combine(work,"保留的临时示例.tmp"));
        var input=new DataObject(DataFormats.FileDrop,new[]{doc,link,doc,elsewhere});
        expect(TileFiles.Effect(input,DragDropEffects.Copy|DragDropEffects.Move|DragDropEffects.Link,a)==DragDropEffects.Link&&
               TileFiles.Effect(input,DragDropEffects.All,a)==DragDropEffects.Copy&&
               TileFiles.Effect(input,DragDropEffects.Move,a)==DragDropEffects.None&&
               TileFiles.Effect(input,DragDropEffects.All,new Tile{Folder=folder})==DragDropEffects.None,"拖入只接受路径引用，拒绝移动及写入映射格");
        var dropped=m.DropItems(a,input,DragDropEffects.All,out var error);
        expect(dropped==DragDropEffects.Copy&&error==""&&a.Paths.Count==3&&m.Paths(a,out _).Length==3,"多选拖入按路径去重，同名不同目录可共存");
        expect(!Directory.Exists(TileFiles.LegacyRoot)&&Directory.GetFileSystemEntries(folder).Length==2,"不创建实体收纳目录，无额外副本");
        var single=new DataObject(DataFormats.FileDrop,new[]{doc});
        expect(m.DropItems(b,single,DragDropEffects.Move,out _)==DragDropEffects.None&&b.Paths.Count==0,"禁止外部源删除原件");
        expect(m.LinkItems(a,new[]{doc},out _)==0&&m.DropItems(b,single,DragDropEffects.Link,out _)==DragDropEffects.Link&&!a.Paths.Contains(doc)&&b.Paths.Single()==doc,"重复和跨格拖放仅更改分组");
        expect(File.ReadAllBytes(doc).SequenceEqual(data)&&File.GetLastWriteTimeUtc(doc)==originalTime&&File.GetAttributes(doc).HasFlag(FileAttributes.Hidden)==false,"文件路径、大小、内容、修改时间与可见属性不变");
        expect(File.ReadAllBytes(link).SequenceEqual(linkBytes)&&(string)creator.CreateShortcut(link).TargetPath==doc,"快捷方式和目标路径保留");
        m.RemovePath(b,doc);m.Config.Classify(new[]{doc});
        expect(!b.Paths.Contains(doc)&&!a.Paths.Contains(doc)&&File.Exists(doc),"拖回桌面解除分组，不会被自动收回");
        expect(m.LinkItems(b,new[]{link,Path.Combine(work,"missing.tmp")},out error)==1&&error.Length>0&&b.Paths.Single()==link,"混合拖入跳过失效路径");
        using(var locked=new FileStream(doc,FileMode.Open,FileAccess.Read,FileShare.None))
            expect(m.LinkItems(a,new[]{doc},out _)==1,"只记录路径，不写入被占用的文件");
        Store.Save(m.Config);
        var read=Store.Load();expect(read.Tiles[1].Paths.Single()==link,"布局重载保留虚拟分组");
        var legacy=Path.Combine(TileFiles.LegacyRoot,a.Id);
        Directory.CreateDirectory(legacy);var v2=Path.Combine(legacy,"旧文件.txt");File.WriteAllText(v2,"untouched");
        expect(TileFiles.AdoptLegacy(read)&&read.Tiles[0].Paths.Contains(v2)&&File.ReadAllText(v2)=="untouched","0.2 原件就地关联，不迁移和删除");
        read.RemoveRef(read.Tiles[0],v2);
        expect(!TileFiles.AdoptLegacy(read)&&!read.Tiles[0].Paths.Contains(v2)&&File.Exists(v2),"移出旧版文件后不重复关联");
        m.Config=Profile.New();
    }
    static bool CenteredHeader(TileWindow window){
        var frame=(Grid)((Border)window.Content).Child;
        var labels=Children<TextBlock>(frame.Children[0]).Where(t=>t.IsVisible).ToArray();
        var title=labels.FirstOrDefault(t=>t.Text==window.Tile.Title);
        return title!=null&&!labels.Any(t=>int.TryParse(t.Text,out _))&&
            Math.Abs(title.TranslatePoint(new(title.ActualWidth/2,0),window).X-window.ActualWidth/2)<1.5;
    }
    static void DragResize(Thumb handle,Point start,double dx,double dy){
        handle.RaiseEvent(new DragStartedEventArgs(start.X,start.Y){RoutedEvent=Thumb.DragStartedEvent});
        handle.RaiseEvent(new DragDeltaEventArgs(dx,dy){RoutedEvent=Thumb.DragDeltaEvent});
        handle.RaiseEvent(new DragCompletedEventArgs(dx,dy,false){RoutedEvent=Thumb.DragCompletedEvent});
    }
    static void ResizeChecks(TileWindow window,Thumb handle,string work,Action<bool,string> expect){
        var tile=window.Tile;
        // Keep both deltas nonzero to catch unwanted motion on the other axis.
        foreach(var (h,v,side) in new[]{
            (-1,0,"左"),(1,0,"右"),(0,-1,"上"),(0,1,"下"),
            (-1,-1,"左上"),(1,-1,"右上"),(-1,1,"左下"),(1,1,"右下")}){
            double inset=h*v==0?2:window.Profile.RadiusOf(tile)*(1-1/Math.Sqrt(2))+2;
            double Coord(int direction,double length)=>direction<0?inset:direction>0?length-inset:length/2;
            var point=new Point(Coord(h,window.ActualWidth),Coord(v,window.ActualHeight));
            bool hit=window.InputHitTest(point) is Visual target&&(target==handle||handle.IsAncestorOf(target));
            var expected=(tile.X+(h<0?12:0),tile.Y+(v<0?8:0),tile.Width-Math.Abs(h)*12,tile.Height-Math.Abs(v)*8);
            DragResize(handle,window.TranslatePoint(point,handle),h==1?-12:12,v==1?-8:8);
            window.UpdateLayout();
            expect(hit&&expected==(tile.X,tile.Y,tile.Width,tile.Height)&&!window.IsBusy,
                $"从{side}侧缩放命中手柄，固定对边并保存新位置和大小");
        }
        var file=Path.Combine(work,"缩放布局.json");
        Store.Save(window.Profile,file);
        var saved=Store.Read(file).Tiles.Single(t=>t.Id==tile.Id);
        expect((saved.Screen,saved.X,saved.Y,saved.Width,saved.Height)==(tile.Screen,tile.X,tile.Y,tile.Width,tile.Height),
            "缩放后的显示器、位置和尺寸写入布局并可重载");
        var area=new System.Drawing.Rectangle(-1920,-200,1920,1080);
        var start=new System.Drawing.Rectangle(-1600,-100,600,450);
        var small=TileWindow.ResizeBounds(start,area,1.5,-1,-1,1200,700);
        var large=TileWindow.ResizeBounds(start,area,1.5,1,1,2500,1500);
        expect(small.Width==309&&small.Height==195&&small.Right==start.Right&&small.Bottom==start.Bottom,
            "150% 缩放时左上角内拖至最小 206 × 130 DIP，右下角不动");
        expect(large.Location==start.Location&&large.Right==area.Right&&large.Bottom==area.Bottom,
            "负坐标副屏右下角外拖不超过工作区");
    }
    static void LockChecks(TileWindow window,Manager manager,string work,string output,Action<bool,string> expect){
        static Button? LockButton(TileWindow w)=>Children<Button>(w).SingleOrDefault(b=>AutomationProperties.GetAutomationId(b)=="TileLock");
        var frame=(Grid)((Border)window.Content).Child;
        var header=frame.Children[0];
        var resize=frame.Children.OfType<Thumb>().Single();
        var tile=window.Tile;
        var button=LockButton(window);
        expect(button is {IsVisible:true,IsEnabled:true}&&AutomationProperties.GetName(button)=="锁定名称、位置和大小"&&
               button.TranslatePoint(new(button.ActualWidth,0),window).X<window.ActualWidth/2&&!tile.Locked&&resize.IsVisible,
               "标题栏左侧显示可点击的开锁按钮");
        if(button==null)return;
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));window.UpdateLayout();
        expect(tile.Locked&&AutomationProperties.GetName(button)=="解锁名称、位置和大小"&&!resize.IsVisible&&CenteredHeader(window),
               "点击锁定后隐藏缩放手柄，标题居中且无数字");
        SavePicture((Border)window.Content,Path.Combine(output,"locked-tile.png"));
        window.CheckSelection(expect);
        SavePicture((Border)window.Content,Path.Combine(output,"selected-tile.png"));
        window.ClearIcons();
        var original=tile.Title;
        window.BeginEdit();manager.Rename(tile,"不可改名");
        expect(tile.Title==original&&Children<TextBox>(window).All(x=>!x.IsVisible),"锁定后无法从标题或管理器改名");
        var bounds=(tile.X,tile.Y,tile.Width,tile.Height,window.Width,window.Height);
        header.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){
            RoutedEvent=UIElement.MouseLeftButtonDownEvent});
        expect(!window.IsBusy&&!header.IsMouseCaptureWithin&&!tile.Folded,"锁定后按下标题栏不会启动拖动");
        if(header.IsMouseCaptured)header.ReleaseMouseCapture();
        DragResize(resize,new Point(2,window.ActualHeight/2),35,20);
        expect(bounds==(tile.X,tile.Y,tile.Width,tile.Height,window.Width,window.Height),"锁定后忽略缩放事件，位置与尺寸不变");
        var drop=new DataObject(DataFormats.FileDrop,new[]{tile.Paths[0]});
        expect(window.AllowDrop&&TileFiles.Effect(drop,DragDropEffects.Link,tile)==DragDropEffects.Link,"锁定格子仍允许拖入文件引用");
        var file=Path.Combine(work,"锁定布局.json");
        Store.Save(window.Profile,file);
        var loaded=Store.Read(file);
        var restored=new TileWindow(loaded.Tiles.Single(t=>t.Id==tile.Id),loaded,manager);
        try{
            restored.Show();restored.Place();restored.UpdateLayout();
            var control=LockButton(restored);
            var handle=((Grid)((Border)restored.Content).Child).Children.OfType<Thumb>().Single();
            expect(restored.Tile.Locked&&!handle.IsVisible&&control is {IsVisible:true}&&AutomationProperties.GetName(control)=="解锁名称、位置和大小",
                   "保存布局并重建格子后保留锁定状态");
            restored.Fold(true);restored.UpdateLayout();
            expect(control is {IsVisible:true}&&CenteredHeader(restored),"收起后锁按钮仍可见，标题居中且无数字");
            control?.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            restored.UpdateLayout();
            expect(!restored.Tile.Locked&&!handle.IsVisible,"收起状态解锁不会显示缩放手柄");
            restored.Fold(false);restored.UpdateLayout();
            expect(!restored.Tile.Locked&&handle.IsVisible,"收起时可点击解锁，展开后恢复缩放");
            ResizeChecks(restored,handle,work,expect);
        }finally{restored.Close();}
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));window.UpdateLayout();
    }
    static async Task ScrollChecks(Manager manager,string work,string output,Action<bool,string> expect){
        var dir=Directory.CreateDirectory(Path.Combine(work,"滚动示例")).FullName;
        var demo=new Profile{FollowDesktopSize=false,IconSize=44};
        var tile=demo.NewGroup("项目资料");
        tile.Width=336;tile.Height=225;tile.Auto=false;tile.ColorHex="#193952";
        foreach(var name in new[]{"设计稿","方案.pdf","清单.xlsx","说明.txt","素材库","周报.docx","演示.pptx","图纸.pdf",
                                  "参考图","分工.xlsx","笔记.txt","计划.docx","归档","简报.pdf","预算.xlsx","需求.txt"}){
            var path=Path.Combine(dir,name);
            if(Path.HasExtension(name))File.WriteAllText(path,"");else Directory.CreateDirectory(path);
            tile.Paths.Add(path);
        }
        var window=new TileWindow(tile,demo,manager);
        try{
            window.Show();window.Place();
            await Task.WhenAny(Task.WhenAll(tile.Paths.Select(path=>Files.IconAsync(path))),Task.Delay(1500));
            await Dispatcher.Yield(DispatcherPriority.Background);
            var viewer=Children<ScrollViewer>(window).Single(v=>v.Content is WrapPanel);
            var bar=Children<ScrollBar>(viewer).FirstOrDefault(b=>b.Orientation==Orientation.Vertical&&b.IsVisible);
            expect(CenteredHeader(window),"溢出时格子标题居中，左侧不显示数量");
            expect(viewer.ScrollableHeight>0&&bar is {IsEnabled:true,ActualWidth:12},$"内容超出高度后显示窄竖向滚动条，实际宽度 {bar?.ActualWidth}，可用 {bar?.IsEnabled}");
            if(bar==null)return;
            var rail=Children<Grid>(bar).FirstOrDefault(g=>g.Name=="Rail");
            var thumb=Children<Thumb>(bar).FirstOrDefault(t=>t.IsVisible);
            var grip=thumb==null?null:Children<Border>(thumb).FirstOrDefault(b=>b.Name=="Grip");
            expect(rail!=null&&(rail.Background==null||rail.Background is SolidColorBrush { Color.A:0 }),"滚动轨道透明");
            expect(thumb is {IsHitTestVisible:true}&&grip is {IsVisible:true,ActualWidth:>0 and <=8,ActualHeight:>0}&&
                   grip.CornerRadius.TopLeft>0&&grip.ActualWidth<thumb.ActualWidth,"可拖动区域宽于可见圆角滑块");
            if(grip==null||thumb==null)return;
            var center=thumb.TranslatePoint(new Point(thumb.ActualWidth/2,thumb.ActualHeight/2),window);
            expect(window.InputHitTest(center) is Visual hit&&(hit==thumb||thumb.IsAncestorOf(hit)),
                "右侧缩放区域不会截获滚动条滑块中心的拖动");
            bool Contrast(bool light){
                if(grip.Background is not SolidColorBrush brush)return false;
                var alpha=brush.Color.A/255d*brush.Opacity*grip.Opacity*thumb.Opacity*bar.Opacity;
                return alpha>0&&(alpha<1||bar.IsMouseOver)&&(brush.Color.R+brush.Color.G+brush.Color.B>382)==light;
            }
            expect(Contrast(true),"深色格子的滑块为半透明浅色");
            SavePicture((Border)window.Content,Path.Combine(output,"overflow-tile.png"));
            LockChecks(window,manager,work,output,expect);
            double ThumbY()=>thumb.TranslatePoint(new Point(),bar).Y;
            double start=ThumbY();
            var track=Children<Track>(bar).Single();
            bool Page(RepeatButton? button){
                if(button?.Command is not RoutedCommand cmd||button.CommandTarget==null||!cmd.CanExecute(null,button.CommandTarget))return false;
                cmd.Execute(null,button.CommandTarget);return true;
            }
            var down=Page(track.IncreaseRepeatButton);await Dispatcher.Yield(DispatcherPriority.Background);
            expect(down&&viewer.VerticalOffset>0&&ThumbY()>start,"透明轨道下半部分执行向下翻页");
            var up=Page(track.DecreaseRepeatButton);await Dispatcher.Yield(DispatcherPriority.Background);
            expect(up&&viewer.VerticalOffset<1,"透明轨道上半部分执行向上翻页");
            thumb.RaiseEvent(new DragStartedEventArgs(0,0){RoutedEvent=Thumb.DragStartedEvent});
            thumb.RaiseEvent(new DragDeltaEventArgs(0,15){RoutedEvent=Thumb.DragDeltaEvent});
            thumb.RaiseEvent(new DragCompletedEventArgs(0,15,false){RoutedEvent=Thumb.DragCompletedEvent});
            await Dispatcher.Yield(DispatcherPriority.Background);
            expect(viewer.VerticalOffset>0&&ThumbY()>start,"通过滑块的拖动事件滚动内容");
            viewer.ScrollToBottom();await Dispatcher.Yield(DispatcherPriority.Background);
            expect(Math.Abs(viewer.VerticalOffset-viewer.ScrollableHeight)<1&&ThumbY()>start+1,"滚到底部时滑块同步下移");
            viewer.ScrollToTop();await Dispatcher.Yield(DispatcherPriority.Background);
            expect(viewer.VerticalOffset<1&&Math.Abs(ThumbY()-start)<1,"滚到顶部时滑块回到原位");
            tile.ColorHex="#EFF5FA";window.StyleChanged();await Dispatcher.Yield(DispatcherPriority.Background);
            expect(Contrast(false),"切换浅色格子后滑块变为半透明深色");
            window.Fold(true);window.UpdateLayout();
            expect(!bar.IsVisible&&!viewer.IsVisible&&CenteredHeader(window)&&Math.Abs(window.ActualHeight-TileWindow.Bar)<1,
                   "收起后仅显示居中无计数标题栏，滚动条不占位");
        }finally{window.Close();}
    }
    static async Task SettingsChecks(Settings window,Manager manager,string output,Action<bool,string> expect){
        var size=window.RenderSize;
        var profile=manager.Config;
        var initial=(profile.OpenMs,profile.CloseMs,profile.HotKey,profile.Tiles[0].Title);
        profile.OpenMs=275;profile.CloseMs=1250;profile.HotKey="Z";
        profile.Tiles[0].Title=new string('测',52);
        Store.Save(profile);
        manager.Config=Store.Load();
        window.Width=window.MinWidth;window.Height=window.MinHeight;
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        for(int page=0;page<=Settings.AudioPage;page++){
            window.Go(page,page==Settings.StylePage?manager.Config.Tiles[0]:null);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var content=(FrameworkElement)window.Content;
            SavePicture(content,Path.Combine(output,"compact-"+page+".png"));
            bool Fits(FrameworkElement item){
                double left=item.TranslatePoint(new Point(),content).X;
                return item.ActualWidth>0&&left>=-1&&left+item.ActualWidth<=content.ActualWidth+1;
            }
            expect(Children<Control>(content).Where(c=>c.IsVisible&&c is Button or ComboBox or CheckBox or Slider)
                .All(Fits),"最小宽度下操作控件未超出窗口，页面 "+page);
            if(page==0||page==1||page==2)
                expect(!Children<TextBlock>(content).Any(t=>t.Text.Contains("桌面上的重复图标")||t.Text.Contains("开启去重")),
                    "设置中无重复图标开关，页面 "+page);
            if(page==1)
                expect(!Children<ComboBox>(content).Any(c=>AutomationProperties.GetName(c)=="桌面图标自动排序")&&
#if QIGE_VIRTUAL
                    Children<TextBlock>(content).Any(t=>t.Text=="虚拟收纳")&&
                    !Children<TextBlock>(content).Any(t=>t.Text=="桌面收纳目录"),"虚拟版保留原生桌面，只显示引用说明和状态入口");
#else
                    Children<TextBlock>(content).Any(t=>t.Text=="桌面收纳目录"),"保留 Windows 原生桌面，只设置格内选项和收纳目录");
#endif
            if(page==Settings.StylePage){
                var colors=Children<Button>(content).Where(c=>ToneNames.Contains(AutomationProperties.GetName(c))).ToArray();
                expect(colors.Length==Tones.Length&&colors.All(c=>Math.Abs(c.ActualHeight-c.ActualWidth)<1.1&&c.ActualWidth>=28),
                    "最小宽度下预设色块均为正方形");
            }
            if(page==Settings.TaskbarPage)TaskbarChecks.SettingsPage(window,manager,output,expect);
            if(page==Settings.AudioPage){
                var selectors=Children<ComboBox>(content).ToArray();
                expect(selectors.Length==6&&selectors.All(c=>c.SelectedIndex>=0&&c.ActualWidth>=140),
                    "音频页默认三组，播放和录音选择框在小窗口可用");
                var buttons=Children<Button>(content).ToArray();
                expect(buttons.Count(b=>AutomationProperties.GetName(b)?.StartsWith("切换到")==true&&!b.IsEnabled)==3,
                    "预览模式下不允许切换系统音频");
                expect(buttons.Count(b=>AutomationProperties.GetName(b)?.StartsWith("删除方案 · ")==true)==3,
                    "每个音频方案提供删除操作");
                var original=manager.Audio.Options;
                buttons.Single(b=>AutomationProperties.GetName(b)=="添加方案").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                expect(manager.Audio.Options.Presets.Length==4&&Children<ComboBox>(content).Count()==8,
                    "音频页底部添加按钮创建空白组");
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                window.UpdateLayout();
                var viewport=Children<ScrollViewer>(window).First(v=>v.Content is StackPanel stack&&
                    Children<Button>(stack).Any(b=>AutomationProperties.GetName(b)=="添加方案"));
                expect(viewport.VerticalOffset>0&&viewport.ScrollableHeight-viewport.VerticalOffset<2,
                    "新增后滚动到底部显示新音频方案");
                SavePicture(content,Path.Combine(output,"audio-add.png"));
                var editor=window.AudioEditor(3);
                try{
                    editor.Show();
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    var saveKey=Children<Button>(editor).Single(b=>b.Content as string=="保存");
                    var picker=Children<ComboBox>(editor).Single();
                    picker.SelectedItem="F8";
                    var ctrl=Children<Button>(editor).Single(b=>b.Content as string=="Ctrl");
                    ctrl.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    editor.UpdateLayout();
                    SavePicture((FrameworkElement)editor.Content,Path.Combine(output,"audio-keys.png"));
                    expect(saveKey.IsEnabled,"手动选择自定义快捷键可保存");
                    var alt=Children<Button>(editor).Single(b=>b.Content as string=="Alt");
                    alt.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    picker.SelectedItem="←";
                    expect(!saveKey.IsEnabled,"与其他方案冲突时禁止保存");
                    picker.SelectedItem="Z";
                    expect(!saveKey.IsEnabled,"与临时隐藏格子的快捷键冲突时禁止保存");
                    picker.SelectedItem="F8";
                    saveKey.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    expect(manager.Audio.Options.Presets.Last().Key=="Ctrl+Alt+F8"&&manager.Audio.Recording==null,
                        "快捷键编辑保存后结束按键录入");
                }finally{if(editor.IsVisible)editor.Close();manager.Audio.Configure(original);window.RefreshAudio();}
            }
            if(page!=2)continue;
            var fields=Children<ComboBox>(content).ToDictionary(AutomationProperties.GetName);
            var close=fields["收起延时"];var open=fields["悬停展开"];
            expect((string)close.SelectedItem=="1250 毫秒"&&(string)open.SelectedItem=="275 毫秒"&&
                (string)fields["临时隐藏全部格子"].SelectedItem=="Ctrl + Alt + Z","非预设延时与快捷键准确显示");
            expect(fields.Values.All(c=>c.ActualWidth==close.ActualWidth&&c.ActualHeight>=35),"交互选项尺寸对齐");
            close.IsDropDownOpen=true;await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var row=close.ItemContainerGenerator.ContainerFromIndex(close.SelectedIndex) as ComboBoxItem;
            expect(row is {IsVisible:true,ActualWidth:>90},"弹出列表能显示当前延时");
            close.IsDropDownOpen=false;
            close.SelectedItem="500 毫秒";open.SelectedItem="立即";
            expect(manager.Config.OpenMs==0&&manager.Config.CloseMs==500,"切换延时预设后对应配置生效");
        }
        manager.Config=profile;
        (profile.OpenMs,profile.CloseMs,profile.HotKey,profile.Tiles[0].Title)=initial;
        window.Width=size.Width;window.Height=size.Height;
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
    }
    static async Task EdgeChecks(TileWindow window,string output,Action<bool,string> expect){
        var shell=(Border)window.Content;
        var tile=window.Tile;
        tile.Frosted=true;tile.Opacity=26;tile.ColorHex="#192F49";
        foreach(int radius in new[]{0,5,12,32}){
            tile.Radius=radius;
            foreach(bool folded in new[]{false,true}){
                window.Fold(folded);window.StyleChanged();
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Native.GetWindowRect(window.Hwnd,out var r);
                var glass=window.BackdropHwnd;
                bool aligned=glass!=0&&Native.IsWindowVisible(glass)&&Native.GetWindowRect(glass,out var b)&&
                    r.L==b.L&&r.T==b.T&&r.R==b.R&&r.B==b.B;
                expect((SystemParameters.HighContrast?glass==0:aligned)&&
                    shell.Clip is RectangleGeometry g&&g.RadiusX==Math.Min(radius,shell.ActualHeight/2),
                    $"背景与窗格的位置及尺寸同步，半径 {radius}，{(folded?"收起":"展开")}");
                SavePicture(shell,Path.Combine(output,$"edge-{radius}-{folded}.png"));
            }
        }
        expect(Glass.Edge(true,26) is SolidColorBrush edge&&edge.Color.A<=20&&
            Glass.Edge(true,100) is SolidColorBrush opaque&&opaque.Color.A<=40,"毛玻璃软描边随透明度变淡");
        var active=window.BackdropHwnd;
        tile.Opacity=0;window.StyleChanged();
        expect(window.BackdropHwnd==0&&!Native.IsWindow(active),"全透明后销毁背景窗口");
        tile.Opacity=26;window.StyleChanged();window.Hide();
        expect(window.BackdropHwnd==0,"隐藏格子时同步清除背景");
        window.Show();await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        expect(SystemParameters.HighContrast||window.BackdropHwnd!=0,"重新显示格子时恢复模糊");
        tile.Frosted=false;window.StyleChanged();
        expect(window.BackdropHwnd==0,"关闭毛玻璃后清除背景窗口");
    }
    static void GridChecks(Action<bool,string> expect){
        var m=DesktopMetrics.FromShell(48,120,93,122,4);
        expect(m.Pixels==60&&m.StepX==93&&m.StepY==122&&
            DesktopMetrics.FromShell(48,96,75,98,4).Pixels==48&&
            DesktopMetrics.FromShell(48,144,112,146,4).Pixels==72,"100% / 125% / 150% 的图标只缩放一次，网格间距保持物理像素");
        var area=new System.Drawing.Rectangle(-1920,-120,1920,1080);
        var samples=new[]{new DesktopGlyph("a","a",-1718,126),new DesktopGlyph("b","b",-1625,248)};
        var empty=Array.Empty<System.Drawing.Rectangle>();
        var grid=new DesktopGrid(m,area,samples,empty);
        var at=new System.Drawing.Point(-1904,-118);
        expect(grid.Slot(new(-1870,-90))==at,"按副屏负坐标和原生网格相位吸附，左上角没有样本也能还原首格");
        grid.Reserve(at);
        expect(grid.Slot(new(-1870,-90))==new System.Drawing.Point(-1811,-118),"落点被占用时选最近空位");
        expect(grid.Slot(new(-1,957)) is {} p&&p.X+60<=area.Right&&p.Y+60+m.LabelHeight<=area.Bottom&&
            (p.X-at.X)%93==0&&(p.Y-at.Y)%122==0,"屏幕边缘的图标和文字留在工作区，保持网格对齐");
        var blocked=new DesktopGrid(m,area,samples,new[]{new System.Drawing.Rectangle(-1920,-120,180,110)});
        expect(blocked.Slot(new(-1874,-88))==new System.Drawing.Point(-1904,4),"吸附避开已显示的格子");
        var free=new DesktopGrid(m with{Snap=false},area,samples,empty);
        expect(free.Slot(new(-1732,-37))==new System.Drawing.Point(-1762,-67),"关闭网格对齐时保留自由落点");
        var packed=new DesktopGrid(m with{Auto=true},area,samples,empty);
        packed.Reserve(at);
        expect(packed.Slot(new(-700,450))==new System.Drawing.Point(-1904,4),"自动排列开启时按列补位");
        var full=new DesktopGrid(m,new(0,0,93,122),Array.Empty<DesktopGlyph>(),empty);
        full.Reserve(new(16,2));
        expect(full.Slot(new(60,50))==null,"满屏时不覆盖现有图标");
    }
    // Keep the real TrackPopupMenuEx loop in a separate QA process: no user
    // input is synthesized and a hung third-party extension cannot trap Verify.
    const string ProbeSwitch="--verify-menu-popup";
    static async Task NativePopupCheck(string work,Action<bool,string> expect){
        string output=Directory.CreateDirectory(Path.Combine(work,"原生菜单")).FullName;
        var info=new ProcessStartInfo(Native.Exe,$"--verify {ProbeSwitch} \"{output}\""){
            UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden
        };
        using var child=Process.Start(info)??throw new InvalidOperationException("无法启动原生菜单验证进程");
        if(!await Task.Run(()=>child.WaitForExit(12000))){
            // Only the process created above can be terminated here.
            try{if(!child.HasExited)child.Kill();}catch(InvalidOperationException){}
            child.WaitForExit(1000);
            expect(false,"原生菜单测试子进程超时");return;
        }
        string report=Path.Combine(output,"popup.txt");
        string detail=File.Exists(report)?File.ReadAllText(report):"未收到测试报告";
        expect(child.ExitCode==0,"真实 Windows 菜单展示并自动关闭，"+detail);
    }
    static int NativePopupChild(Application app,string output,string work){
        app.Startup+=async (_,_)=>{
            int code=2;
            string report=Path.Combine(output,"popup.txt");
            try{
                var path=Path.Combine(work,"临时项目.txt");
                File.WriteAllText(path,"Windows 菜单测试");
                using var manager=new Manager(null,true);
                var config=manager.Config=new Profile{AutoFold=false};
                var tile=config.NewGroup("菜单验证");tile.Paths.Add(path);
                var window=new TileWindow(tile,config,manager){IsHitTestVisible=false};
                try{
                    window.Show();window.Place();window.UpdateLayout();
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    var result=await ShellMenu.CheckNativePopup(window);
                    File.WriteAllText(report,result.detail);
                    code=result.ok?0:3;
                }finally{window.Close();}
            }catch(Exception ex){File.WriteAllText(report,ex.ToString());}
            app.Shutdown(code);
        };
        return app.Run();
    }
    internal static int Start(Application app,string path) {
        var output=Path.GetFullPath(path);
        var work=Path.Combine(output,"case-"+Guid.NewGuid().ToString("N").Substring(0,8));
        Directory.CreateDirectory(work);Store.Dir=Path.Combine(work,"配置");
        TileFiles.LegacyRoot=Path.Combine(work,"旧格子");
        if(Environment.GetCommandLineArgs().Contains(ProbeSwitch))return NativePopupChild(app,output,work);
        var log=Path.Combine(output,"verification.txt");
        File.WriteAllText(log,"栖格桌面 "+typeof(Checks).Assembly.GetName().Version+"    "+DateTime.Now+"\n");
        int failures=0;
        void Report(string line)=>File.AppendAllText(log,line+Environment.NewLine);
        void Expect(bool success,string name){Report((success?"PASS ":"FAIL ")+name);if(!success)failures++;}
        app.DispatcherUnhandledException+=(_,e)=>{Report(e.Exception.ToString());e.Handled=true;app.Shutdown(2);};
        app.Startup+=async (_,_)=>{
          try{
            var p=Profile.New();
            Expect(Manager.DeleteKey(Key.Delete,ModifierKeys.None,false)&&!Manager.DeleteKey(Key.Delete,ModifierKeys.None,true)&&
                !Manager.DeleteKey(Key.Delete,ModifierKeys.Shift,false)&&!Manager.DeleteKey(Key.Delete,ModifierKeys.Control,false)&&
                !Manager.DeleteKey(Key.Back,ModifierKeys.None,false),"Delete 忽略重复按键、组合键及退格键");
            TileAlignment.Checks(Expect);
            TaskbarChecks.Configuration(work,Expect);
            AudioChecks.Run(Expect);
            await StabilityChecks.Run(work,Expect);
            Expect(Program.CommandSignal("--clean")==@"Local\QiGe.Desktop.Clean"&&
                   Program.CommandSignal("--toggle-organize")==@"Local\QiGe.Desktop.ToggleOrganize"&&
                   Program.CommandSignal("--settings")==@"Local\QiGe.Desktop.OpenSettings"&&
                   Program.CommandSignal("--quit")==@"Local\QiGe.Desktop.Quit","右键和设置命令沿用单实例事件");
            Expect(new[]{"--startup","--probe-readonly","--uninstall-restore","--verify","--restore",""}.All(s=>Program.CommandSignal(s)==null),
                "启动、检测和恢复不走交互指令路径");
            ScreenLayoutChecks.Run(Expect);
            TileTabChecks.Run(Expect);
            Expect(new[]{"NativeFolderView","ShellPane","NativeViewChecks"}.All(name=>typeof(Manager).Assembly.GetType("QiGe."+name)==null),
                "格内仅使用栖格卡片和排序逻辑，不加载独立资源管理器视图");
            GridChecks(Expect);
            NativeDropPosition.Checks(Expect);
            FileClipboardChecks.Run(work,Expect);
            ItemRenameChecks.Run(Expect,work);
            DesktopStorageChecks.Run(work,Expect);
#if QIGE_VIRTUAL
            VirtualProfileChecks.Run(work,Expect);
#if QIGE_INSTALLED
            UninstallRestoreChecks.Run(work,Expect);
#endif
#endif
            Expect(Manager.InSelection(false,true,ModifierKeys.None)&&!Manager.InSelection(true,false,ModifierKeys.None),
                "普通框选随选择范围收缩");
            Expect(Manager.InSelection(true,false,ModifierKeys.Shift)&&Manager.InSelection(false,true,ModifierKeys.Shift),
                "Shift 框选只追加");
            Expect(!Manager.InSelection(true,true,ModifierKeys.Control)&&Manager.InSelection(true,false,ModifierKeys.Control)&&
                Manager.InSelection(false,true,ModifierKeys.Control),"Ctrl 框选以原集合为准反选");
            Expect(p.OpenMs==60&&p.SnapTiles,"默认悬停展开 60 毫秒，启用格子对齐");
            var oldLayout=Path.Combine(work,"0.3.json");
            File.WriteAllText(oldLayout,"{\"OpenMs\":300,\"Tiles\":[]}");
            Expect(Store.Read(oldLayout).OpenMs==60,"旧版默认悬停延时升级为 60 毫秒");
            var instant=Profile.New();instant.OpenMs=0;instant.SnapTiles=false;
            Store.Save(instant,oldLayout);
            Expect(Store.Read(oldLayout).OpenMs==0&&!Store.Read(oldLayout).SnapTiles,"立即展开和关闭吸附可持久保存");
            instant.OpenMs=300;Store.Save(instant,oldLayout);
            Expect(Store.Read(oldLayout).OpenMs==300,"明确选择的 300 毫秒不重复迁移");
            var fn=Path.Combine(work,"例程.PDF");File.WriteAllText(fn,"no move");
            Expect(Platform.Matches("项目?*.pDf","项目A1.PDF")&&!Platform.Matches("项目?.pdf","项目12.pdf"),"多字符和单字符通配以及大小写");
            Expect(Platform.Absolute(@"D:\栖格\文件")&&Platform.Absolute(@"\\server\share")&&
                   !Platform.Absolute(@"D:相对路径")&&!Platform.Absolute(@"\相对路径")&&Platform.TrimEnd(@"D:\")==@"D:\","区分绝对路径和盘符相对路径，保留盘符根目录");
            var txt=Path.Combine(work,"图标甲.txt");var other=Path.Combine(work,"图标乙.txt");
            File.WriteAllText(txt,"one");File.WriteAllText(other,"two");
            var firstIcon=await Files.IconAsync(txt);var otherIcon=await Files.IconAsync(other);
            Expect(firstIcon!=null&&firstIcon.IsFrozen&&ReferenceEquals(firstIcon,otherIcon),"同一系统图标索引共用冻结位图");
            foreach(int pixels in new[]{32,48,60,96}){
                var sized=await Files.IconAsync(txt,pixels) as BitmapSource;
                Expect(sized!=null&&sized.PixelWidth==pixels&&sized.PixelHeight==pixels&&
                    ReferenceEquals(sized,await Files.IconAsync(other,pixels))&&
                    (pixels==48||!ReferenceEquals(firstIcon,sized)),"图源按像素大小分开缓存 "+pixels);
            }
            Files.InvalidateIcon(txt);
            Expect(await Files.IconAsync(txt)!=null,"图标缓存失效后可再次载入");
            Expect(Platform.Entries(new DirectoryInfo(work),true).Count(f=>f.FullName==txt)==1,"递归查找可见文件不重复");
            p.Classify(new[]{fn,fn,Path.Combine(work,"Tool.lnk"),Path.Combine(work,"log.tmp")});
            Expect(p.Tiles.Count==3&&p.Tiles[0].Paths.Count==1&&p.Tiles[1].Paths.Single()==fn,"规则匹配和重复引用");
            p.Assign(p.Tiles[0],fn);p.Classify(new[]{fn},true);
            Expect(p.Tiles[0].Paths.Contains(fn)&&!p.Tiles[1].Paths.Contains(fn)&&File.ReadAllText(fn)=="no move","手动分组优先，文件原位");
            Expect(p.RenameReference(fn,fn+".new")&&p.RenameReference(fn+".new",fn),"目录改名通知保留手动分组");
            p.RemoveRef(p.Tiles[0],fn);p.Classify(new[]{fn});
            Expect(!p.Tiles.Any(g=>g.Paths.Contains(fn)),"移除引用后不自动补回");
            var mapping=p.NewGroup("目录",work);
            Expect(!p.Assign(mapping,fn)&&Files.Visible(work).Contains(fn),"映射目录不接收分组引用");
            p.Tiles[0].X=41;p.Tiles[0].Folded=true;Store.Save(p);
            var saved=Store.Load();Expect(saved.Tiles[0].Folded&&saved.Tiles[0].X==41,"布局写入和读取");
            Store.Save(p);File.WriteAllText(Store.Config,"{");var back=Store.Load();
            Expect(back.Tiles.Count==4&&Directory.GetFiles(Store.Dir,"*.damaged-*").Length==1,"损坏配置留档和备份恢复");
            Expect(Settings.SearchFiles(new[]{fn,fn},false,"例程",CancellationToken.None).Length==1,"中文查找去重");
            var token=Guid.NewGuid().ToString("N");
            bool simulated=true;
            bool Access(bool? set){if(set!=null)simulated=set.Value;return simulated;}
            Expect(IconLease.RestoreMarker(null,Access)&&simulated,"模拟恢复：无记录不触碰原有图标状态");
            File.WriteAllText(Store.Recovery,token);
            Expect(IconLease.RestoreMarker("not-owner",Access)&&simulated&&File.Exists(Store.Recovery),"模拟恢复：旧进程不能清除新会话标记");
            Expect(!IconLease.RestoreMarker(token,_=>true)&&File.Exists(Store.Recovery),"模拟恢复：系统拒绝时保留记录");
            Expect(IconLease.RestoreMarker(token,Access)&&!simulated&&!File.Exists(Store.Recovery),"模拟恢复：崩溃标记可重放并还原");
            File.WriteAllText(Store.Recovery,token+"|1234|86");simulated=true;
            Expect(!IconLease.RestoreMarker(token,Access,(_,_)=>false)&&File.Exists(Store.Recovery)&&simulated,
                "恢复图标列表失败时保留标记，不改动 Windows 显示偏好");
            Expect(IconLease.RestoreMarker(token,Access,(hwnd,pid)=>hwnd==1234&&pid==86)&&!File.Exists(Store.Recovery)&&simulated,
                "恢复仅针对记录的桌面列表窗口和 Explorer 进程");
            File.WriteAllText(Store.Recovery,token+"|1234|86|clip");
            Expect(!IconLease.RestoreMarker(token,Access,(_,_)=>true,(_,_)=>false)&&File.Exists(Store.Recovery)&&simulated,
                "解除裁剪失败时保留记录，不能按旧版窗口标记恢复");
            Expect(IconLease.RestoreMarker("stale",Access,null,(_,_)=>false)&&File.Exists(Store.Recovery),
                "旧进程无权解除新会话的临时裁剪");
            Expect(IconLease.RestoreMarker(token,Access,null,(hwnd,pid)=>hwnd==1234&&pid==86)&&!File.Exists(Store.Recovery)&&simulated,
                "关闭显示图标时仍解除列表裁剪，保留系统偏好");
            using var manager=new Manager(null,true);
            Expect(await ShellMenu.WarmAsync(),"独立 STA 预加载本机系统菜单，无弹窗、无命令执行");
            await NativePopupCheck(work,Expect);
            FileChecks(manager,work,Expect);
            await TileWindow.CheckReorder(work,output,Expect);
            await IconLabelChecks.Run(work,output,Expect);
            await TileWindow.CheckItemEditor(work,output,Expect);
            var settings=new Settings(manager,Settings.StylePage,manager.Config.Tiles[1]);settings.Show();await Task.Delay(300);
            Expect(Children<Slider>(settings).Any(c=>AutomationProperties.GetName(c)=="圆角弧度"),"设置中心首次显示直接打开指定页面");
            var navigationButton=Children<Button>(settings).First(b=>AutomationProperties.GetName(b)=="格子与图标");
            for(int i=0;i<=Settings.AudioPage;i++){settings.Go(i);await Task.Delay(70);SavePicture((FrameworkElement)settings.Content,Path.Combine(output,"settings-"+i+".png"));}
            Expect(Children<Button>(settings).Contains(navigationButton),"切换设置页面复用导航，不重复生成控件");
            await SettingsChecks(settings,manager,output,Expect);
            var chosen=manager.Config.Tiles[1];settings.Go(Settings.StylePage,chosen);settings.UpdateLayout();
            var sliders=Children<Slider>(settings).ToArray();
            Slider Named(string name)=>sliders.Single(s=>AutomationProperties.GetName(s)==name);
            Named("圆角弧度").Value=27;Named("背景透明度").Value=42;
            Named("标题字号").Value=18;Named("边框强度").Value=36;
            {
                var transparency=Named("背景透明度");
                var radius=sliders.Single(s=>s.Maximum==32);
                foreach(var slider in new[]{transparency,radius}){
                    var thumb=Children<Thumb>(slider).Single();
                    Expect(slider.Focusable&&slider.IsTabStop&&slider.FocusVisualStyle==null&&
                        !thumb.Focusable&&thumb.FocusVisualStyle==null,
                        AutomationProperties.GetName(slider)+"可用 Tab 聚焦，滑块和滑钮均无矩形焦点框");
                }
                bool HasRing(Slider slider,bool focused){
                    var thumb=Children<Thumb>(slider).Single();
                    return slider.IsKeyboardFocused==focused&&
                        thumb.Template.FindName("rim",thumb) is System.Windows.Shapes.Ellipse rim&&
                        rim.StrokeThickness==(focused?2:1)&&rim.Stroke is SolidColorBrush stroke&&
                        stroke.Color==B(focused?"#087B76":"#B7CECE").Color;
                }
                transparency.Focus();
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Expect(HasRing(transparency,true)&&HasRing(radius,false),"背景透明度聚焦时仅该滑钮加深圆形描边");
                transparency.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Expect(HasRing(radius,true)&&HasRing(transparency,false),"Tab 移至圆角弧度后描边随焦点切换");
                SavePicture((FrameworkElement)settings.Content,Path.Combine(output,"appearance-radius-focus.png"));
            }
            Children<Button>(settings).First(b=>b.ToolTip?.ToString()?.Contains("湖蓝")==true).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Store.Save(manager.Config);var styled=Store.Load();
            Expect(styled.Tiles[1].ColorHex==Tones[4]&&styled.Tiles[1].Radius==27&&styled.Tiles[1].Opacity==58&&styled.RadiusOf(styled.Tiles[0])==12,"外观页色块和透明度、圆角仅修改选中格子，重载保持");
            Expect(styled.Tiles[1].TitleSize==18&&styled.Tiles[1].EdgeOpacity==36&&styled.TitleSizeOf(styled.Tiles[0])==15&&styled.EdgeOpacityOf(styled.Tiles[0])==100,"标题字号和边框强度按格保存");
            styled.Style(null,opacity:70);
            Expect(styled.Tiles.All(t=>styled.OpacityOf(t)==70)&&styled.Tiles[1].Radius==27,"统一调整透明度保留独立圆角");
            SavePicture((FrameworkElement)settings.Content,Path.Combine(output,"appearance.png"));
            settings.Close();
            manager.CheckDeletedReferences(work,Expect);
            using(var changes=new Manager(null,true))changes.CheckFileChanges(work,Expect);
            Expect(Manager.OpenOnClick(2,ModifierKeys.None)&&!Manager.OpenOnClick(1,ModifierKeys.None)&&
                !Manager.OpenOnClick(2,ModifierKeys.Shift)&&!Manager.OpenOnClick(2,ModifierKeys.Control),
                "修饰键多选不会误触双击打开");
            manager.LoadTestMetrics();
            IconResourceChecks.Run(Expect);
            await TileWindow.CheckCardRefresh(work,Expect);
            await Manager.CheckTileActivation(work,Expect);
            var standalone=new Tile{Title="文件测试",Width=310,Height=190,Auto=false,Paths=new(){fn}};
            var real=new TileWindow(standalone,manager.Config,manager,staged:true);
            real.Show();real.Place();await Task.Delay(120);
            var desktop=Native.DesktopHost();
            Expect(Manager.DesktopChanged(3,11,0,0,11,22)&&Manager.DesktopChanged(0x8004,22,-4,0,11,22),
                "显示桌面取得前台或桌面线程重排顶层窗口时立即检查格子层级");
            Expect(!Manager.DesktopChanged(3,33,0,0,11,22)&&!Manager.DesktopChanged(0x8004,11,-4,0,11,22)&&
                !Manager.DesktopChanged(0x8004,22,-4,1,11,22)&&!Manager.DesktopChanged(0x8004,22,-4,0,0,22)&&
                !Manager.DesktopChanged(0x800B,22,-4,0,11,22),
                "不响应普通应用激活、图标重排、子对象、桌面失效和位置通知");
            Expect(Native.SkipInputWindow(false,"IME")&&Native.SkipInputWindow(false,"MSCTFIME UI")&&
                !Native.SkipInputWindow(true,"IME")&&!Native.SkipInputWindow(false,"WorkerW"),
                "显示桌面跳过隐藏的输入法辅助窗口，保留可见候选框与桌面宿主");
            Expect(DesktopInputFocus.Chinese(0x08040804)&&DesktopInputFocus.Chinese(0x04040404)&&
                !DesktopInputFocus.Chinese(0x04090409)&&!DesktopInputFocus.Chinese(0),"仅在中文布局下记录焦点");
            Expect(DesktopInputFocus.Lost(11,11,0,true,false)&&!DesktopInputFocus.Lost(11,22,0,true,false)&&
                !DesktopInputFocus.Lost(11,11,33,true,false)&&!DesktopInputFocus.Lost(11,11,0,true,true)&&
                !DesktopInputFocus.Lost(11,11,0,false,false),"只恢复原前台窗口的空焦点，跳过已聚焦、禁用和操作中的情况");
            Expect(Native.ArrangeDesktop(desktop,new List<nint>{real.Hwnd},out var zError)&&Native.DesktopNeighbour(desktop,3)==real.Hwnd,$"窗格直接位于桌面上方，错误 {zError}");
            Expect(real.Staged&&real.IsVisible&&Native.IsWindowVisible(real.Hwnd)&&real.Opacity==0&&
                !real.IsHitTestVisible&&!standalone.Folded,"接管前窗格已定位，暂不绘制、不接收输入");
            real.Reveal();await Task.Delay(140);
            Expect(!real.Staged&&real.Opacity==1&&real.IsHitTestVisible,"接管后窗格可见并接受输入");
            Expect(!Native.ArrangeDesktop(0,new List<nint>{real.Hwnd},out _),"缺少桌面窗口时不将图标置顶");
            Expect(typeof(Manager).Assembly.GetType("QiGe.LooseIcon")==null,"程序不包含替代 Windows 桌面图标的窗口");
            await CommandDialogs(real,work,output,Expect);
            MissingShortcutChecks.Run(manager,real,work,output,Expect);
            await GameShortcutChecks.Run(real,work,output,Expect);
            var visual=(Grid)((Border)real.Content).Child;
            var viewer=(ScrollViewer)((Border)visual.Children[1]).Child;
            var entries=(WrapPanel)viewer.Content;
            Expect(entries.Children.Count==1&&((Border)entries.Children[0]).ToolTip?.ToString()==fn,"普通格子显示测试目录文件");
            Expect(viewer.ScrollableHeight==0&&!Children<ScrollBar>(viewer).Any(b=>b.IsVisible),"内容未超出格子时隐藏滚动条");
            var image=((Grid)((StackPanel)((Border)entries.Children[0]).Child).Children[0]).Children.OfType<Image>().Single();
            for(int i=0;i<15&&image.Source==null;i++)await Task.Delay(100);
            Expect(image.Source!=null,"从系统图像列表读取原始图标，图源宽度 "+(image.Source as BitmapSource)?.PixelWidth);
            Expect(Math.Abs(image.ActualWidth*VisualTreeHelper.GetDpi(real).DpiScaleX-manager.DesktopIconPixels)<1.1&&
                (image.Source as BitmapSource)?.PixelWidth==Math.Min(256,manager.DesktopIconPixels),
                $"格内图源与显示宽度跟随桌面 {manager.DesktopIconPixels} 像素");
            var label=Children<TextBlock>(real).First(c=>c.Text==standalone.Title);
            Expect(Math.Abs(label.TranslatePoint(new(label.ActualWidth/2,0),real).X-real.ActualWidth/2)<1.5,"标题以格子中心线对齐");
            real.SelectOnly(real.Cards.First());
            real.BeginEdit();var editor=Children<TextBox>(real).Single();
            bool requested=false;manager.CheckDeleteRequest=_=>requested=true;
            Manager.TestDeleteKey(editor);manager.CheckDeleteRequest=null;
            Expect(!requested,"编辑格子名称时 Delete 留给文字输入框");
            editor.Text="新名字";real.EndEdit(true);
            Expect(Native.IsDesktopTool(real.Hwnd)&&editor.Visibility==Visibility.Collapsed,"重命名后窗格保持 Alt+Tab 排除标记");
            Expect(standalone.Title=="新名字"&&label.Text==standalone.Title,"标题原位改名提交");
            real.BeginEdit();editor.Text="取消";real.EndEdit(false);
            Expect(standalone.Title=="新名字"&&editor.Visibility==Visibility.Collapsed,"取消编辑保留原标题");
            standalone.Radius=28;standalone.ColorHex="#FEDCBA";standalone.Opacity=61;real.StyleChanged();
            var border=(Border)real.Content;
            Expect(border.CornerRadius.TopLeft==28&&border.Background is LinearGradientBrush tint&&tint.GradientStops.All(stop=>stop.Color.A==156)&&label.Foreground==B("#132B3C")&&image.Opacity==1,"实时圆角和背景透明度，浅色背景用深色标题");
            SavePicture(border,Path.Combine(output,"file-tile.png"));
            real.Fold(true);real.UpdateLayout();
            Expect(border.CornerRadius.TopLeft<=22&&border.Clip is RectangleGeometry&&standalone.Radius==28&&!real.ShowInTaskbar,"收起圆角限制在高度一半，格子不进任务栏");
            foreach(var display in Forms.Screen.AllScreens){
                var a=display.WorkingArea;
                var point=new Native.Pt(a.X+120,a.Y+188);
                real.MoveRaw(point.X,point.Y);
                await Task.Delay(60);
                real.CaptureLayout();
                Store.Save(new Profile{Tiles=new(){standalone}});
                var restored=Store.Load();
                var reopened=new TileWindow(restored.Tiles[0],restored,manager);
                reopened.Show();reopened.Place();await Task.Delay(100);
                Native.GetWindowRect(reopened.Hwnd,out var current);
                Expect(restored.Tiles[0].Screen==display.DeviceName&&Math.Abs(current.L-point.X)<=1&&Math.Abs(current.T-point.Y)<=1&&restored.Tiles[0].Height==190,
                       "标题栏移动后立即保存，重开窗口恢复实际坐标和展开高度 "+display.DeviceName);
                reopened.Close();
            }
            await EdgeChecks(real,output,Expect);
            mapping.Folded=false;mapping.Auto=false;
            var mapped=new TileWindow(mapping,p,manager);
            try{
                mapped.Show();mapped.UpdateLayout();
                // Raising a routed mouse event does not deliver WM_MOUSEACTIVATE.
                // Let WPF finish activating the test window, as for a real click.
                mapped.Activate();
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                var entry=Children<IconCard>(mapped).First();
                entry.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){
                    RoutedEvent=UIElement.MouseLeftButtonDownEvent});
                entry.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){
                    RoutedEvent=UIElement.MouseLeftButtonUpEvent});
                Expect(entry.Marked&&!mapped.AllowDrop&&mapped.SelectedPaths().Single()==entry.Path,"映射格内选择保留，不接受拖放");
                Expect(mapped.IsActive&&mapped.IsKeyboardFocusWithin,"映射格在键盘测试前已获得焦点");
                string[] mappedRequest=Array.Empty<string>();
                manager.CheckDeleteRequest=paths=>mappedRequest=paths;
                try{Manager.TestDeleteKey(entry);}finally{manager.CheckDeleteRequest=null;}
                Expect(mappedRequest.SequenceEqual(new[]{entry.Path}),"映射格 Delete 仅请求选中路径");
                var current=entry.Path;
                mapped.Refresh();mapped.UpdateLayout();
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                entry=mapped.Cards.Single(c=>c.Path==current);
                mappedRequest=Array.Empty<string>();
                manager.CheckDeleteRequest=paths=>mappedRequest=paths;
                try{
                    if(Keyboard.FocusedElement is FrameworkElement focused&&Window.GetWindow(focused)==mapped)
                        Manager.TestDeleteKey(focused);
                }finally{manager.CheckDeleteRequest=null;}
                Expect(entry.Marked&&mappedRequest.SequenceEqual(new[]{current}),"格内刷新后 Delete 仍作用于保留的选区");
                var warning=RecycleBin.Confirmation(mapped,new[]{fn});
                warning.ContentRendered+=(_,_)=>{
                    Expect(Children<TextBlock>(warning).Any(x=>x.Text.Contains("映射的源文件夹")),
                        "删除映射格原件前明确提示源文件夹");
                    warning.DialogResult=false;
                };
                warning.ShowDialog();
                real.SelectOnly(Children<IconCard>(real).First());
                Expect(!entry.Marked&&real.SelectedPaths().Single()==fn,"切换格子只保留当前格内选择");
                real.Refresh();real.UpdateLayout();
                Expect(real.SelectedPaths().Single()==fn,"刷新保留仍存在的选中项");
                real.Hide();real.Show();real.UpdateLayout();
                Expect(real.SelectedPaths().Length==0,"窗格隐藏后再显示不会残留旧选择");
                real.SelectOnly(real.Cards.First());
                real.CheckDeactivation(Expect);
                real.SelectOnly(real.Cards.First());
                standalone.Paths.Clear();real.Refresh();
                Expect(real.SelectedPaths().Length==0,"刷新移除已经离开的选中项");
            }finally{mapped.Close();}
            real.Close();
            await ScrollChecks(manager,work,output,Expect);
            manager.Start(false);await Task.Delay(300);
            Expect(manager.Settings==null||manager.Conflict,"普通启动不弹设置中心");
#if QIGE_VIRTUAL
            if(!manager.Conflict){
                string ModeConfig()=>System.Text.Json.JsonSerializer.Serialize(manager.Config,Store.Json);
                string beforeMode=ModeConfig();
                manager.ToggleClean();
                Expect(manager.Clean&&manager.Hidden&&!manager.Paused,"纯净壁纸模式隐藏格子并维持整理状态");
                manager.Toggle();
                Expect(!manager.Clean&&!manager.Hidden,"格子显隐快捷键可退出纯净模式");
                manager.Toggle();manager.ToggleClean();manager.ToggleClean();
                Expect(manager.Hidden&&!manager.Clean,"从临时隐藏进入纯净模式再退出时恢复先前状态");
                manager.Toggle();manager.Pause();manager.ToggleClean();manager.ToggleClean();
                Expect(manager.Paused&&!manager.Hidden&&!manager.Clean,"暂停时纯净模式往返后仍保持暂停");
                manager.ToggleOrganizing();
                Expect(!manager.Paused&&!manager.Hidden&&beforeMode==ModeConfig(),"右键开启整理恢复暂停且保留全部布局数据");
            }
#endif
            manager.ShowSettings();
            Expect(manager.Settings?.IsVisible==true&&manager.Settings.ShowInTaskbar&&!Native.IsDesktopTool(Native.Handle(manager.Settings)),"设置中心显示任务栏图标，保留窗口切换入口");
            SavePicture((FrameworkElement)manager.Settings!.Content,Path.Combine(output,"home.png"));
            manager.Settings.Close();manager.ShowSettings(2);
            Expect(manager.Settings?.IsVisible==true,"关闭和再次打开设置中心");
            manager.Settings!.Close();
            Report("failures="+failures);
            app.Shutdown(failures==0?0:3);
          }catch(Exception e){Report(e.ToString());app.Shutdown(2);}
        };
        return app.Run();
    }
}


internal sealed partial class TileWindow {
    internal static async Task CheckReorder(string work,string output,Action<bool,string> expect){
        using var manager=new Manager(null,true);
        var config=manager.Config=new Profile{FollowDesktopSize=false,IconSize=38,AutoFold=false};
        var dir=Directory.CreateDirectory(Path.Combine(work,"插入测试")).FullName;
        var paths=new[]{"设计稿","方案","清单","说明","纪要","周报","演示","图纸"}.Select(n=>Path.Combine(dir,n+".txt")).ToArray();
        foreach(var path in paths)File.WriteAllText(path,"原件");
        var tile=config.NewGroup("项目资料");tile.Width=272;tile.Height=360;tile.Locked=true;
        tile.Paths.AddRange(paths);
        var offline=Path.Combine(work,"离线.txt");tile.Paths.Insert(1,offline);
        var w=new TileWindow(tile,config,manager);
        try{
            w.Show();w.Place();w.UpdateLayout();await Dispatcher.Yield(DispatcherPriority.Background);
            manager.Windows.Add(w);
            Point At(int i,double fraction){
                var c=w.Cards.ElementAt(i);
                return c.TranslatePoint(new Point(c.ActualWidth*fraction,c.ActualHeight/2),w.surface);
            }
            int Index(TileSlot? slot)=>slot?.Index(w.Cards.Select(c=>c.Path).ToList())??-1;
            string[] Shown()=>w.Cards.Select(c=>c.Path).ToArray();
            void Start(){w.DragHint(true);w.UpdateLayout();}
            bool Move(string[] group,TileSlot? slot){
                w.DragHint(false);
                var target=manager.TileTarget(w,w.Hwnd);
                bool change=target!=null&&manager.DropInTile(w,target,group,slot);
                w.UpdateLayout();return change;
            }
            var cards=w.Cards.ToArray();
            void Right(RoutedEvent button)=>cards[0].RaiseEvent(new MouseButtonEventArgs(
                Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Right){RoutedEvent=button});
            bool? prepared=null;
            ShellMenu.CheckPrepared=ready=>prepared=ready;
            try{
                var initial=w.SelectedPaths();
                var query=ShellMenu.CheckHover(cards[0],w);
                await Dispatcher.Yield(DispatcherPriority.Input);
                expect(await query&&w.SelectedPaths().SequenceEqual(initial)&&!ShellMenu.Showing,
                    "独立 STA 提前准备悬停项的系统菜单，不改变格内选区");
                Right(MouseRightButtonDownEvent);
                var sw=Stopwatch.StartNew();Right(MouseRightButtonUpEvent);sw.Stop();
                expect(prepared==true&&!ShellMenu.Showing&&!w.IsBusy,
                    $"右键松开复用已预取的原生菜单，松开到准备显示用时 {sw.ElapsedMilliseconds} ms");
                prepared=null;
                Right(MouseRightButtonDownEvent);w.PressIcon(cards[1],ModifierKeys.Control);
                Right(MouseRightButtonUpEvent);
                for(int i=0;i<200&&prepared==null&&ShellMenu.Showing;i++)await Task.Delay(20);
                expect(prepared==false,"右键按下后选区变化，弃用旧菜单");
                prepared=null;Right(MouseRightButtonDownEvent);Right(MouseRightButtonUpEvent);
                bool waiting=ShellMenu.Showing;
                cards[0].RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=MouseLeaveEvent});
                expect(waiting&&!ShellMenu.Showing&&prepared==null,"未预取时异步等待，离开图标立即取消待用菜单");
            }finally{ShellMenu.CheckPrepared=null;}
            w.SelectOnly(cards[0]);Start();
            var point=w.surface.PointToScreen(At(2,.2));
            var slot=w.InsertAt(new Native.Pt((int)point.X,(int)point.Y));
            w.UpdateLayout();
            expect(Index(slot)==2&&w.insertion.IsVisible&&!w.insertion.IsHitTestVisible&&
                Math.Abs(Canvas.GetLeft(w.insertion)+w.insertion.Width/2-At(2,0).X)<3,
                "鼠标屏幕坐标换算后光标位于目标左侧，光标不拦截鼠标");
            SavePicture((FrameworkElement)w.Content,Path.Combine(output,"manual-insert.png"));
            expect(Move(w.SelectedPaths(),slot)&&!w.insertion.IsVisible&&w.Cards.ElementAt(1)==cards[0]&&
                cards[0].Marked&&tile.Paths[1]==offline&&Shown().SequenceEqual(TileFiles.Visible(tile)),
                "锁定格子内可以向后插入，复用图标、保留选择和离线引用");
            Start();
            var end=w.InsertAt(At(2,.8));double right=Canvas.GetLeft(w.insertion);
            var next=w.InsertAt(At(3,.1));double left=Canvas.GetLeft(w.insertion);
            expect(At(2,.5).Y<At(3,.5).Y&&Index(end)==3&&Index(next)==3&&right-left>130,
                "同一换行插入位，光标随鼠标分别显示在上行末尾和下行开头");
            expect(Move(new[]{paths[7]},next)&&Shown()[3]==paths[7],"末尾图标向前跨行插入");
            w.SelectOnly(cards[4]);w.PressIcon(cards[1],ModifierKeys.Control);
            var chosen=w.SelectedPaths();Start();
            var tail=w.InsertAt(new Point(12,w.surface.ActualHeight-2));
            expect(Index(tail)==8&&Move(Enumerable.Reverse(chosen).ToArray(),tail)&&Shown().Skip(6).SequenceEqual(chosen)&&
                w.SelectedPaths().SequenceEqual(chosen),"拖到末行下方空白，多选按显示顺序整体移到最后");
            Start();
            expect(!Move(chosen,w.InsertAt(At(6,.9))),"松手位置在连续选择内时不改顺序");
            Start();
            expect(Move(chosen,w.InsertAt(At(0,.1)))&&Shown().Take(2).SequenceEqual(chosen),"多选前移到首位");
            var saved=Path.Combine(work,"手动顺序.json");Store.Save(config,saved);
            expect(Store.Read(saved).Tiles[0].Paths.SequenceEqual(tile.Paths),"手动顺序保存后重新载入一致");
            var original=Shown();
            tile.Sort=1;w.Refresh();w.UpdateLayout();Start();
            expect(w.InsertAt(At(1,.3))==null&&!w.insertion.IsVisible&&
                Shown().SequenceEqual(Files.Sorted(original,1)),"外部拖入不改变目标格的名称排序");
            var initialSlot=w.InsertAt(At(0,.3),true);
            expect(w.insertion.IsVisible&&Index(initialSlot)==0&&
                !Move(new[]{Shown()[0]},initialSlot)&&tile.Sort==1,"自动排序时原地松开保留名称排序");
            Start();w.InsertAt(At(2,.7),true);w.DragHint(false);
            expect(!w.insertion.IsVisible&&tile.Sort==1&&Shown().SequenceEqual(Files.Sorted(original,1)),
                "取消本格拖动保留原排序与显示顺序");
            tile.Sort=0;w.Refresh();w.UpdateLayout();
            expect(Shown().SequenceEqual(original),"恢复手动排列后保留原来的顺序");
            var other=config.NewGroup("来源");
            string a=Path.Combine(work,"外来甲.txt"),b=Path.Combine(work,"外来乙.txt");
            File.WriteAllText(a,"a");File.WriteAllText(b,"b");other.Paths.Add(a);
            Start();var incoming=w.InsertAt(At(2,.2));w.DragHint(false);
            var input=new DataObject(DataFormats.FileDrop,new[]{a,b,a,original[0]});
            expect(manager.DropItems(tile,input,DragDropEffects.Link,out var error,incoming)==DragDropEffects.Link&&
                error==""&&other.Paths.Count==0&&TileFiles.Visible(tile).SequenceEqual(original.Take(2)
                    .Concat(new[]{a,b}).Concat(original.Skip(2)))&&File.ReadAllText(a)=="a"&&File.ReadAllText(b)=="b",
                "外部和跨格引用按光标位置插入，跳过重复项，不动原件");
            tile.Height=169;w.Place();w.Refresh();w.UpdateLayout();Start();
            w.InsertAt(new Point(18,w.surface.ActualHeight-1));
            for(int i=0;i<20&&w.scroll.VerticalOffset<=0;i++)await Task.Delay(25);
            double offset=w.scroll.VerticalOffset;
            w.DragHint(false);
            expect(offset>0&&!w.insertion.IsVisible&&w.scrollDrag?.IsEnabled==false,"贴近底边自动滚动，取消后清除光标并停止滚动");
            w.scroll.ScrollToBottom();w.UpdateLayout();Start();
            expect(Index(w.InsertAt(At(9,.75)))==10,"滚动后仍命中可见末尾");
            w.DragHint(false);
            foreach(int mode in new[]{1,2,3}){
                tile.Sort=mode;w.Refresh();w.scroll.ScrollToTop();w.UpdateLayout();
                var sorted=w.Cards.ToArray();
                w.SelectOnly(sorted[1]);w.PressIcon(sorted[3],ModifierKeys.Control);
                var selected=w.SelectedPaths();
                var expected=selected.Concat(sorted.Where(c=>!c.Marked).Select(c=>c.Path)).ToArray();
                Start();var before=w.InsertAt(At(0,.2),true);
                expect(Index(before)==0&&w.insertion.IsVisible&&Move(selected,before)&&
                    tile.Sort==0&&Shown().SequenceEqual(expected)&&w.SelectedPaths().SequenceEqual(selected)&&
                    TileFiles.Visible(tile).SequenceEqual(expected)&&tile.Paths[1]==offline,
                    $"自动排序 {mode} 可多选拖动，按当前显示顺序插入后才切换手动，保留离线项");
            }
        }finally{manager.Windows.Remove(w);w.Close();}
        string tool=Path.Combine(dir,"工具.ini");File.WriteAllText(tool,"源文件");
        var map=config.NewGroup("映射",dir);map.Sort=2;
        var mapped=new TileWindow(map,config,manager);
        try{
            mapped.Show();mapped.Place();mapped.UpdateLayout();
            manager.Windows.Add(mapped);
            var visible=mapped.Cards.Select(c=>c.Path).ToArray();
            var first=visible[0];var last=visible.Last();
            expect(manager.TileTarget(null,mapped.Hwnd)==null&&manager.TileTarget(mapped,mapped.Hwnd)==mapped,
                "映射格只接收来自本格的排序操作");
            var destination=new TileWindow(tile,config,manager);
            try{
                destination.Show();destination.Place();destination.UpdateLayout();
                manager.Windows.Add(destination);
                var target=manager.TileTarget(mapped,destination.Hwnd);
                var previous=destination.Cards.Select(c=>c.Path).ToArray();
                var secondCard=destination.Cards.ElementAt(1);
                var point=secondCard.TranslatePoint(new Point(4,secondCard.ActualHeight/2),destination.surface);
                destination.DragHint(true);
                var cross=destination.InsertAt(point);
                destination.DragHint(false);
                expect(target==destination&&manager.TileTarget(destination,mapped.Hwnd)==null&&
                    manager.DropInTile(mapped,destination,new[]{tool},cross)&&map.Sort==2&&
                    TileFiles.Visible(tile).SequenceEqual(previous.Take(1).Concat(new[]{tool}).Concat(previous.Skip(1)))&&
                    mapped.Cards.Select(c=>c.Path).SequenceEqual(visible)&&File.ReadAllText(tool)=="源文件",
                    "类型排序的映射格可向普通格指定位置添加引用，保留映射顺序与原文件");
            }finally{manager.Windows.Remove(destination);destination.Close();}
            var front=mapped.Cards.First();
            mapped.DragHint(true);
            var start=front.TranslatePoint(new Point(4,front.ActualHeight/2),mapped.surface);
            var firstSlot=mapped.InsertAt(start,true);
            expect(firstSlot==new TileSlot(first,false)&&mapped.insertion.IsVisible&&map.Sort==2&&
                !manager.DropInTile(mapped,mapped,new[]{first},firstSlot)&&map.Sort==2&&map.MappedOrder==null,
                "类型排序的映射格显示插入光标，原位释放不改变排序");
            mapped.DragHint(false);
            bool changed=manager.DropInTile(mapped,mapped,new[]{last},firstSlot);
            var save=Path.Combine(work,"映射顺序.json");Store.Save(config,save);
            var restored=Store.Read(save);
            var second=new TileWindow(restored.Tiles.Last(),restored,manager);
            try{
                expect(changed&&second.Tile.Sort==0&&second.Cards.Select(c=>c.Path).SequenceEqual(new[]{last}.Concat(visible.Take(visible.Length-1)))&&second.Tile.Paths.Count==0&&
                    !second.AllowDrop&&paths.All(p=>File.ReadAllText(p)=="原件"),"映射格仅存显示顺序，重载不改变文件和普通格子的引用");
            }finally{second.Close();}
        }finally{manager.Windows.Remove(mapped);mapped.Close();}
    }
    internal void CheckDeactivation(Action<bool,string> expect){
        OnDeactivated(EventArgs.Empty);
        expect(SelectedPaths().Length==0,"无桌面点击监听时失去焦点清除格内选择");
    }
    internal void CheckSelection(Action<bool,string> expect){
        var list=Cards.ToArray();
        var first=list[0];
        first.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){
            RoutedEvent=UIElement.MouseLeftButtonDownEvent});
        first.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){
            RoutedEvent=UIElement.MouseLeftButtonUpEvent});
        first.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=MouseLeaveEvent});
        expect(first.Marked&&first.Background==B("#28FFFFFF")&&first.CornerRadius.TopLeft==7&&
            !first.IsMouseCaptured&&SelectedPaths().Length==1,"锁定格内单击选中，移出后保留原悬停圆角高亮");
        PressIcon(list[2],ModifierKeys.Shift);
        expect(SelectedPaths().SequenceEqual(list.Take(3).Select(x=>x.Path)),"格内选择按显示顺序 Shift 连选");
        PressIcon(list[1],ModifierKeys.Control);
        expect(PressIcon(first,ModifierKeys.None)&&SelectionFor(first).SequenceEqual(new[]{first.Path,list[2].Path}),
            "Ctrl 切换后拖动或右键保留多选项");
        string[] request=Array.Empty<string>();
        Manager.CheckDeleteRequest=paths=>request=paths;
        try{
            var key=QiGe.Manager.TestDeleteKey(first);
            expect(key.Handled&&request.SequenceEqual(new[]{first.Path,list[2].Path}),
                "格内 Delete 只请求处理当前选中的两项");
            request=Array.Empty<string>();
            WithMenu(()=>QiGe.Manager.TestDeleteKey(first));
            expect(request.Length==0,"右键菜单打开时 Delete 不处理选区");
        }finally{Manager.CheckDeleteRequest=null;}
        var end=list[1].TranslatePoint(new Point(list[1].ActualWidth/2,first.ActualHeight/2),surface);
        BeginBand(new Point(),ModifierKeys.None);UpdateBand(end);
        expect(band.IsVisible&&SelectedPaths().SequenceEqual(list.Take(2).Select(x=>x.Path)),"格内框选命中前两项");
        EndBand(true);
        expect(!band.IsVisible&&first.Marked&&!list[1].Marked&&list[2].Marked,"取消格内框选恢复之前的选择");
        BeginBand(new Point(),ModifierKeys.None);EndBand(false);
        expect(SelectedPaths().Length==0,"格内单击空白清空选中项");
        BeginBand(new Point(),ModifierKeys.None);UpdateBand(new Point(surface.ActualWidth,3));EndBand(false);
        expect(SelectedPaths().Length==0,"框选窗格留白不会命中滚动区域外的内容");
        BeginBand(new Point(),ModifierKeys.None);UpdateBand(end);EndBand(false);
        expect(first.Marked&&list[1].Marked&&!band.IsVisible,"松开后隐藏选框并保留选中项");
    }
}

// This partial class is excluded from release builds. Exercise the real
// failure path without acquiring a lease or modifying Explorer's icon flags.
internal sealed partial class Manager {
    internal static KeyEventArgs TestDeleteKey(FrameworkElement item){
        var key=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(item),Environment.TickCount,Key.Delete){
            RoutedEvent=Keyboard.PreviewKeyDownEvent};
        item.RaiseEvent(key);return key;
    }
    internal void LoadTestMetrics()=>DesktopLayout=DesktopView.ReadMetrics();
    internal void CheckDeletedReferences(string work,Action<bool,string> expect){
        var existing=Path.Combine(work,"保留的原件.txt");
        var removed=Path.Combine(work,"已回收的快捷方式.lnk");
        File.WriteAllText(existing,"keep");
        var tile=Config.Tiles.First(t=>!t.Mapped);
        tile.Paths.AddRange(new[]{existing,removed});
        RefreshDeleted(new[]{removed,existing});
        expect(tile.Paths.Contains(existing)&&!tile.Paths.Contains(removed)&&!Config.Excluded.Contains(removed)&&
            folderChanges.Contains(tile),"Delete 完成后仅清理已消失项，保留取消项且不屏蔽同名新文件");
        Config.RemoveRef(tile,existing);
        Config.RemoveRef(tile,removed);
        RefreshDeleted(new[]{removed,existing});
        expect(Config.Excluded.Contains(existing)&&!Config.Excluded.Contains(removed)&&
            Config.Classify(new[]{removed,existing})==1&&Config.Tiles.Any(t=>t.Paths.Contains(removed)),
            "拖出后删除允许同名新建项重新分类，取消项保留手动排除");
        Config.Forget(removed);Config.Excluded.Remove(existing);folderChanges.Clear();
    }
    internal void CheckFileChanges(string work,Action<bool,string> expect){
        var dir=Directory.CreateDirectory(Path.Combine(work,"文件通知")).FullName;
        var old=Path.Combine(dir,"1.txt");var next=Path.Combine(dir,"2.txt");
        File.WriteAllText(old,"first");File.WriteAllText(next,"next");
        File.SetLastWriteTimeUtc(old,DateTime.UtcNow.AddHours(-1));
        Tile normal=new(){Sort=3,Paths=new(){old,next}},mapped=new(){Folder=dir,Sort=3};
        Tile byName=new(){Sort=1,Folder=dir};
        Config.Tiles=new(){normal,mapped,byName};Config.SortNewDesktop=true;
        void Change(WatcherChangeTypes kind,string name)=>NotifyFolder(dir,new FileSystemEventArgs(kind,dir,name),true);
        void Rename(string from,string to)=>NotifyFolder(dir,new RenamedEventArgs(WatcherChangeTypes.Renamed,dir,to,from),true);
        Change(WatcherChangeTypes.Created,"new.tmp");Rename("new.tmp","临时.lnk");Rename("临时.lnk","工具.lnk");
        expect(incoming.SetEquals(new[]{Path.Combine(dir,"工具.lnk")}),"新建后连续重命名只按最后名称自动分类");
        Change(WatcherChangeTypes.Deleted,"工具.lnk");Rename("old.lnk","renamed.lnk");
        expect(incoming.Count==0,"新建后立即删除和普通改名不残留待分类项");
        Change(WatcherChangeTypes.Created,"保留.lnk");
        const string tmp="保留.lnk~RF8dfe28.TMP";
        Rename("保留.lnk",tmp);Change(WatcherChangeTypes.Deleted,tmp);
        expect(incoming.SetEquals(new[]{Path.Combine(dir,"保留.lnk")}),"快捷方式临时替换不会把备份纳入待分类");
        incoming.Clear();
        SyncFolder(); // Drain the preceding create/rename notifications first.
        var windows=new[]{normal,mapped,byName}.Select(t=>new TileWindow(t,Config,this)).ToArray();
        Windows.AddRange(windows);
        try{
            expect(windows.Take(2).All(w=>w.Cards.First().Path==next),"普通格与映射格都按修改时间初始化");
            File.SetLastWriteTimeUtc(old,DateTime.UtcNow.AddHours(1));
            NotifyFolder(dir,new FileSystemEventArgs(WatcherChangeTypes.Changed,dir,"1.txt"),false);
            expect(folderChanges.SetEquals(new[]{normal,mapped}),"修改文件时只刷新受影响且按时间排序的格子");
            SyncFolder();
            expect(windows.All(w=>w.Cards.First().Path==old)&&folderChanges.Count==0,
                "原地保存后普通格与映射格立即重排，名称排序稳定");
        }finally{foreach(var window in windows)window.Close();Windows.Clear();}
    }
}
