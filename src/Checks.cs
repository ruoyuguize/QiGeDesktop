using System.Windows.Automation;

namespace QiGe;
// Noninteractive tests, using only demo windows and a scratch folder. No system input.
internal static class Checks {
    static IEnumerable<T> Children<T>(DependencyObject root) where T:DependencyObject{
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){
            var element=VisualTreeHelper.GetChild(root,i);
            if(element is T match)yield return match;
            foreach(var child in Children<T>(element))yield return child;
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
        var glyphs=new[]{new DesktopGlyph(doc,"资料",-1920,50),new DesktopGlyph(link,"示例",35,52)};
        expect(Manager.Remainder(glyphs,new(StringComparer.OrdinalIgnoreCase){link.ToUpperInvariant()}).Single()==glyphs[0],"仅显示未分组项，保留负屏幕坐标");
        m.Config=Profile.New();
    }
    static bool CenteredHeader(TileWindow window){
        var frame=(Grid)((Border)window.Content).Child;
        var labels=Children<TextBlock>(frame.Children[0]).Where(t=>t.IsVisible).ToArray();
        var title=labels.FirstOrDefault(t=>t.Text==window.Tile.Title);
        return title!=null&&!labels.Any(t=>int.TryParse(t.Text,out _))&&
            Math.Abs(title.TranslatePoint(new(title.ActualWidth/2,0),window).X-window.ActualWidth/2)<1.5;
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
        var original=tile.Title;
        window.BeginEdit();manager.Rename(tile,"不可改名");
        expect(tile.Title==original&&Children<TextBox>(window).All(x=>!x.IsVisible),"锁定后无法从标题或管理器改名");
        var bounds=(tile.X,tile.Y,tile.Width,tile.Height,window.Width,window.Height);
        header.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){
            RoutedEvent=UIElement.MouseLeftButtonDownEvent});
        expect(!window.IsBusy&&!header.IsMouseCaptureWithin&&!tile.Folded,"锁定后按下标题栏不会启动拖动");
        if(header.IsMouseCaptured)header.ReleaseMouseCapture();
        resize.RaiseEvent(new DragDeltaEventArgs(35,20){RoutedEvent=Thumb.DragDeltaEvent});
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
            restored.Fold(false);restored.UpdateLayout();
            int width=restored.Tile.Width;
            handle.RaiseEvent(new DragDeltaEventArgs(-12,0){RoutedEvent=Thumb.DragDeltaEvent});
            expect(!restored.Tile.Locked&&handle.IsVisible&&restored.Tile.Width==width-12,"收起时可点击解锁，展开后恢复缩放");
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
            await Task.WhenAny(Task.WhenAll(tile.Paths.Select(Files.IconAsync)),Task.Delay(1500));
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
        for(int page=0;page<=Settings.StylePage;page++){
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
            if(page==Settings.StylePage){
                var colors=Children<Button>(content).Where(c=>ToneNames.Contains(AutomationProperties.GetName(c))).ToArray();
                expect(colors.Length==Tones.Length&&colors.All(c=>Math.Abs(c.ActualHeight-c.ActualWidth)<1.1&&c.ActualWidth>=28),
                    "最小宽度下预设色块均为正方形");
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
    [DllImport("gdi32.dll")] static extern nint CreateRectRgn(int left,int top,int right,int bottom);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(nint handle);
    [DllImport("gdi32.dll")] static extern bool PtInRegion(nint region,int x,int y);
    [DllImport("user32.dll")] static extern int GetWindowRgn(nint hwnd,nint region);
    static async Task EdgeChecks(TileWindow window,string output,Action<bool,string> expect){
        var shell=(Border)window.Content;
        var tile=window.Tile;
        tile.Frosted=true;tile.Opacity=3;tile.ColorHex="#000000";
        var mask=CreateRectRgn(0,0,0,0);
        try{
            foreach(int radius in new[]{0,5,12,32}){
                tile.Radius=radius;
                foreach(bool folded in new[]{false,true}){
                    window.Fold(folded);window.StyleChanged();
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    Native.GetWindowRect(window.Hwnd,out var r);
                    int kind=GetWindowRgn(window.Hwnd,mask);
                    bool symmetric=kind==0;
                    if(kind!=0){
                        symmetric=PtInRegion(mask,r.W/2,0)&&PtInRegion(mask,r.W/2,r.H-1)
                            &&PtInRegion(mask,0,r.H/2)&&PtInRegion(mask,r.W-1,r.H/2)
                            &&!PtInRegion(mask,r.W,r.H/2)&&!PtInRegion(mask,r.W/2,r.H);
                        for(int y=0;y<Math.Min(r.H/2,64);y++)
                        for(int x=0;x<Math.Min(r.W/2,64);x++){
                            bool inside=PtInRegion(mask,x,y);
                            symmetric&=inside==PtInRegion(mask,r.W-1-x,y)&&inside==PtInRegion(mask,x,r.H-1-y)
                                &&inside==PtInRegion(mask,r.W-1-x,r.H-1-y);
                        }
                    }
                    var desc=$"半径 {radius}，{(folded?"收起":"展开")}，区域类型 {kind}";
                    expect(symmetric&&(kind==0||radius==0||!PtInRegion(mask,0,0))&&
                        shell.Clip is RectangleGeometry g&&g.RadiusX==Math.Min(radius,shell.ActualHeight/2),
                        "毛玻璃裁剪四边对称且不越界，"+desc);
                    SavePicture(shell,Path.Combine(output,$"edge-{radius}-{folded}.png"));
                }
            }
            tile.Opacity=0;window.StyleChanged();
            expect(GetWindowRgn(window.Hwnd,mask)==0,"全透明后已清除毛玻璃区域");
            tile.Opacity=3;window.StyleChanged();tile.Frosted=false;window.StyleChanged();
            expect(GetWindowRgn(window.Hwnd,mask)==0,"关闭毛玻璃后已清除原生区域");
        }finally{DeleteObject(mask);}
    }
    internal static int Start(Application app,string path) {
        var output=Path.GetFullPath(path);
        var work=Path.Combine(output,"case-"+Guid.NewGuid().ToString("N").Substring(0,8));
        Directory.CreateDirectory(work);Store.Dir=Path.Combine(work,"配置");
        TileFiles.LegacyRoot=Path.Combine(work,"旧格子");
        var log=Path.Combine(output,"verification.txt");
        File.WriteAllText(log,"栖格桌面 0.4.7    "+DateTime.Now+"\n");
        int failures=0;
        void Report(string line)=>File.AppendAllText(log,line+Environment.NewLine);
        void Expect(bool success,string name){Report((success?"PASS ":"FAIL ")+name);if(!success)failures++;}
        app.DispatcherUnhandledException+=(_,e)=>{Report(e.Exception.ToString());e.Handled=true;app.Shutdown(2);};
        app.Startup+=async (_,_)=>{
          try{
            var p=Profile.New();
            TileAlignment.Checks(Expect);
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
            Expect(!p.Assign(mapping,fn)&&Files.Visible(work).Contains(fn),"只读映射");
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
            using var manager=new Manager(null,true);
            FileChecks(manager,work,Expect);
            var settings=new Settings(manager);settings.Show();await Task.Delay(300);
            for(int i=0;i<=Settings.StylePage;i++){settings.Go(i);await Task.Delay(70);SavePicture((FrameworkElement)settings.Content,Path.Combine(output,"settings-"+i+".png"));}
            await SettingsChecks(settings,manager,output,Expect);
            var chosen=manager.Config.Tiles[1];settings.Go(Settings.StylePage,chosen);settings.UpdateLayout();
            var sliders=Children<Slider>(settings).ToArray();
            sliders.Single(s=>s.Maximum==32).Value=27;sliders.Single(s=>s.Maximum==100).Value=42;
            Children<Button>(settings).First(b=>b.ToolTip?.ToString()?.Contains("湖蓝")==true).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Store.Save(manager.Config);var styled=Store.Load();
            Expect(styled.Tiles[1].ColorHex==Tones[4]&&styled.Tiles[1].Radius==27&&styled.Tiles[1].Opacity==58&&styled.RadiusOf(styled.Tiles[0])==12,"外观页色块和两条滑动条仅修改选中格子，重载保持");
            styled.Style(null,opacity:70);
            Expect(styled.Tiles.All(t=>styled.OpacityOf(t)==70)&&styled.Tiles[1].Radius==27,"统一调整透明度保留独立圆角");
            SavePicture((FrameworkElement)settings.Content,Path.Combine(output,"appearance.png"));
            settings.Close();
            var standalone=new Tile{Title="文件测试",Width=310,Height=190,Auto=false,Paths=new(){fn}};
            var real=new TileWindow(standalone,manager.Config,manager,staged:true);
            real.Show();real.Place();await Task.Delay(120);
            var desktop=Native.DesktopHost();
            Expect(Native.ArrangeDesktop(desktop,new List<nint>{real.Hwnd},out var zError)&&Native.GetWindow(desktop,3)==real.Hwnd,$"窗格直接位于桌面上方，错误 {zError}");
            Expect(real.Staged&&real.IsVisible&&Native.IsWindowVisible(real.Hwnd)&&real.Opacity==0&&
                !real.IsHitTestVisible&&!standalone.Folded,"接管前窗格已定位，暂不绘制、不接收输入");
            real.Reveal();await Task.Delay(140);
            Expect(!real.Staged&&real.Opacity==1&&real.IsHitTestVisible,"接管后窗格可见并接受输入");
            Expect(!Native.ArrangeDesktop(0,new List<nint>{real.Hwnd},out _),"缺少桌面窗口时不将图标置顶");
            await manager.CheckLayerRetry(fn,real.Hwnd,Expect);
            var visual=(Grid)((Border)real.Content).Child;
            var viewer=(ScrollViewer)((Border)visual.Children[1]).Child;
            var entries=(WrapPanel)viewer.Content;
            Expect(entries.Children.Count==1&&((Border)entries.Children[0]).ToolTip?.ToString()==fn,"普通格子显示测试目录文件");
            Expect(viewer.ScrollableHeight==0&&!Children<ScrollBar>(viewer).Any(b=>b.IsVisible),"内容未超出格子时隐藏滚动条");
            var image=(Image)((Grid)((StackPanel)((Border)entries.Children[0]).Child).Children[0]).Children[1];
            for(int i=0;i<15&&image.Source==null;i++)await Task.Delay(100);
            Expect(image.Source!=null,"从系统图像列表读取原始图标，图源宽度 "+(image.Source as BitmapSource)?.PixelWidth);
            Expect(Math.Abs(image.ActualWidth*VisualTreeHelper.GetDpi(real).DpiScaleX-manager.DesktopIconPixels)<1.1,"格内图标保持桌面像素尺寸");
            var label=Children<TextBlock>(real).First(c=>c.Text==standalone.Title);
            Expect(Math.Abs(label.TranslatePoint(new(label.ActualWidth/2,0),real).X-real.ActualWidth/2)<1.5,"标题以格子中心线对齐");
            real.BeginEdit();var editor=Children<TextBox>(real).Single();editor.Text="新名字";real.EndEdit(true);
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
            real.Close();
            await ScrollChecks(manager,work,output,Expect);
            manager.Start(false);await Task.Delay(300);
            Expect(manager.Settings==null||manager.Conflict,"普通启动不弹设置中心");
            manager.ShowSettings();
            Expect(manager.Settings?.IsVisible==true&&manager.Settings.ShowInTaskbar,"设置中心显示任务栏图标");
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


// This partial class is excluded from release builds. Exercise the real
// failure path without acquiring a lease or modifying Explorer's icon flags.
internal sealed partial class Manager {
    internal async Task CheckLayerRetry(string path,nint tile,Action<bool,string> expect){
        if(!Preview||testingDesktop||Complete)throw new InvalidOperationException();
        host=Native.DesktopHost();
        var area=Forms.Screen.PrimaryScreen!.WorkingArea;
        var glyph=new DesktopGlyph(path,"重试",area.X+110,area.Y+110);
        var icon=NewIcon(glyph);
        int count=IconCreations;
        try{
            snapshot=new[]{glyph};
            loose.Add(path,icon);icon.Show();icon.Place(glyph);
            var handle=icon.Hwnd;
            var order=new List<nint>{tile,handle};
            expect(Native.ArrangeDesktop(host,order,out _)&&Native.GetWindow(host,3)==handle&&
                Native.GetWindow(handle,3)==tile,"新增图标位于窗格和桌面之间");
            expect(Native.ArrangeDesktop(host,order,out _)&&Native.GetWindow(host,3)==handle&&
                Native.GetWindow(handle,3)==tile,"重复核对保持现有窗格和图标层级");
            foreach(int wait in new[]{40,100,220}){
                HandleLayerFailure(1400);
                expect(!fallback&&!Complete&&layerRetry.IsEnabled&&layerRetry.Interval.TotalMilliseconds==wait&&
                    !loose.ContainsKey(path)&&parked[path].Hwnd==handle&&!icon.IsVisible,
                    "模拟定位失败，保留原生桌面并复用暂存窗口，重试间隔 "+wait+" ms");
                // Preview deliberately skips actual handover. Reinsert the
                // same icon for the next attempt just as SyncVirtual does.
                if(wait==40){
                    await Task.Delay(120);
                    expect(!layerRetry.IsEnabled,"调度器自动触发局部重试");
                }else layerRetry.Stop();
                parked.Remove(path);loose.Add(path,icon);icon.Show();
            }
            expect(LayerRetryMs(layerAttempts)==0&&IconCreations==count,"连续失败有上限，重试没有重建窗口");
            HandleLayerFailure(1400);
            expect(fallback&&!Complete&&!layerRetry.IsEnabled&&loose.Count==0&&parked.Count==0&&icon.Hwnd==0,
                "持续失败时停止局部重试并关闭替代图标，保留系统桌面");
            layerRetry.Start();CancelWarmup();
            expect(!layerRetry.IsEnabled&&layerAttempts==0,"桌面变化后旧重试任务失效");
        }finally{
            RestoreIcons();host=0;fallback=false;failures=0;IconWarning=null;
        }
    }
}
