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
            try{expect(ShellMenu.Build(selection,0,default)>0,name);}
            catch(Exception ex){expect(false,$"{name} 0x{ex.HResult:X8} {ex.Message}");}
        }
        CheckMenu(new[]{doc,link},"格内多项原生菜单覆盖同目录的文件和快捷方式");
        CheckMenu(new[]{doc,elsewhere},"格内多项原生菜单覆盖跨目录的同名文件");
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
            if(page==1){
                var options=Children<ComboBox>(content).ToDictionary(AutomationProperties.GetName);
                var mode=options["桌面图标自动排序"];
                var order=options["桌面图标排序方向"];
                expect(mode.SelectedIndex==0&&!order.IsEnabled,"默认沿用 Windows 排列，未强制桌面图标排序");
                mode.SelectedItem="名称";
                expect(manager.Config.DesktopSort=="name"&&order.IsEnabled&&order.SelectedIndex==0,"名称默认升序");
                mode.SelectedItem="大小";
                expect(manager.Config.DesktopSort=="size"&&manager.Config.DesktopSortDescending,"大小默认降序");
                order.SelectedItem="升序";
                Store.Save(manager.Config);
                var loaded=Store.Load();
                expect(loaded.DesktopSort=="size"&&!loaded.DesktopSortDescending&&loaded.Tiles.All(t=>t.Sort==0),
                    "桌面排序方式和方向独立持久保存，不改格内顺序");
                mode.SelectedItem="修改时间";
                expect(manager.Config.DesktopSort=="modified"&&manager.Config.DesktopSortDescending,"修改时间默认最新在前");
                mode.SelectedIndex=0;
                expect(!manager.Config.SortsDesktop&&!order.IsEnabled,"切回跟随 Windows 取消自动排序");
            }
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
    static void SortChecks(string work,Action<bool,string> expect){
        var old=Profile.New();
        old.DesktopSort="unexpected";old.DesktopSortDescending=true;old.Normalize();
        expect(!old.SortsDesktop&&!old.DesktopSortDescending,"未知排序模式安全回到系统布局");
        var folder=Directory.CreateDirectory(Path.Combine(work,"排列")).FullName;
        var pc=new DesktopGlyph(DesktopOrder.Computer,"ZZZ（已重命名）",-170,2);
        var data=new[]{("项目10",5,2),("项目2",9,1),("项目3",1,3)};
        var items=data.Select(file=>{
            var name=file.Item1+".txt";var path=Path.Combine(file.Item2==9?work:folder,name);
            File.WriteAllBytes(path,new byte[file.Item2]);
            File.SetLastWriteTimeUtc(path,new DateTime(2023,5,file.Item3,8,0,0,DateTimeKind.Utc));
            return new DesktopGlyph(path,name,16,2);
        }).Append(pc).ToArray();
        foreach(var test in new[]{("name",new[]{1,2,0}),("size",new[]{2,0,1}),("modified",new[]{1,0,2})}){
            foreach(bool desc in new[]{false,true}){
                var expected=new[]{pc}.Concat((desc?Enumerable.Reverse(test.Item2):test.Item2).Select(i=>items[i])).ToArray();
                var sorted=DesktopOrder.Sort(items,test.Item1,desc);
                expect(sorted.SequenceEqual(expected),$"桌面排序 {test.Item1} {(desc?"降序":"升序")}，此电脑固定第一");
            }
        }
        var order=DesktopOrder.Sort(items,"name",false);
        var ungrouped=Manager.Remainder(order,new(StringComparer.OrdinalIgnoreCase){pc.Path,items[2].Path});
        expect(ungrouped.SequenceEqual(new[]{items[1],items[0]}),"此电脑已入格时不重新显示，保留未分组项目的自然排序");
        var areas=new[]{new System.Drawing.Rectangle(0,0,93,244),new System.Drawing.Rectangle(-186,0,186,244)};
        var m=DesktopMetrics.FromShell(48,120,93,122,4);
        var packed=DesktopGrid.Pack(m,areas,items,order,new[]{new System.Drawing.Rectangle(0,120,90,100)});
        expect(packed[0]==(pc with{X=16,Y=2})&&packed[1].X==-170&&packed[1].Y==2&&
            packed[2].X==-170&&packed[2].Y==124&&packed[3].X==-77&&packed[3].Y==2,
            "桌面排序优先主屏，跳过窗格后在负坐标副屏按列补位");
        expect(DesktopGrid.Pack(m,areas.Take(1),items,order,Array.Empty<System.Drawing.Rectangle>()).SequenceEqual(order),
            "桌面全部排满时使用完整原生位置，避免部分重排覆盖");
        File.WriteAllBytes(items[0].Path,new byte[32]);
        expect(DesktopOrder.Sort(items,"size",true)[1]==items[0]&&DesktopOrder.Sort(items,"modified",true)[1]==items[0],
            "跨目录读取文件大小和修改时间，修改后重新排位");
        File.WriteAllBytes(items[0].Path,new byte[9]);
        expect(DesktopOrder.Sort(items,"size",true)[1]==items[1],"大小相同时按自然名称确定先后");
        var duplicate=new DesktopGlyph(Path.Combine(work,"此电脑.lnk"),"此电脑",0,0);
        expect(DesktopOrder.Sort(new[]{duplicate,pc},"name",true)[0]==pc,"同名快捷方式不替代真正的此电脑");
    }
    internal static int Start(Application app,string path) {
        var output=Path.GetFullPath(path);
        var work=Path.Combine(output,"case-"+Guid.NewGuid().ToString("N").Substring(0,8));
        Directory.CreateDirectory(work);Store.Dir=Path.Combine(work,"配置");
        TileFiles.LegacyRoot=Path.Combine(work,"旧格子");
        var log=Path.Combine(output,"verification.txt");
        File.WriteAllText(log,"栖格桌面 0.4.15    "+DateTime.Now+"\n");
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
            GridChecks(Expect);
            SortChecks(work,Expect);
            var forward=Manager.SelectionArea(new(-106,-80),new(43,76));
            Expect(forward==Manager.SelectionArea(new(43,76),new(-106,-80))&&forward.Contains(-106,-80)&&forward.Contains(43,76),
                "框选正向和反向含首尾像素，跨越双屏负坐标");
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
            using var manager=new Manager(null,true);
            FileChecks(manager,work,Expect);
            var settings=new Settings(manager);settings.Show();await Task.Delay(300);
            for(int i=0;i<=Settings.StylePage;i++){settings.Go(i);await Task.Delay(70);SavePicture((FrameworkElement)settings.Content,Path.Combine(output,"settings-"+i+".png"));}
            await SettingsChecks(settings,manager,output,Expect);
            var chosen=manager.Config.Tiles[1];settings.Go(Settings.StylePage,chosen);settings.UpdateLayout();
            var sliders=Children<Slider>(settings).ToArray();
            sliders.Single(s=>s.Maximum==32).Value=27;sliders.Single(s=>s.Maximum==100).Value=42;
            {
                var transparency=sliders.Single(s=>s.Maximum==100);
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
            Expect(styled.Tiles[1].ColorHex==Tones[4]&&styled.Tiles[1].Radius==27&&styled.Tiles[1].Opacity==58&&styled.RadiusOf(styled.Tiles[0])==12,"外观页色块和两条滑动条仅修改选中格子，重载保持");
            styled.Style(null,opacity:70);
            Expect(styled.Tiles.All(t=>styled.OpacityOf(t)==70)&&styled.Tiles[1].Radius==27,"统一调整透明度保留独立圆角");
            SavePicture((FrameworkElement)settings.Content,Path.Combine(output,"appearance.png"));
            settings.Close();
            manager.CheckDeletedReferences(work,Expect);
            using(var changes=new Manager(null,true))changes.CheckFileChanges(work,Expect);
            manager.CheckGroupDrop(Expect);
            Expect(Manager.OpenOnClick(2,ModifierKeys.None)&&!Manager.OpenOnClick(1,ModifierKeys.None)&&
                !Manager.OpenOnClick(2,ModifierKeys.Shift)&&!Manager.OpenOnClick(2,ModifierKeys.Control),
                "修饰键多选不会误触双击打开");
            manager.LoadTestMetrics();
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
            await CommandDialogs(real,work,output,Expect);
            var visual=(Grid)((Border)real.Content).Child;
            var viewer=(ScrollViewer)((Border)visual.Children[1]).Child;
            var entries=(WrapPanel)viewer.Content;
            Expect(entries.Children.Count==1&&((Border)entries.Children[0]).ToolTip?.ToString()==fn,"普通格子显示测试目录文件");
            Expect(viewer.ScrollableHeight==0&&!Children<ScrollBar>(viewer).Any(b=>b.IsVisible),"内容未超出格子时隐藏滚动条");
            var image=(Image)((Grid)((StackPanel)((Border)entries.Children[0]).Child).Children[0]).Children[1];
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
                var entry=Children<IconCard>(mapped).First();
                entry.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){
                    RoutedEvent=UIElement.MouseLeftButtonDownEvent});
                entry.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){
                    RoutedEvent=UIElement.MouseLeftButtonUpEvent});
                Expect(entry.Marked&&!mapped.AllowDrop&&mapped.SelectedPaths().Single()==entry.Path,"映射格内选择保留，不接受拖放");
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
    internal void CheckGroupDrop(Action<bool,string> expect){
        var area=Forms.Screen.AllScreens.Last().WorkingArea;
        var native=new[]{new DesktopGlyph("a","A",area.Left+12,area.Top+4),
            new DesktopGlyph("b","B",area.Left+12,area.Top+102),
            new DesktopGlyph("c","C",area.Left+12,area.Top+200)};
        var center=new Native.Pt(area.Left+area.Width/2,area.Top+area.Height/2);
        DesktopLayout=DesktopMetrics.Default;
        int half=DesktopIconPixels/2;
        var top=native[0];
        dropped["a"]=new System.Drawing.Point(int.MinValue/2,int.MinValue/2);
        dropped["b"]=new System.Drawing.Point(top.X+half,top.Y+half);
        PrioritizeDrop("b",new[]{"a","b"});
        var moved=ArrangeIcons(native,native);
        expect(moved[1].X==top.X&&moved[1].Y==top.Y&&moved.Select(g=>(g.X,g.Y)).Distinct().Count()==3&&moved[2]==native[2],
            "多选移到屏幕边缘时越界成员不会抢占抓取项的落点");
        ClearDrops();
        foreach(bool snap in new[]{false,true}){
            DesktopLayout=DesktopMetrics.Default with{Snap=snap,Auto=false};
            QueueDrop("b",new[]{"a","b","c"},center);
            var result=ArrangeIcons(native,native);
            long Distance(DesktopGlyph g){
                long dx=g.X+24-center.X,dy=g.Y+24-center.Y;
                return dx*dx+dy*dy;
            }
            expect(result.Select(g=>(g.X,g.Y)).Distinct().Count()==3&&result.All(g=>area.Contains(g.X,g.Y)&&Distance(g)<200*200)
                &&Distance(result[1])==result.Min(Distance),"批量拖回靠近落点且优先放置抓取项，网格吸附 "+snap);
            expect(result.SequenceEqual(ArrangeIcons(native,native)),"批量拖回后重新排列位置稳定，网格吸附 "+snap);
            ClearDrops();
        }
    }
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
            var card=(IconCard)icon.Content;
            PressIcon(path,ModifierKeys.None);
            expect(icon.Marked&&card.CornerRadius.TopLeft==7&&card.Background==B("#28FFFFFF"),"桌面图标高亮与格内一致，单层半透明圆角");
            ClearSelection();
            card.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){
                RoutedEvent=UIElement.MouseLeftButtonDownEvent});
            card.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){
                RoutedEvent=UIElement.MouseLeftButtonUpEvent});
            expect(icon.IsActive&&card.IsKeyboardFocused&&icon.Marked&&!card.IsMouseCaptured,
                "散放图标模拟完整单击后获得键盘焦点并释放鼠标");
            expect(IsDesktopWindow(host)&&IsDesktopWindow(Native.GetShellWindow())&&!IsDesktopWindow(icon.Hwnd)&&
                !IsDesktopWindow(tile)&&!IsDesktopWindow(0),"桌面键盘判定排除格子和图标窗口");
            BeginSelection(new Native.Pt(area.X,area.Y),ModifierKeys.None);
            EndSelection(true,true);
            FreshDesktopDelete(true,false);
            expect(icon.Marked&&FreshDesktopDelete(true,true)&&!FreshDesktopDelete(true,true),
                "Esc 恢复框选后接受首次 Delete，按住不重复");
            FreshDesktopDelete(true,false);
            expect(!FreshDesktopDelete(false,true)&&!FreshDesktopDelete(true,true),
                "切换到其他应用后不再处理旧框选的 Delete");
            ClearSelection();
            string[] request=Array.Empty<string>();
            CheckDeleteRequest=paths=>request=paths;
            try{
                var none=TestDeleteKey(card);
                expect(!none.Handled&&request.Length==0,"未选择时按 Delete 不会补选鼠标下的项目");
                PressIcon(path,ModifierKeys.None);
                var key=TestDeleteKey(card);
                expect(key.Handled&&request.SequenceEqual(new[]{path}),"散放图标接收 Delete 并传递原路径");
                var cancel=RecycleBin.Confirmation(icon,request);
                cancel.ContentRendered+=(_,_)=>{
                    request=Array.Empty<string>();
                    var inactive=TestDeleteKey(card);
                    expect(!inactive.Handled&&request.Length==0,"删除确认框有焦点时，底层图标拒绝重复按键");
                    Checks.Children<Button>(cancel).Single(b=>b.IsCancel).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                };
                bool cancelled=cancel.ShowDialog()==false;
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                var again=TestDeleteKey(card);
                expect(cancelled&&icon.IsActive&&card.IsKeyboardFocused&&again.Handled&&
                    request.SequenceEqual(new[]{path})&&File.Exists(path),"取消确认后不必重新点击，焦点、选择和再次 Delete 有效");
                ClearSelection();
            }finally{CheckDeleteRequest=null;}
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
            expect(Native.IsDesktopTool(handle)&&Native.IsDesktopTool(tile),"隐藏再显示的图标与窗格均有 Alt+Tab 排除标记");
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
