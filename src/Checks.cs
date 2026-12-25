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
        expect(button is {IsVisible:true,IsEnabled:true}&&AutomationProperties.GetName(button)=="锁定位置和大小"&&
               button.TranslatePoint(new(button.ActualWidth,0),window).X<window.ActualWidth/2&&!tile.Locked&&resize.IsVisible,
               "标题栏左侧显示可点击的开锁按钮");
        if(button==null)return;
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));window.UpdateLayout();
        expect(tile.Locked&&AutomationProperties.GetName(button)=="解锁位置和大小"&&!resize.IsVisible&&CenteredHeader(window),
               "点击锁定后隐藏缩放手柄，标题居中且无数字");
        SavePicture((Border)window.Content,Path.Combine(output,"locked-tile.png"));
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
            expect(restored.Tile.Locked&&!handle.IsVisible&&control is {IsVisible:true}&&AutomationProperties.GetName(control)=="解锁位置和大小",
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
    static void SaveLab(Lab lab,string path){
        var root=(FrameworkElement)lab.Content;
        var visual=new DrawingVisual();
        var zero=root.PointToScreen(new(0,0));var dpi=VisualTreeHelper.GetDpi(root);
        using(var g=visual.RenderOpen()){
            g.DrawRectangle(new VisualBrush(root),null,new Rect(0,0,root.ActualWidth,root.ActualHeight));
            foreach(var win in lab.Tiles){
                var tile=(FrameworkElement)win.Content;
                var loc=tile.PointToScreen(new(0,0))-zero;
                g.DrawRectangle(new VisualBrush(tile),null,new Rect(loc.X/dpi.DpiScaleX,loc.Y/dpi.DpiScaleY,tile.ActualWidth,tile.ActualHeight));
            }
        }
        var img=new RenderTargetBitmap((int)root.ActualWidth,(int)root.ActualHeight,96,96,PixelFormats.Pbgra32);
        img.Render(visual);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(img));using var f=File.Create(path);png.Save(f);
    }
    internal static int Start(Application app,string path) {
        var output=Path.GetFullPath(path);
        var work=Path.Combine(output,"case-"+Guid.NewGuid().ToString("N").Substring(0,8));
        Directory.CreateDirectory(work);Store.Dir=Path.Combine(work,"配置");
        TileFiles.LegacyRoot=Path.Combine(work,"旧格子");
        var log=Path.Combine(output,"verification.txt");
        File.WriteAllText(log,"栖格桌面 0.4.2    "+DateTime.Now+"\n");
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
            var real=new TileWindow(standalone,manager.Config,manager);
            real.Show();real.Place();await Task.Delay(260);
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
            Expect(border.CornerRadius.TopLeft==28&&((SolidColorBrush)border.Background).Color.A==156&&label.Foreground==B("#132B3C")&&image.Opacity==1,"实时圆角和背景透明度，浅色背景用深色标题");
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
            real.Close();
            await ScrollChecks(manager,work,output,Expect);
            var lab=new Lab(true);lab.Show();await Task.Delay(380);lab.InitTiles();await Task.Delay(200);
            Expect(lab.Tiles.Count==2,"两个独立格子窗口");
            Expect(lab.Tiles.All(CenteredHeader),"模拟格子展开和收起时标题均居中且无数量");
            SaveLab(lab,Path.Combine(output,"lab.png"));
            SavePicture((FrameworkElement)lab.Tiles[0].Content,Path.Combine(output,"tile.png"));
            var left=lab.Tiles[0];
            var autoModel=new Profile{AutoFold=true,CloseMs=220};
            var transient=new TileWindow(new Tile{Title="自动收起测试",Width=270,Height=184},autoModel,null,lab){Owner=lab};
            transient.Show();Native.GetCursorPos(out var mouse);transient.MoveRaw(mouse.X<800?1000:100,90);transient.Refresh();
            await Task.Delay(620);
            Native.GetWindowRect(transient.Hwnd,out var autoBounds);
            Expect(transient.Tile.Folded&&Math.Abs(autoBounds.H-44*VisualTreeHelper.GetDpi(transient).DpiScaleY)<3,"无人操作时延时自动收起");
            transient.Close();
            Native.GetWindowRect(left.Hwnd,out var full);left.Fold(true);await Task.Delay(180);
            Native.GetWindowRect(left.Hwnd,out var folded);
            Expect(full.H>folded.H&&Math.Abs(folded.H-44*VisualTreeHelper.GetDpi(left).DpiScaleY)<3,"实际窗口高度 "+full.H+" -> "+folded.H);
            left.Fold(false);await Task.Delay(150);
            foreach(var screen in Forms.Screen.AllScreens){
                var wa=screen.WorkingArea;
                Native.SetWindowPos(Native.Handle(lab),0,wa.X+15,wa.Y+15,0,0,0x15);
                await Task.Delay(380);lab.ArrangeTiles();
                if(lab.Area(out var scene)){
                    var sample=new Native.Pt(scene.L+scene.W/2,scene.T+scene.H/2);
                    if(Native.WindowFromPoint(sample)!=Native.Handle(lab)){
                        Report("模拟窗口中心被其他窗口遮挡，本次仅将模拟器前置后再测试。");
                        lab.Topmost=true;
                        foreach(var tile in lab.Tiles)tile.Topmost=true;
                        await Task.Delay(300);
                    }
                }
                var result=await lab.Probe();
                Expect(lab.MessageHits==200,"空白与收起后窗口消息逐次核对 "+lab.MessageHits+"/200");
                Report("screen "+screen.DeviceName+" "+wa+"   window "+Forms.Screen.FromHandle(Native.Handle(lab)).DeviceName);
                Expect(Forms.Screen.FromHandle(Native.Handle(lab)).DeviceName==screen.DeviceName&&result==(100,100,100),"真实窗口归属，空白区/收起后/展开时 "+result);
                await WallpaperChecks.Run(lab,Expect);
            }
            await Task.Delay(180);
            var handle=Native.Handle(lab);
            int sent=0;
            if(lab.Area(out var area)){
                // Deliver solely to this test process and only where USER32 resolves the paper.
                // No system input or cursor repositioning.
                for(int i=0;i<100;i++){
                    var point=new Native.Pt(area.L+area.W/2+i%10,area.T+area.H/2+i/10);
                    if(Native.WindowFromPoint(point)!=handle)continue;
                    if(!Native.ScreenToClient(handle,ref point))continue;
                    nint pos=(point.Y<<16)|(point.X&0xffff);
                    Native.SendMessage(handle,0x200,0,pos);
                    Native.SendMessage(handle,0x201,1,pos);
                    Native.SendMessage(handle,0x202,0,pos);
                    sent++;
                    if(i%10==0)await Task.Delay(5);
                }
            }
            Expect(sent==100&&lab.Down==100&&lab.Up==100&&lab.Clicks==100,"消息测试："+sent+" 次定向到本进程，模拟器按下 "+lab.Down+"，抬起 "+lab.Up+"，点击 "+lab.Clicks);
            lab.Down=lab.Up=lab.Clicks=lab.Doubles=lab.Drags=lab.GridClicks=0;
            for(int j=0;j<100;j++){lab.Pressed(new Point(150+j,270),1);lab.Released(new Point(150+j,270));}
            lab.Pressed(new Point(200,260),2);lab.Released(new Point(200,260));lab.Inside();
            lab.Pressed(new Point(100,110),1);lab.Moved(new Point(200,200));lab.Released(new Point(200,200));
            Expect(lab.Down==102&&lab.Up==102&&lab.Clicks==101&&lab.Doubles==1&&lab.Drags==1&&lab.GridClicks==1,"点击、双击、拖动与格内计数逻辑（直接调用处理函数）");
            lab.Close();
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
