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
        var work=Path.Combine(output,"case-"+Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(work);Store.Dir=Path.Combine(work,"配置");
        TileFiles.LegacyRoot=Path.Combine(work,"旧格子");
        var log=Path.Combine(output,"verification.txt");
        File.WriteAllText(log,"栖格桌面 0.4.0    "+DateTime.Now+"\n");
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
            var lab=new Lab(true);lab.Show();await Task.Delay(380);lab.InitTiles();await Task.Delay(200);
            Expect(lab.Tiles.Count==2,"两个独立格子窗口");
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
