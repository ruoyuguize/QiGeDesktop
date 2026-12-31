namespace QiGe;

internal sealed partial class Settings : Window {
#if QIGE_INSTALLED
    const string VersionLabel="0.6.7";
    const string SettingsTitle="栖格桌面  /  设置中心";
#elif QIGE_VIRTUAL
    const string VersionLabel="0.6.7 测试版";
    const string SettingsTitle="栖格桌面 "+VersionLabel+"  /  设置中心";
#else
    const string VersionLabel="0.5.15";
    const string SettingsTitle="栖格桌面  /  设置中心";
#endif
    readonly Manager m;
    Profile C=>m.Config;
    readonly StackPanel nav=new(),body=new();
    readonly ScrollViewer pane;
    readonly TextBlock status=Txt("",12,Accent,true);
    readonly TextBlock heading=Txt("",24,Ink,true);
    internal const int StylePage=6,TaskbarPage=7,AudioPage=8;
    static readonly string[] names={"桌面概览","格子与图标","壁纸交互","启动设置","查找文件","备份与恢复","格子外观","任务栏美化","音频切换"};
    static readonly string[] icons={"\uE80F","\uECA5","\uE91B","\uE713","\uE721","\uE777","\uE790","\uE7F4","\uE767"};
    readonly (Button Item,TextBlock Symbol,TextBlock Label)[] navigation=new (Button,TextBlock,TextBlock)[names.Length];
    static ImageSource? brandIcon;
    static ImageSource BrandIcon(ImageSource appIcon){
        // Base already opened the multi-resolution application icon for this window.
        var source=appIcon is BitmapFrame {Decoder:{} decoder}
            ?decoder.Frames.OrderByDescending(f=>f.PixelWidth).First():appIcon;
        if(!source.IsFrozen)source.Freeze();
        return source;
    }
    Tile? styling;
    int page=-1;
    bool shortWindow;
    Action? updatePreview;
    CancellationTokenSource? search;
    public Settings(Manager manager,int initialPage=0,Tile? initialTile=null){
        m=manager;
        var area=SystemParameters.WorkArea;
        MinWidth=720;MinHeight=480;
        Base(this,SettingsTitle,Math.Min(968,area.Width),Math.Min(704,area.Height));
        var root=new DockPanel();Glass.Apply(this,root);
        var logo=new Image {Source=brandIcon??=BrandIcon(Icon),Width=40,Height=40};
        RenderOptions.SetBitmapScalingMode(logo,BitmapScalingMode.HighQuality);
        var side=new DockPanel{LastChildFill=true,Width=194,Margin=new Thickness(0)};
        var brand=Row(logo,Stack(Txt("栖格桌面",18,Ink,true),Txt(VersionLabel,11.5,Muted)).Gap(left:12)).Gap(24,22,22);
        DockPanel.SetDock(brand,Dock.Top);side.Children.Add(brand);
        var close=Btn("退出并还原桌面",m.Quit).Gap(bottom:20,left:15,right:15);
        close.HorizontalContentAlignment=HorizontalAlignment.Center;
        const string repo="https://github.com/ruoyuguize/QiGeDesktop";
        var github=Btn("GitHub 项目主页",()=>Native.Open(repo));
        github.ToolTip=repo;
        github.Content=Row(Glyph("\uE8A7",14,Accent),Txt("GitHub 项目主页",13,Ink).Gap(left:9));
        github.Background=B("#75FFFFFF");github.BorderBrush=B("#A0FFFFFF");
        System.Windows.Automation.AutomationProperties.SetName(github,"打开 GitHub 项目主页");
        var bot=Stack(github.Gap(bottom:9,left:15,right:15),close);
        DockPanel.SetDock(bot,Dock.Bottom);side.Children.Add(bot);
        side.Children.Add(Scroller(nav));var box=Box(side,"#77FFFFFF",0,0,"#99FFFFFF");
        DockPanel.SetDock(box,Dock.Left);root.Children.Add(box);
        var content=new DockPanel{Margin=M(30,24,30,16)};
        var badge=Box(Row(new System.Windows.Shapes.Ellipse{Width=7,Height=7,Fill=B(Accent)},status.Gap(left:8)),"#A9FFFFFF",16,0,"#ACFFFFFF");
        badge.Padding=M(12,6,12,6);badge.VerticalAlignment=VerticalAlignment.Center;
        var top=Docked(heading,badge).Gap(bottom:19);
        DockPanel.SetDock(top,Dock.Top);content.Children.Add(top);
        pane=Scroller(body);pane.Padding=M(0,0,6,0);
        root.SizeChanged+=(_,_)=>{
            bool compact=root.ActualWidth<850;
            side.Width=compact?180:194;
            shortWindow=root.ActualHeight<550;
            brand.Margin=shortWindow?M(16,12,10,10):compact?M(16,18,10,16):M(22,24,22,22);
            close.Gap(bottom:shortWindow?10:20,left:15,right:15);
            LayoutNavigation();
            content.Margin=compact?M(18,16,12,10):M(30,24,30,16);
        };
        content.Children.Add(pane);root.Children.Add(content);Content=root;
        DpiChanged+=(_,_)=>Dispatcher.BeginInvoke(()=>updatePreview?.Invoke());
        Activated+=(_,_)=>{if(page==AudioPage)m.Audio.Refresh();};
        Closed+=(_,_)=>search?.Cancel();
        BuildNavigation();
        Go(initialPage,initialTile);
    }
    void BuildNavigation(){
        foreach(int id in new[]{0,1,StylePage,TaskbarPage,AudioPage,2,3,4,5}){
            var item=Btn("",()=>Go(id));
            System.Windows.Automation.AutomationProperties.SetName(item,names[id]);
            item.BorderThickness=new(0);item.Background=B("Transparent");
            var symbol=Glyph(icons[id],16,Muted);
            var label=Txt(names[id],14).Gap(left:13);
            item.Content=Row(symbol,label);
            item.HorizontalContentAlignment=HorizontalAlignment.Left;item.ToolTip=names[id];
            navigation[id]=(item,symbol,label);
            nav.Children.Add(item);
        }
        LayoutNavigation();
    }
    void HighlightPage(int id,bool active){
        var (item,symbol,label)=navigation[id];
        item.Background=B(active?"#E9FFFFFF":"Transparent");
        symbol.Foreground=B(active?Accent:Muted);
        label.Foreground=B(active?Accent:Ink);
        label.FontWeight=active?FontWeights.SemiBold:FontWeights.Normal;
    }
    void LayoutNavigation(){
        double padding=shortWindow?5:10;
        foreach(Button item in nav.Children){
            item.Padding=M(14,padding,8,padding);
            item.Gap(bottom:shortWindow?3:6,left:12,right:12);
        }
    }
    internal void RefreshStatus(){
        status.Text=m.Preview?"独立演示":m.WaitingForLayoutBook?"等待读取多屏布局":m.SavePending?"保存失败，自动重试中":m.Conflict?"等待退出腾讯桌面整理":m.Clean?"纯净壁纸模式":m.Paused?"已暂停":m.Hidden?"格子已隐藏":
            "Windows 原生桌面";
        status.Foreground=B(m.Paused||m.SavePending?"#976220":Accent);
    }
#if QIGE_VIRTUAL
    TextBlock? desktopStatus;
    internal void RefreshDesktopStatus(){
        if(desktopStatus==null)return;
        string current=m.VirtualStatus;
        if(desktopStatus.Text!=current)desktopStatus.Text=current;
    }
#endif
    internal void Reload(){
        double offset=pane.VerticalOffset;
        Go(page,styling);
        if(offset>0)pane.ScrollToVerticalOffset(offset);
    }
    internal void RefreshCounts(){if(page==0||page==1)Reload();}
    internal void Go(int idx,Tile? tile=null){
#if QIGE_VIRTUAL
        desktopStatus=null;
#endif
        styling=tile!=null&&C.Tiles.Contains(tile)?tile:null;
        updatePreview=null;taskbarStatus=null;
        search?.Cancel();
        if(page!=idx){
            if(page>=0)HighlightPage(page,false);
            page=idx;
            HighlightPage(page,true);
            heading.Text=names[idx];
        }
        body.Children.Clear();
        RefreshStatus();
        switch(idx){case 0:Home();break;case 1:Groups();break;case 2:Interaction();break;case 3:SystemOptions();break;case 4:Find();break;case StylePage:Appearance();break;case TaskbarPage:TaskbarAppearance();break;case AudioPage:m.Audio.Refresh();AudioPageContent();break;default:Backup();break;}
        pane.ScrollToTop();
    }
    void Add(FrameworkElement el,double gap=12){body.Children.Add(el.Gap(bottom:gap));}
    void Section(string s)=>Add(Txt(s,15,Ink,true).Gap(6),9);
    Border Card(UIElement el)=>Box(el,"#B9FFFFFF",15,17,"#E7FFFFFF");
    static FrameworkElement Info(string title,string sub)=>Stack(Txt(title,14.5,Ink,true),Txt(sub,12,Muted).Gap(5)).Gap(right:12);
    void ActionRow(string title,string sub,FrameworkElement action){
        if(action is ComboBox)System.Windows.Automation.AutomationProperties.SetName(action,title);
        Add(Card(Docked(Info(title,sub),action)),9);
    }
    void ToggleRow(string title,string sub,bool val,Action<bool> change)=>ActionRow(title,sub,Switch(title,val,change));
    static StackPanel Actions(params Button[] buttons){
        foreach(var b in buttons)b.Gap(right:8);return Row(buttons);
    }
    Button WhenOrganizing(string text,Action action){
        var button=Btn(text,()=>{if(!m.Paused)action();});
        if(m.Paused){
            button.IsEnabled=false;button.Opacity=.55;
            button.ToolTip="请先在桌面概览恢复整理。";
            ToolTipService.SetShowOnDisabled(button,true);
        }
        return button;
    }
    void Home(){
        // Share one snapshot between the summary and tile cards. Mapped
        // directories only show a label and never need enumeration here.
        var sizes=new Dictionary<Tile,int>();
        int grouped=0;
        foreach(var tile in C.Tiles){
            if(tile.Mapped)continue;
            sizes[tile]=m.Paths(tile,out _).Length;
            grouped+=sizes[tile];
        }
        var lead=m.Conflict?"等待退出腾讯桌面整理":m.Clean?"纯净壁纸模式":m.Paused?"桌面整理已暂停":m.Hidden?"格子已隐藏":
            grouped>0?$"已分组 {grouped} 个项目":"把常用项目拖入格子";
#if QIGE_VIRTUAL
        var hint=m.Conflict?"退出腾讯桌面整理后，点击恢复整理。":
            m.Clean?"桌面图标与格子已暂时隐藏。再次切换即可恢复。":
            m.Paused?"Windows 按原设置显示桌面图标，格子和分组已保留。":
            "拖入格子时文件留在原处。格内改名和删除会影响原文件。";
#else
        var hint=m.ReturnIncomplete?"部分原件未能归还，请检查收纳目录。":
            m.Conflict?"退出腾讯桌面整理后，点击恢复整理。":
            m.RecoveredOnLaunch?"上次意外退出，已还原桌面。点击恢复整理可重新收回原件。":
            m.Paused?"原件已回到个人桌面。恢复整理后会回到原格子。":
            "格内的复制、改名和删除会作用于真实文件。";
#endif
        var welcome=Docked(Stack(Txt(lead,22,"White",true),Txt(hint,13,"#DEF6F7").Gap(9)),
            Btn(m.Clean?"退出纯净模式":m.Paused?"恢复整理":m.Hidden?"显示格子":"暂停整理",m.Hidden?m.Toggle:m.Pause));
        var banner=Box(welcome,"#173850",18,24,"#99FFFFFF");
        banner.Background=new LinearGradientBrush{
            StartPoint=new(0,.1),EndPoint=new(1,.85),
            GradientStops=new(){new(B("#F21D3955").Color,0),new(B("#EE19596B").Color,.6),new(B("#E91A776D").Color,1)}
        };
        Add(banner,21);
#if QIGE_VIRTUAL
        desktopStatus=Txt(m.VirtualStatus,12,Muted).Gap(5);
        Add(Card(Docked(Stack(Txt("原生桌面图标显示状态",14.5,Ink,true),desktopStatus).Gap(right:12),
            Btn("重新同步",m.ResyncDesktop))),9);
        WallpaperRow();
#endif
        var counts=Docked(Txt("我的格子   "+C.Tiles.Count,16,Ink,true),Actions(Btn("格子外观",()=>Go(StylePage)),Btn("管理格子",()=>Go(1)),Btn("新建格子",()=>m.Create(false),true)));Add(counts);
        var tiles=new UniformGrid{Columns=2};
        foreach(var t in C.Tiles.Take(4)){
            var badge=Box(Glyph(t.Mapped?"\uE8B7":"\uECA5",18,OnColor(C.ColorOf(t))),C.ColorOf(t),9,11);
            badge.VerticalAlignment=VerticalAlignment.Center;
            var text=Txt(t.Title,14,Ink,true);text.TextWrapping=TextWrapping.NoWrap;text.TextTrimming=TextTrimming.CharacterEllipsis;
            var detail=new DockPanel();DockPanel.SetDock(badge,Dock.Left);detail.Children.Add(badge);
            detail.Children.Add(Stack(text,Txt((t.Mapped?"目录映射":m.Paused?"分组已保留":sizes[t]+" 个项目")+"    "+(t.Locked?"已锁定":t.Folded?"已收起":"已展开"),12,Muted).Gap(4)).Gap(left:12));
            var card=Card(detail).Gap(bottom:8,right:7);
            card.Cursor=Cursors.Hand;card.ToolTip="修改这个格子的外观";
            card.MouseLeftButtonUp+=(_,_)=>Go(StylePage,t);
            tiles.Children.Add(card);
        }
        if(C.Tiles.Count>0)Add(tiles,6);
        ActionRow("失效快捷方式","检查桌面和普通格子的快捷方式，确认后仅回收勾选的链接。",WhenOrganizing("扫描失效项",()=>m.ScanShortcuts(this)));
#if QIGE_VIRTUAL
        ActionRow("一键整理",m.Paused?"恢复整理后可预览桌面分类。":"预览并确认分组。文件和快捷方式的路径保持不变。",WhenOrganizing("预览分类",m.Arrange));
#else
        ActionRow("一键整理",m.Paused?"恢复整理后可预览桌面分类。":"预览桌面项目的分类，再确认移入收纳目录。",WhenOrganizing("预览分类",m.Arrange));
#endif
    }
    void Groups(){
        if(m.WaitingForLayoutBook)Add(Card(Info("多屏布局记忆","暂时无法读取多屏记录，将自动重试。当前布局会保留。")));
        else ToggleRow("多屏布局记忆",m.ScreenLayoutStatus,m.ScreenLayoutEnabled,m.SetScreenLayoutEnabled);
        ToggleRow("拖动格子自动对齐","拖动时吸附边缘、中心线和相等间距。缩放时吸附相同高度，按住 Alt 暂停吸附。",C.SnapTiles,on=>{C.SnapTiles=on;m.Changed();});
        var undo=WhenOrganizing("撤销上次整理",m.Undo);
        undo.IsEnabled&=File.Exists(Store.Last);
        Add(Actions(Btn("新建格子",()=>m.Create(false),true),Btn("映射文件夹",()=>m.Create(true)),WhenOrganizing("分类预览",m.Arrange),undo));
#if QIGE_VIRTUAL
        string info="拖入或拖出格子只更改分组。暂停或退出后，Windows 按原设置显示桌面图标。";
#if QIGE_INSTALLED
        if(C.Tiles.Any(t=>!t.Mapped&&t.Paths.Any(p=>DesktopStorage.Current.Original(p)!=null)))
            info="新项目保留在原处。旧版收纳的项目仍在收纳目录，拖回桌面时移回原件。";
#endif
        ActionRow("虚拟收纳",info,Btn("查看状态",()=>Go(0)));
#else
        ActionRow("桌面收纳目录","暂停整理或正常退出时，原件回到个人桌面。恢复整理时按原分组收回。映射目录和外部引用保持原位。",Btn("打开目录",()=>{Directory.CreateDirectory(DesktopStorage.Root);Native.Open(DesktopStorage.Root);}));
#endif
        Add(Txt("桌面上的复制、粘贴、拖动和排序由 Windows 处理。格内选中后按 Ctrl+C 可复制，拖动可调整顺序。",12,Muted));
        ActionRow("应用快捷方式","选择已安装的应用，在桌面上创建快捷方式。",Btn("新建快捷方式…",()=>m.NewShortcut(this)));
#if QIGE_VIRTUAL
        ToggleRow("隐藏快捷方式小箭头","整理时隐藏桌面和格内的快捷方式箭头。其他文件夹保持原样。",C.ArrowsOff,on=>{
            C.ArrowsOff=on;ApplyIcons();if(!m.Preview)m.UpdateVirtualView();
        });
        ToggleRow("Win + D 后恢复中文输入焦点","只在回到同一应用窗口且焦点为空时尝试恢复，不切换输入法。",C.RestoreChineseFocus,on=>{
            C.RestoreChineseFocus=on;m.ResetInputFocus();m.Changed();
        });
#else
        ToggleRow("隐藏快捷方式小箭头","只影响格子内的图标。系统桌面和资源管理器保持原样。",C.ArrowsOff,on=>{C.ArrowsOff=on;ApplyIcons();});
#endif
#if QIGE_VIRTUAL
        ToggleRow("新项目自动分类","个人桌面新建的项目会按规则分组，原路径保持不变。公共桌面项请手动拖入。",C.SortNewDesktop,on=>{C.SortNewDesktop=on;C.AutoSort=on;m.Changed();});
#else
        ToggleRow("新项目自动分类","自动将新建的个人桌面项目移入收纳目录。公共桌面项请手动拖入。",C.SortNewDesktop,on=>{C.SortNewDesktop=on;C.AutoSort=on;m.Changed();});
#endif
        ActionRow("图标尺寸","默认跟随系统桌面，拖放时不修改文件内容。",Choice(new[]{"跟随桌面","小","中","大"},C.FollowDesktopSize?0:C.IconSize<30?1:C.IconSize>39?3:2,i=>{
            C.FollowDesktopSize=i==0;if(i>0)C.IconSize=new[]{26,34,44}[i-1];ApplyIcons();
        }));
        Section("格子列表");
        foreach(var t in C.Tiles){
            var sub=t.Mapped?t.Folder:(m.Paused?"分组已保留":m.Paths(t,out _).Length+" 项")+"    "+(t.Rules.Length>0?t.Rules:"未设置规则");
            var ops=Actions(Btn("外观",()=>Go(StylePage,t)),Btn("改名",()=>m.Rename(t)),Btn(t.Mapped?"打开":"规则",()=>{
                if(t.Mapped){Native.Open(t.Folder);return;}
                var s=InputName(this,t.Title+" 的分类规则",t.Rules,"用逗号分隔。可输入 *.pdf、*.lnk、项目* 或 文件夹。留空后仅手动添加。");
                if(s!=null){t.Rules=s;m.Changed();Reload();}
            }),t.Mapped?Btn("移除",()=>m.Remove(t)):WhenOrganizing("移除",()=>m.Remove(t)));
            var rename=(Button)ops.Children[1];
            rename.IsEnabled=!t.Locked;
            if(t.Locked)sub="已锁定，解锁后可改名    "+sub;
            ActionRow(t.Title,sub,ops);
        }
    }
    void ApplyIcons(){m.Changed();foreach(var w in m.Windows)w.IconOptionsChanged();}
    void Appearance(){
        Tile? target=styling;
        var selector=Choice(new[]{"全部格子"}.Concat(C.Tiles.Select(t=>t.Title)).ToArray(),
            target==null?0:C.Tiles.IndexOf(target)+1,i=>Go(StylePage,i==0?null:C.Tiles[i-1]));
        selector.Width=188;
        selector.ToolTip=target?.Title??"全部格子";
        var itemStyle=new Style(typeof(ComboBoxItem),selector.ItemContainerStyle);
        itemStyle.Setters.Add(new Setter(ToolTipProperty,new System.Windows.Data.Binding()));
        selector.ItemContainerStyle=itemStyle;
        System.Windows.Automation.AutomationProperties.SetName(selector,"选择格子");
        string ColorValue()=>target==null?C.ColorHex??Tones[0]:C.ColorOf(target);
        int OpacityValue()=>target==null?C.Opacity:C.OpacityOf(target);
        bool FrostedValue()=>target==null?C.Frosted:C.FrostedOf(target);
        int RadiusValue()=>target==null?C.Radius:C.RadiusOf(target);
        int TitleValue()=>target==null?C.TitleSize:C.TitleSizeOf(target);
        int EdgeValue()=>target==null?C.EdgeOpacity:C.EdgeOpacityOf(target);
        Add(Docked(Txt(target==null?"更改的选项会应用到所有格子。":"仅修改所选格子，拖动时立即预览。",13,Muted),selector));
        var title=Txt(target?.Title??"常用工具",15,"White",true);
        title.TextAlignment=TextAlignment.Center;title.TextWrapping=TextWrapping.NoWrap;title.TextTrimming=TextTrimming.CharacterEllipsis;
        var dots=Glyph("\uE712",14,"White");dots.HorizontalAlignment=HorizontalAlignment.Right;
        var padlock=Glyph(target?.Locked==true?"\uE72E":"\uE785",15,"White");padlock.HorizontalAlignment=HorizontalAlignment.Left;
        var bar=new Grid{Height=34};bar.Children.Add(padlock);bar.Children.Add(title.Gap(left:32,right:32));bar.Children.Add(dots);
        var mock=Row();
        foreach(var (glyph,col) in new[]{("\uE8A5","#8DCDFF"),("\uE8B7","#FFCE79"),("\uEB9F","#80E1CB")}){
            var icon=Box(Glyph(glyph,19,Ink),col,8,8);mock.Children.Add(icon.Gap(left:14,right:14));
        }
        mock.HorizontalAlignment=HorizontalAlignment.Center;
        var sample=Box(Stack(bar,mock.Gap(9)),"Transparent",12,0);
        sample.Width=302;sample.Height=102;sample.Padding=M(15,4,15,10);
        var art=new Grid{Height=144};
        var scenery=new Grid();
        art.Children.Add(scenery);
        scenery.Background=new LinearGradientBrush(B("#143A55").Color,B("#6CC1B3").Color,25);
        var sun=new System.Windows.Shapes.Ellipse{Fill=B("#FBE4AB"),Width=56,Height=56,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top,Margin=M(0,17,46,0)};
        scenery.Children.Add(sun);
        foreach(var (path,fill) in new[]{("M0 79 Q80 12 188 65 T407 66 T660 45 V144 H0Z","#548BA1"),
            ("M0 69 Q114 45 221 100 T421 101 T660 80 V144 H0Z","#285978"),
            ("M0 96 Q72 83 176 124 T457 117 Q570 68 660 103 V144 H0Z","#163B55")}){
            var layer=new System.Windows.Shapes.Path{Data=Geometry.Parse(path),Fill=B(fill),Stretch=Stretch.Fill,VerticalAlignment=VerticalAlignment.Bottom};
            layer.Height=144-layer.Data.Bounds.Top;scenery.Children.Add(layer);
        }
        var previewBrush=new VisualBrush(scenery){ViewboxUnits=BrushMappingMode.Absolute,Stretch=Stretch.Fill};
        var frost=new Border{Width=sample.Width,Height=sample.Height,IsHitTestVisible=false,Visibility=Visibility.Hidden};
        var blurred=new Border{Margin=new(-18),Background=previewBrush,Effect=new System.Windows.Media.Effects.BlurEffect{Radius=14}};
        frost.Child=blurred;
        art.Children.Add(frost);
        art.SizeChanged+=(_,_)=>previewBrush.Viewbox=new Rect((art.ActualWidth-sample.Width)/2-18,(art.ActualHeight-sample.Height)/2-18,sample.Width+36,sample.Height+36);
        art.Children.Add(sample);
        var outline=new Border{Width=sample.Width,Height=sample.Height,SnapsToDevicePixels=true,IsHitTestVisible=false};
        art.Children.Add(outline);
        art.SizeChanged+=(_,_)=>art.Clip=new RectangleGeometry(new Rect(art.RenderSize),13,13);
        Add(art);
        var palette=new UniformGrid{Columns=Tones.Length,MaxWidth=288,HorizontalAlignment=HorizontalAlignment.Right};
        var swatches=new List<Button>();
        var code=Txt("",12,Muted);code.FontFamily=new FontFamily("Consolas");
        void Paint(){
            string color=ColorValue();var alpha=OpacityValue();
            code.Text=color;
            title.FontSize=TitleValue();
            outline.Opacity=EdgeValue()/100d;
            bool frosted=FrostedValue();
            double radius=RadiusValue();
            double scale=VisualTreeHelper.GetDpi(art).DpiScaleX;
            double stroke=Math.Max(1,Math.Round(scale))/scale;
            frost.Visibility=frosted&&alpha>0?Visibility.Visible:Visibility.Hidden;
            frost.Clip=new RectangleGeometry(new Rect(0,0,sample.Width,sample.Height),radius,radius);
            sample.CornerRadius=new(radius);sample.Background=Glass.Tint(color,alpha,frosted);
            outline.BorderThickness=new(stroke);outline.CornerRadius=Glass.BorderRadius(radius,stroke);
            outline.BorderBrush=Glass.Edge(frosted,alpha);
            title.Foreground=dots.Foreground=padlock.Foreground=B(OnColor(color,alpha));
            for(int j=0;j<swatches.Count;j++)swatches[j].Content=Profile.Eq(color,Tones[j])?Glyph("\uE73E",14,"White"):null;
        }
        void ApplyColor(string hex){C.Style(target,color:hex);m.Restyle();Paint();}
        for(int i=0;i<Tones.Length;i++){
            var hex=Tones[i];
            var swatch=Btn("",()=>ApplyColor(hex));swatch.Width=swatch.Height=29;swatch.Margin=M(2,0,2,0);
            swatch.Padding=new(0);swatch.Background=B(hex);swatch.BorderThickness=new(0);
            swatch.ToolTip=ToneNames[i]+"    "+hex;
            System.Windows.Automation.AutomationProperties.SetName(swatch,ToneNames[i]);
            palette.Children.Add(swatch);swatches.Add(swatch);
        }
        var pick=Btn("自定义",()=>{
            using var dlg=new Forms.ColorDialog{FullOpen=true,Color=System.Drawing.ColorTranslator.FromHtml(ColorValue())};
            if(dlg.ShowDialog()==Forms.DialogResult.OK)ApplyColor($"#{dlg.Color.R:X2}{dlg.Color.G:X2}{dlg.Color.B:X2}");
        });
        var swatchRow=new DockPanel();
        var colorInfo=Stack(Txt("背景颜色",14,Ink,true),code.Gap(3)).Gap(right:10);
        DockPanel.SetDock(colorInfo,Dock.Left);DockPanel.SetDock(pick,Dock.Right);
        swatchRow.Children.Add(colorInfo);swatchRow.Children.Add(pick.Gap(left:8));swatchRow.Children.Add(palette);
        Add(Card(swatchRow));
        ToggleRow("毛玻璃","模糊格子背后的壁纸，图标和文字保持清晰。背景完全透明时关闭效果。",FrostedValue(),on=>{
            C.Style(target,frosted:on);m.Restyle();Paint();
        });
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
        var font=Adjustment("标题字号",12,20,TitleValue()," px",v=>C.Style(target,titleSize:v));
        var edge=Adjustment("边框强度",0,100,EdgeValue(),"%",v=>C.Style(target,edgeOpacity:v));
        Add(Card(Stack(transparency.Gap(4,22),radius.Gap(bottom:22),font.Gap(bottom:22),edge.Gap(bottom:4))));
        Add(Docked(Txt("只调整背景透明度，文件图标和文字保持清晰。",12,Muted),
            Btn(target==null?"恢复默认外观":"跟随全局外观",()=>{C.Style(target,reset:true);m.Restyle();Reload();})));
        updatePreview=Paint;
        art.Loaded+=(_,_)=>Paint();
        Paint();
    }
    void WallpaperRow(){
        ActionRow("纯净壁纸模式","临时隐藏全部桌面图标和格子，保留任务栏。右键桌面或按 Ctrl + Alt + "+C.HotKey+" 可恢复。",
            Btn(m.Clean?"退出纯净模式":"开启纯净模式",()=>{
                m.ToggleClean();
                if(m.Clean&&!m.Preview)Close();
            }));
    }
    void Interaction(){
#if QIGE_VIRTUAL
        WallpaperRow();
#endif
        ToggleRow("展开时淡入图标","为所有格子启用短暂淡入，展开后可立即点击。",C.FadeOnOpen,on=>{C.FadeOnOpen=on;m.Changed();});
        int custom=C.Tiles.Count(t=>t.Auto.HasValue);
        ToggleRow("鼠标移出后自动收起",custom==0?"可在格子右键菜单中单独设置。":$"已有 {custom} 个格子单独设置，其余格子跟随此开关。",
            C.AutoFold,on=>{C.AutoFold=on;m.Restyle();});
        ActionRow("收起延时","鼠标离开格子后等待的时间。拖放和打开菜单时暂停计时。",
            Delay(C.CloseMs,new[]{150,300,500,800,1000,1500,3000,5000},ms=>{C.CloseMs=ms;m.Restyle();}));
        ActionRow("悬停展开","鼠标悬停在标题栏上时生效。按住鼠标经过时不会展开。",
            Delay(C.OpenMs,new[]{0,60,100,150,300,500,800},ms=>{C.OpenMs=ms;m.Restyle();}));
        var keys=new[]{"G","H","J","K","U","Y",C.HotKey}.Distinct().ToArray();
        ActionRow("临时隐藏全部格子","再次按下快捷键恢复。"+(m.HotkeyOK?"当前快捷键可用。":"注册未生效，请改用其他组合。"),Choice(keys.Select(s=>"Ctrl + Alt + "+s).ToArray(),Array.IndexOf(keys,C.HotKey),i=>{
            var original=C.HotKey;
            int index=AudioBindings.Owner(m.Audio.Options,AudioShortcut.Hide(keys[i]));
            if(index>=0){Warn($"该快捷键已分配给音频方案“{m.Audio.Options.Presets[index].Name}”。");Reload();return;}
            C.HotKey=keys[i];m.RegisterKey();
            if(!m.Preview&&!m.HotkeyOK){
                C.HotKey=original;m.RegisterKey();
                Warn("无法注册该快捷键，请换一个组合。");
            }else m.Changed();
            Reload();
        }));
        ActionRow("Windows 原生桌面","格子以外由 Windows 管理。点击、框选、复制与粘贴沿用系统行为。",Btn(m.Hidden?"显示全部":"临时隐藏",m.Toggle));
        Add(Txt("收起格子后，可以在原内容区域直接操作交互壁纸。",12,Muted));
    }
    void SystemOptions(){
#if QIGE_VIRTUAL && !QIGE_INSTALLED
        var startup=Switch("开机自动启动",false,_=>{});
        startup.IsEnabled=false;
        ActionRow("开机自动启动","测试版仅手动启动，正式版的自启设置保持不变。",startup);
#else
        ToggleRow("开机自动启动","当前用户登录后自动显示格子，不打开设置中心。",Native.IsStartup,on=>{
            if(!m.Preview)Native.Startup(on);
        });
#endif
        ActionRow("右键菜单",Native.HasMenu?"右键桌面空白处可直接开关整理和纯净壁纸模式。Windows 11 可先选“显示更多选项”。":"右键图标打开 Windows 文件菜单，右键格子标题可管理标签页。",Btn("管理格子",()=>Go(1)));
        Add(Txt("日常运行没有任务栏或托盘图标。右键格子可打开设置中心或退出。再次运行栖格也能打开设置中心。",13,Muted));
    }
    void Find(){
        var q=new TextBox{BorderThickness=new(0),Background=Brushes.Transparent,VerticalContentAlignment=VerticalAlignment.Center};
        System.Windows.Automation.AutomationProperties.SetName(q,"查找文件名");
        var field=Box(Docked(q,Glyph("\uE721",15,Muted).Gap(left:6)),"#FAFFFFFF",9,0,"#CADBE2");
        field.MinHeight=36;field.Padding=M(10,0,11,0);
        q.GotKeyboardFocus+=(_,_)=>field.BorderBrush=B(Accent);
        q.LostKeyboardFocus+=(_,_)=>field.BorderBrush=B("#CADBE2");
        var list=new ListBox{Height=282,Background=Brushes.Transparent,BorderThickness=new(0),DisplayMemberPath="Display",HorizontalContentAlignment=HorizontalAlignment.Stretch};
        var note=Txt("输入文件名的一部分。仅搜索当前用户可访问的路径。",12,Muted);
        var scope=Choice(new[]{"桌面和格子","本机固定磁盘"},0,_=>{});
        System.Windows.Automation.AutomationProperties.SetName(scope,"查找范围");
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
        list.MouseDoubleClick+=(_,_)=>{if(list.SelectedItem is Result item)m.OpenItem(this,item.Path);};
        var options=Row(scope,Btn("查找",Search,true).Gap(left:8),Btn("停止",()=>{search?.Cancel();note.Text="已停止";}).Gap(left:8));
        Add(Docked(field,options));Add(note);Add(Box(list,"#CCFFFFFF",12,9,"#E7FFFFFF"));
        Add(Actions(Btn("打开",()=>{if(list.SelectedItem is Result r)m.OpenItem(this,r.Path);}),Btn("所在位置",()=>{if(list.SelectedItem is Result r)Native.Reveal(r.Path);})));
        Add(Txt("磁盘查找按需遍历，跳过隐藏项、系统目录、重解析点和无权限路径。不会建立常驻索引。",12,Muted));q.Focus();
    }
    sealed record Result(string Path){public string Display=>Files.Title(Path)+"      "+Path;}
    internal static string[] SearchFiles(IEnumerable<string> source,bool disks,string q,CancellationToken token){
        var found=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var p in source)if(Files.Title(p).IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0)found.Add(p);
        if(disks){
            foreach(var d in DriveInfo.GetDrives().Where(d=>d.DriveType==DriveType.Fixed&&d.IsReady)){
                try{
                    foreach(string path in Platform.Entries(d.RootDirectory,true,token).Select(entry=>entry.FullName)){
                        token.ThrowIfCancellationRequested();
                        if(found.Count>=300)break;
                        if(Path.GetFileName(path).IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0)found.Add(path);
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
        ActionRow("导入布局",m.Paused?"请先恢复整理，再导入布局。":"只导入可信的本地文件，替换前会备份现有布局。",WhenOrganizing("导入",()=>{
            var d=new Microsoft.Win32.OpenFileDialog{Filter="布局文件|*.json"};
            if(d.ShowDialog(this)!=true)return;
            var next=Store.Read(d.FileName);
            if(Ask("是否导入 "+next.Tiles.Count+" 个格子？")&&!m.Paused){

                Store.Save(C,Store.Last);m.LoadLayout(next);
            }
        }));
        ActionRow("临时切换桌面","临时隐藏格子，再次点击可恢复。",Btn(m.Hidden?"显示格子":"临时隐藏",m.Toggle));
#if QIGE_VIRTUAL && !QIGE_INSTALLED
        ActionRow("测试版配置目录",Store.Dir,Btn("打开目录",()=>{Directory.CreateDirectory(Store.Dir);Native.Open(Store.Dir);}));
#else
        ActionRow("本地配置文件","布局与恢复信息仅保存在本机。",Btn("打开目录",()=>{Directory.CreateDirectory(Store.Dir);Native.Open(Store.Dir);}));
        if(Directory.Exists(TileFiles.LegacyRoot))ActionRow("旧版格子文件","0.2 版收纳的文件保留在原位置。",Btn("打开目录",()=>Native.Open(TileFiles.LegacyRoot)));
#endif
        Add(Txt("栖格桌面 "+VersionLabel+"    Windows x64",13,Muted));
    }
}
