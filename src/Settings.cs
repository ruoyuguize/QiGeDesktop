namespace QiGe;

internal sealed class Settings : Window {
    readonly Manager m;
    Profile C=>m.Config;
    readonly StackPanel nav=new(),body=new();
    readonly ScrollViewer pane;
    readonly TextBlock status=Txt("",12,Accent,true);
    readonly TextBlock heading=Txt("",24,Ink,true);
    internal const int StylePage=6;
    readonly string[] names={"桌面概览","格子与图标","壁纸交互","启动与菜单","查找文件","备份与恢复","格子外观"};
    readonly string[] icons={"\uE80F","\uECA5","\uE91B","\uE713","\uE721","\uE777","\uE790"};
    Tile? styling;
    int page;
    CancellationTokenSource? search;
    public Settings(Manager manager){
        m=manager;Base(this,"栖格桌面  /  设置中心",914,676);MinWidth=804;MinHeight=568;
        var root=new DockPanel{Background=B(BackgroundColor)};
        var logo=new Image {Source=BitmapDecoder.Create(new Uri("pack://application:,,,/qige.ico"),BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad).Frames.OrderByDescending(f=>f.PixelWidth).First(),Width=40,Height=40};
        RenderOptions.SetBitmapScalingMode(logo,BitmapScalingMode.HighQuality);
        var side=new DockPanel{LastChildFill=true,Width=194,Margin=new Thickness(0)};
        var brand=Row(logo,Stack(Txt("栖格桌面",18,Ink,true),Txt("设置中心    0.4",11.5,Muted)).Gap(left:12)).Gap(24,22,22);
        DockPanel.SetDock(brand,Dock.Top);side.Children.Add(brand);
        var close=Btn("退出并还原桌面",m.Quit).Gap(bottom:20,left:15,right:15);
        close.HorizontalContentAlignment=HorizontalAlignment.Center;
        var bot=Stack(Txt("右键格子可再次打开设置",11,Muted).Gap(bottom:12,left:22),close);
        DockPanel.SetDock(bot,Dock.Bottom);side.Children.Add(bot);
        side.Children.Add(nav);var box=Box(side,"#FCFEFF",0,0);
        DockPanel.SetDock(box,Dock.Left);root.Children.Add(box);
        var content=new DockPanel{Margin=M(30,24,30,16)};
        var top=Docked(heading,status).Gap(bottom:19);
        DockPanel.SetDock(top,Dock.Top);content.Children.Add(top);
        pane=new ScrollViewer{Content=body,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=M(0,0,6,0)};
        content.Children.Add(pane);root.Children.Add(content);Content=root;
        Closed+=(_,_)=>search?.Cancel();
        Go(0);
    }
    internal void Reload()=>Go(page,styling);
    internal void RefreshCounts(){if(page==0||page==1)Reload();}
    internal void Go(int idx,Tile? tile=null){
        styling=tile!=null&&C.Tiles.Contains(tile)?tile:null;
        search?.Cancel();page=idx;nav.Children.Clear();body.Children.Clear();
        foreach(int i in new[]{0,1,StylePage,2,3,4,5}){
            int id=i;var active=i==page;
            var item=Btn("",()=>Go(id));item.Padding=M(14,12,8,12);
            item.BorderThickness=new(0);item.Background=B(active?"#D9F0ED":"Transparent");
            item.Content=Row(Glyph(icons[i],16,active?Accent:Muted),Txt(names[i],14,active?Accent:Ink,active).Gap(left:13));
            item.HorizontalContentAlignment=HorizontalAlignment.Left;item.ToolTip=names[i];
            nav.Children.Add(item.Gap(bottom:6,left:12,right:12));
        }
        heading.Text=names[idx];
        status.Text=m.Preview?"独立演示":m.Conflict?"等待退出腾讯桌面整理":m.Paused?"已暂停":m.Complete?"虚拟分组":m.Hidden?"格子已隐藏":"保留原生图标";
        status.Foreground=B(m.Paused?"#976220":Accent);
        switch(idx){case 0:Home();break;case 1:Groups();break;case 2:Interaction();break;case 3:SystemOptions();break;case 4:Find();break;case StylePage:Appearance();break;default:Backup();break;}
        pane.ScrollToTop();
    }
    void Add(FrameworkElement el,double gap=12){body.Children.Add(el.Gap(bottom:gap));}
    void Section(string s)=>Add(Txt(s,15,Ink,true).Gap(6),9);
    Border Card(UIElement el)=>Box(el,"White",12,17,"#DBE6EC");
    static FrameworkElement Info(string title,string sub)=>Stack(Txt(title,14.5,Ink,true),Txt(sub,12,Muted).Gap(5)).Gap(right:12);
    void ActionRow(string title,string sub,FrameworkElement action)=>Add(Card(Docked(Info(title,sub),action)),9);
    void ToggleRow(string title,string sub,bool val,Action<bool> change)=>ActionRow(title,sub,Switch(title,val,change));
    static StackPanel Actions(params Button[] buttons){
        foreach(var b in buttons)b.Gap(right:8);return Row(buttons);
    }
    void Home(){
        var welcome=Stack(Txt(m.Conflict?"等待退出腾讯桌面整理":m.Paused?"桌面整理已暂停":"虚拟格子",20,"White",true),
            Txt(m.Conflict?"退出腾讯桌面整理后，点击下方的恢复整理。":"拖入只改变分组，原路径不变。拖回桌面空白处解除分组。单击标题改名。",13,"#D5E6F0").Gap(9,18),
            Actions(Btn("打开壁纸交互测试",()=>Native.Launch("--lab"),true),Btn(m.Paused?"恢复整理":"暂停并还原图标",m.Pause)));
        var banner=Box(welcome,"#173850",15,21);
        banner.Background=new LinearGradientBrush(B("#17334F").Color,B("#18515C").Color,20);Add(banner,17);
        var counts=Docked(Txt("我的格子   "+C.Tiles.Count,16,Ink,true),Actions(Btn("格子外观",()=>Go(StylePage)),Btn("管理格子",()=>Go(1)),Btn("新建格子",()=>m.Create(false),true)));Add(counts);
        var tiles=new UniformGrid{Columns=2};
        foreach(var t in C.Tiles.Take(4)){
            var badge=Box(Glyph(t.Mapped?"\uE8B7":"\uECA5",18,OnColor(C.ColorOf(t))),C.ColorOf(t),9,11);
            badge.VerticalAlignment=VerticalAlignment.Center;
            var text=Txt(t.Title,14,Ink,true);text.TextWrapping=TextWrapping.NoWrap;text.TextTrimming=TextTrimming.CharacterEllipsis;
            var detail=new DockPanel();DockPanel.SetDock(badge,Dock.Left);detail.Children.Add(badge);
            detail.Children.Add(Stack(text,Txt((t.Mapped?"目录映射":m.Paths(t,out _).Length+" 个项目")+"    "+(t.Folded?"已收起":"展开"),12,Muted).Gap(4)).Gap(left:12));
            var card=Card(detail).Gap(bottom:8,right:7);
            card.Cursor=Cursors.Hand;card.ToolTip="修改这个格子的外观";
            card.MouseLeftButtonUp+=(_,_)=>Go(StylePage,t);
            tiles.Children.Add(card);
        }
        if(C.Tiles.Count>0)Add(tiles,6);
        ActionRow("一键整理","按格子规则进行分类，先预览再应用。仅添加引用，不移动文件。",Btn("预览分类",m.Arrange));
        ToggleRow("隐藏桌面上的重复图标",m.IconWarning??"有桌面项目入格时，未分组图标在原位独立显示。关闭后保留系统图标。",C.HideGroupedIcons&&m.IconWarning==null,m.GroupIcons);
    }
    void Groups(){
        ToggleRow("拖动格子自动对齐","靠近其他格子的边缘、中心线或屏幕边缘时吸附。按住 Alt 可自由移动。",C.SnapTiles,on=>{C.SnapTiles=on;m.Changed();});
        Add(Actions(Btn("新建格子",()=>m.Create(false),true),Btn("映射文件夹",()=>m.Create(true)),Btn("分类预览",m.Arrange),Btn("撤销上次整理",m.Undo)));
        ((Button)((StackPanel)body.Children[1]).Children[3]).IsEnabled=File.Exists(Store.Last);
        ToggleRow("隐藏快捷方式小箭头","只影响格子内的图标。系统桌面和资源管理器保持原样。",C.ArrowsOff,on=>{C.ArrowsOff=on;Apply();});
        ToggleRow("新项目自动分类","仅对新出现的桌面文件应用分组规则。原路径保持不变。",C.SortNewDesktop,on=>{C.SortNewDesktop=on;C.AutoSort=on;m.Changed();});
        ActionRow("图标尺寸","默认跟随系统桌面，拖放时不修改文件内容。",Choice(new[]{"跟随桌面","小","中","大"},C.FollowDesktopSize?0:C.IconSize<30?1:C.IconSize>39?3:2,i=>{
            C.FollowDesktopSize=i==0;if(i>0)C.IconSize=new[]{26,34,44}[i-1];Apply();
        }));
        Section("格子列表");
        foreach(var t in C.Tiles){
            var sub=t.Mapped?t.Folder:m.Paths(t,out _).Length+" 项    "+(t.Rules.Length>0?t.Rules:"未设置规则");
            var ops=Actions(Btn("外观",()=>Go(StylePage,t)),Btn("改名",()=>m.Rename(t)),Btn(t.Mapped?"打开":"规则",()=>{
                if(t.Mapped){Native.Open(t.Folder);return;}
                var s=InputName(this,t.Title+" 的分类规则",t.Rules,"用逗号分隔。可输入 *.pdf、*.lnk、项目* 或 文件夹。留空后仅手动添加。");
                if(s!=null){t.Rules=s;m.Changed();Reload();}
            }),Btn("移除",()=>m.Remove(t)));
            ActionRow(t.Title,sub,ops);
        }
    }
    void Apply(){m.Changed();foreach(var w in m.Windows)w.Refresh();}
    ComboBox Choice(string[] labels,int index,Action<int> change){
        var combo=new ComboBox{ItemsSource=labels,SelectedIndex=Math.Max(0,index),Padding=new Thickness(8,5,8,5),MinWidth=84,VerticalAlignment=VerticalAlignment.Center};
        combo.SelectionChanged+=(_,_)=>{if(combo.SelectedIndex>=0)Run(()=>change(combo.SelectedIndex));};return combo.Gap(left:8);
    }
    void Appearance(){
        Tile? target=styling;
        var selector=Choice(new[]{"全部格子"}.Concat(C.Tiles.Select(t=>t.Title)).ToArray(),
            target==null?0:C.Tiles.IndexOf(target)+1,i=>Go(StylePage,i==0?null:C.Tiles[i-1]));
        selector.Width=183;
        System.Windows.Automation.AutomationProperties.SetName(selector,"选择格子");
        string ColorValue()=>target==null?C.ColorHex??Tones[0]:C.ColorOf(target);
        int OpacityValue()=>target==null?C.Opacity:C.OpacityOf(target);
        int RadiusValue()=>target==null?C.Radius:C.RadiusOf(target);
        Add(Docked(Txt(target==null?"调整任意一项，将同步所有格子的这一项。":"仅修改所选格子，拖动时立即预览。",13,Muted),selector));
        var title=Txt(target?.Title??"常用工具",15,"White",true);
        title.TextAlignment=TextAlignment.Center;title.TextWrapping=TextWrapping.NoWrap;title.TextTrimming=TextTrimming.CharacterEllipsis;
        var dots=Glyph("\uE712",14,"White");dots.HorizontalAlignment=HorizontalAlignment.Right;
        var number=Txt("3",12,"White");
        var bar=new Grid{Height=34};bar.Children.Add(number);bar.Children.Add(title.Gap(left:32,right:32));bar.Children.Add(dots);
        var mock=Row();
        foreach(var (glyph,col) in new[]{("\uE8A5","#8DCDFF"),("\uE8B7","#FFCE79"),("\uEB9F","#80E1CB")}){
            var icon=Box(Glyph(glyph,19,Ink),col,8,8);mock.Children.Add(icon.Gap(left:14,right:14));
        }
        mock.HorizontalAlignment=HorizontalAlignment.Center;
        var sample=Box(Stack(bar,mock.Gap(9)),"Transparent",12,0,"#66FFFFFF");
        sample.Width=302;sample.Height=102;sample.Padding=M(15,4,15,10);
        var art=new Grid{Height=144};
        art.Background=new LinearGradientBrush(B("#143A55").Color,B("#6CC1B3").Color,25);
        var sun=new System.Windows.Shapes.Ellipse{Fill=B("#FBE4AB"),Width=56,Height=56,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top,Margin=M(0,17,46,0)};
        art.Children.Add(sun);
        foreach(var (path,fill) in new[]{("M0 79 Q80 12 188 65 T407 66 T660 45 V144 H0Z","#548BA1"),
            ("M0 69 Q114 45 221 100 T421 101 T660 80 V144 H0Z","#285978"),
            ("M0 96 Q72 83 176 124 T457 117 Q570 68 660 103 V144 H0Z","#163B55")}){
            var layer=new System.Windows.Shapes.Path{Data=Geometry.Parse(path),Fill=B(fill),Stretch=Stretch.Fill,VerticalAlignment=VerticalAlignment.Bottom};
            layer.Height=144-layer.Data.Bounds.Top;art.Children.Add(layer);
        }
        art.Children.Add(sample);art.SizeChanged+=(_,_)=>art.Clip=new RectangleGeometry(new Rect(art.RenderSize),13,13);
        Add(art);
        var palette=Row();
        var swatches=new List<Button>();
        var code=Txt("",12,Muted);code.FontFamily=new FontFamily("Consolas");
        void Paint(){
            string color=ColorValue();var alpha=OpacityValue();
            code.Text=color;
            sample.CornerRadius=new(RadiusValue());sample.Background=Tinted(color,alpha);
            sample.BorderBrush=alpha==0?Brushes.Transparent:B("#66FFFFFF");
            title.Foreground=dots.Foreground=number.Foreground=B(OnColor(color,alpha));
            for(int j=0;j<swatches.Count;j++)swatches[j].Content=Profile.Eq(color,Tones[j])?Glyph("\uE73E",14,"White"):null;
        }
        void ApplyColor(string hex){C.Style(target,color:hex);m.Restyle();Paint();}
        for(int i=0;i<Tones.Length;i++){
            var hex=Tones[i];
            var swatch=Btn("",()=>ApplyColor(hex));swatch.Width=swatch.Height=29;
            swatch.Padding=new(0);swatch.Background=B(hex);swatch.BorderThickness=new(0);
            swatch.ToolTip=ToneNames[i]+"    "+hex;
            System.Windows.Automation.AutomationProperties.SetName(swatch,ToneNames[i]);
            palette.Children.Add(swatch.Gap(right:7));swatches.Add(swatch);
        }
        var pick=Btn("自定义",()=>{
            using var dlg=new Forms.ColorDialog{FullOpen=true,Color=System.Drawing.ColorTranslator.FromHtml(ColorValue())};
            if(dlg.ShowDialog()==Forms.DialogResult.OK)ApplyColor($"#{dlg.Color.R:X2}{dlg.Color.G:X2}{dlg.Color.B:X2}");
        });
        var swatchRow=Docked(Stack(Txt("背景颜色",14,Ink,true),code.Gap(3)),Row(palette,pick.Gap(left:5)));
        Add(Card(swatchRow));
        FrameworkElement Adjustment(string name,int from,int to,int initial,string unit,Action<int> set){
            var caption=Txt(name,14,Ink,true);caption.Width=103;
            var value=Txt(initial+unit,14,Accent,true);value.Width=64;value.TextAlignment=TextAlignment.Right;
            var slider=RangeSlider(from,to,initial);
            System.Windows.Automation.AutomationProperties.SetName(slider,name);
            slider.ValueChanged+=(_,e)=>{var n=(int)Math.Round(e.NewValue);set(n);value.Text=n+unit;m.Restyle();Paint();};
            var row=new DockPanel();DockPanel.SetDock(caption,Dock.Left);DockPanel.SetDock(value,Dock.Right);
            row.Children.Add(caption);row.Children.Add(value);row.Children.Add(slider);
            return row;
        }
        var transparency=Adjustment("背景透明度",0,100,100-OpacityValue(),"%",v=>C.Style(target,opacity:100-v));
        var radius=Adjustment("圆角弧度",0,32,RadiusValue()," px",v=>C.Style(target,radius:v));
        Add(Card(Stack(transparency.Gap(4,22),radius.Gap(bottom:4))));
        Add(Docked(Txt("只调整背景透明度，文件图标和文字保持清晰。",12,Muted),
            Btn(target==null?"恢复默认外观":"跟随全局外观",()=>{C.Style(target,reset:true);m.Restyle();Reload();})));
        Paint();
    }
    void Interaction(){
        ToggleRow("隐藏桌面上的重复图标","只在图标位置创建小窗口，不覆盖壁纸空白区。遇到交互异常时可关闭。",C.HideGroupedIcons&&m.IconWarning==null,m.GroupIcons);
        if(m.IconWarning!=null)Add(Txt(m.IconWarning,12,"#9D5723"));
        ActionRow("先在测试窗口中检查","使用与真实桌面相同的格子窗口，检查点击计数、拖动和收起后的遮挡。",Btn("打开测试",()=>Native.Launch("--lab"),true));
        ToggleRow("鼠标移出后自动收起","锁定仅限制位置和大小。每个格子可在右键菜单内覆盖此设置。",C.AutoFold,on=>{C.AutoFold=on;Apply();});
        ActionRow("收起延时","拖放和打开菜单时暂停倒计时。",Choice(new[]{"300 毫秒","500 毫秒","800 毫秒","1.5 秒","3 秒"},Array.IndexOf(new[]{300,500,800,1500,3000},C.CloseMs),i=>{C.CloseMs=new[]{300,500,800,1500,3000}[i];Apply();}));
        var delays=new[]{0,60,100,150,300,500,800,C.OpenMs}.Distinct().Order().ToArray();
        ActionRow("悬停展开","从壁纸按住左键经过标题栏时不自动展开。",Choice(delays.Select(v=>v==0?"立即":v+" 毫秒").ToArray(),Array.IndexOf(delays,C.OpenMs),i=>{C.OpenMs=delays[i];m.Changed();}));
        var keys=new[]{"G","H","J","K","U","Y"};
        ActionRow("临时隐藏全部格子","再次按下快捷键恢复。"+(m.HotkeyOK?"当前快捷键可用。":"注册未生效，请改用其他组合。"),Choice(keys.Select(s=>"Ctrl + Alt + "+s).ToArray(),Array.IndexOf(keys,C.HotKey),i=>{C.HotKey=keys[i];m.RegisterKey();m.Changed();Reload();}));
        ActionRow("独立窗口模式","始终开启。格子以外不创建覆盖窗口，不拦截桌面双击。",Btn(m.Hidden?"显示全部":"临时隐藏",m.Toggle));
        Add(Txt("正式验收需运行 Wallpaper Engine，使用原壁纸进行对照。模拟测试不代表实际壁纸兼容性。",12,Muted));
    }
    void SystemOptions(){
        ToggleRow("开机自动启动","当前用户登录后自动显示格子，不打开设置中心。",Native.IsStartup,Native.Startup);
        ToggleRow("桌面右键菜单","运行期间显示设置和退出入口。Windows 11 请在桌面右键选择“显示更多选项”。",C.DesktopMenu,m.DesktopMenu);
        ActionRow("清除系统集成","移除这个版本注册的启动项和右键菜单。移动或删除软件前请先执行。",Btn("清除",()=>{Native.Startup(false);m.DesktopMenu(false);Reload();}));
        Add(Txt("日常运行没有任务栏或托盘图标。右键格子可打开设置中心或退出。再次运行栖格也能打开设置中心。",13,Muted));
    }
    void Find(){
        var q=new TextBox{Padding=new Thickness(9),VerticalContentAlignment=VerticalAlignment.Center,BorderBrush=B("#BDCED9"),MinHeight=39};
        var list=new ListBox{Height=300,Background=Brushes.White,BorderBrush=B(Faint),DisplayMemberPath="Display",HorizontalContentAlignment=HorizontalAlignment.Stretch};
        var note=Txt("输入文件名的一部分。仅搜索当前用户可访问的路径。",12,Muted);
        var scope=Choice(new[]{"桌面和格子","本机固定磁盘"},0,_=>{});
        async void Search(){
            if(string.IsNullOrWhiteSpace(q.Text))return;
            search?.Cancel();search=new();var cancel=search.Token;
            string text=q.Text.Trim();list.Items.Clear();note.Text="搜索中…";
            var folders=C.Tiles.Select(t=>(Folder:t.Folder,Paths:t.Paths.ToArray())).ToArray();
            bool disks=scope.SelectedIndex==1;
            try{
                var paths=await Task.Run(()=>{
                    IEnumerable<string> Local(){
                        foreach(var f in folders)foreach(var p in f.Paths)yield return p;
                        foreach(var dir in Files.Roots().Concat(folders.Select(t=>t.Folder).Where(f=>f.Length>0))){
                            string[] entries;
                            try{entries=Files.Visible(dir);}catch(IOException){continue;}catch(UnauthorizedAccessException){continue;}
                            foreach(var p in entries)yield return p;
                        }
                    }
                    return SearchFiles(Local(),disks,text,cancel);
                },cancel);
                if(cancel.IsCancellationRequested)return;
                foreach(var p in paths)list.Items.Add(new Result(p));
                note.Text=paths.Length>=300?"已返回前 300 项，请缩小搜索范围。":"找到 "+paths.Length+" 项";
            }catch(OperationCanceledException){}catch(Exception e){note.Text=e.Message;}
        }
        q.KeyDown+=(_,e)=>{if(e.Key==Key.Enter)Search();};
        list.MouseDoubleClick+=(_,_)=>{if(list.SelectedItem is Result item)Native.Open(item.Path);};
        var options=Row(scope,Btn("查找",Search,true).Gap(left:8),Btn("停止",()=>{search?.Cancel();note.Text="已停止";}).Gap(left:8));
        Add(Docked(q,options));Add(note);Add(list);
        Add(Actions(Btn("打开",()=>{if(list.SelectedItem is Result r)Native.Open(r.Path);}),Btn("所在位置",()=>{if(list.SelectedItem is Result r)Native.Reveal(r.Path);})));
        Add(Txt("磁盘查找按需遍历，跳过隐藏项、系统目录、重解析点和无权限路径。不会建立常驻索引。",12,Muted));q.Focus();
    }
    sealed record Result(string Path){public string Display=>Files.Title(Path)+"      "+Path;}
    internal static string[] SearchFiles(IEnumerable<string> source,bool disks,string q,CancellationToken token){
        var found=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var p in source)if(Files.Title(p).Contains(q,StringComparison.OrdinalIgnoreCase))found.Add(p);
        if(disks){
            var opt=new EnumerationOptions{RecurseSubdirectories=true,IgnoreInaccessible=true,AttributesToSkip=FileAttributes.Hidden|FileAttributes.System|FileAttributes.ReparsePoint};
            foreach(var d in DriveInfo.GetDrives().Where(d=>d.DriveType==DriveType.Fixed&&d.IsReady)){
                try{
                    foreach(string path in Directory.EnumerateFileSystemEntries(d.RootDirectory.FullName,"*",opt)){
                        token.ThrowIfCancellationRequested();
                        if(found.Count>=300)break;
                        if(Path.GetFileName(path).Contains(q,StringComparison.OrdinalIgnoreCase))found.Add(path);
                    }
                }catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }
        return found.Take(300).ToArray();
    }
    void Backup(){
        ActionRow("导出布局","保存格子、文件路径和外观设置，不复制文件内容。",Btn("导出",()=>{
            var d=new Microsoft.Win32.SaveFileDialog{Filter="布局文件|*.json",FileName="栖格布局.json"};
            if(d.ShowDialog(this)==true)Store.Save(C,d.FileName);
        }));
        ActionRow("导入布局","只导入可信的本地文件，替换前会备份现有布局。",Btn("导入",()=>{
            var d=new Microsoft.Win32.OpenFileDialog{Filter="布局文件|*.json"};
            if(d.ShowDialog(this)!=true)return;
            var next=Store.Read(d.FileName);
            if(Ask("是否导入 "+next.Tiles.Count+" 个格子？")){

                Store.Save(C,Store.Last);m.LoadLayout(next);
            }
        }));
        ActionRow("还原系统图标","关闭重复图标隐藏，保留文件分组。",Btn("恢复",()=>{m.GroupIcons(false);}));
        ActionRow("本地配置文件","布局与恢复信息仅保存在本机。",Btn("打开目录",()=>{Directory.CreateDirectory(Store.Dir);Native.Open(Store.Dir);}));
        if(Directory.Exists(TileFiles.LegacyRoot))ActionRow("旧版格子文件","0.2 版收纳的文件保留在原位置。",Btn("打开目录",()=>Native.Open(TileFiles.LegacyRoot)));
        Add(Txt("栖格桌面 0.4.0    Windows x64\n实验版本，尚未通过 Wallpaper Engine 实机验收。",13,Muted));
    }
}
