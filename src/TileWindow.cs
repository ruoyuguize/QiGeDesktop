using Pixels=System.Drawing.Rectangle;
using AutomationProperties=System.Windows.Automation.AutomationProperties;

namespace QiGe;

internal sealed class TileWindow : Window {
    internal const int Bar=44;
    internal readonly Tile Tile;
    internal readonly Profile Profile;
    readonly Manager? Manager;
    internal readonly Lab? Lab;
    internal nint Hwnd {get;private set;}
    readonly Border shell,surface;
    readonly Grid frame=new();
    readonly TextBlock label=Txt("",14.5,"White",true);
    readonly ScrollViewer scroll;
    readonly WrapPanel items=new();
    readonly RowDefinition head=new(){Height=new GridLength(Bar-2)};
    readonly Button fold,menuButton,lockButton;
    readonly TextBox editor=new(){Visibility=Visibility.Collapsed,FontSize=14.5,FontWeight=FontWeights.SemiBold,
        TextAlignment=TextAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center,
        VerticalAlignment=VerticalAlignment.Center,Height=29,Padding=M(3,1,3,1),MaxLength=256,
        Foreground=B(Ink),Background=Brushes.White,BorderBrush=B("#55BDB4"),BorderThickness=new(1)};
    readonly List<TextBlock> captions=new();
    string ink="White";
    readonly Thumb resize=new(){Width=16,Height=16,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom,Cursor=Cursors.SizeNWSE};
    readonly DispatcherTimer pending=new(DispatcherPriority.Input);
    Native.Pt anchor;
    Native.RectI before;
    double dragScale;
    bool moving,dragged,busy,menu,opening,closed,renameClick,editing;
    public bool IsBusy=>moving||busy||menu||editing||resize.IsDragging||scroll.IsMouseCaptureWithin;

    public TileWindow(Tile tile,Profile p,Manager? manager,Lab? lab=null){
        pending.Tick+=(_,_)=>OnDelay();
        Tile=tile;Profile=p;Manager=manager;Lab=lab;
        Title="栖格 • "+tile.Title;FontFamily=Cn;ShowActivated=false;ShowInTaskbar=false;
        WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;AllowsTransparency=true;
        Background=Brushes.Transparent;UseLayoutRounding=true;WindowStartupLocation=WindowStartupLocation.Manual;
        Width=tile.Width;Height=tile.Folded?Bar:tile.Height;Left=0;Top=0;
        menuButton=IconBtn("\uE712","格子菜单",()=>OpenMenu());
        fold=IconBtn("\uE70E","展开或收起",()=>Fold(!Tile.Folded));
        lockButton=IconBtn("\uE785","锁定位置和大小",ToggleLock);
        lockButton.HorizontalAlignment=HorizontalAlignment.Left;
        lockButton.Margin=M(5);
        AutomationProperties.SetAutomationId(lockButton,"TileLock");
        var title=new Grid();
        title.ColumnDefinitions.Add(new(){Width=new(65)});
        title.ColumnDefinitions.Add(new());
        title.ColumnDefinitions.Add(new(){Width=new(65)});
        title.Children.Add(lockButton);
        var actions=Row(menuButton,fold);
        Grid.SetColumn(actions,2);title.Children.Add(actions);
        label.TextWrapping=TextWrapping.NoWrap;label.TextTrimming=TextTrimming.CharacterEllipsis;
        label.HorizontalAlignment=HorizontalAlignment.Center;label.TextAlignment=TextAlignment.Center;
        if(manager!=null)label.Cursor=Cursors.IBeam;
        Grid.SetColumn(label,1);title.Children.Add(label);
        Grid.SetColumn(editor,1);title.Children.Add(editor);
        AutomationProperties.SetName(editor,"格子名称");
        editor.PreviewKeyDown+=(_,e)=>{
            if(e.Key is not (Key.Enter or Key.Escape))return;
            e.Handled=true;EndEdit(e.Key==Key.Enter);
        };
        editor.LostKeyboardFocus+=(_,_)=>EndEdit(true);
        Deactivated+=(_,_)=>EndEdit(true);
        PreviewMouseDown+=(_,_)=>{if(editing&&!editor.IsMouseOver)EndEdit(true);};
        var grab=Box(title,"Transparent",0,0);
        grab.MouseLeftButtonDown+=(_,e)=>{
            if(editing||IsButton(e.OriginalSource as DependencyObject))return;
            if(e.ClickCount>1){Fold(!Tile.Folded);e.Handled=true;return;}
            renameClick=manager!=null&&e.OriginalSource==label;
            if(Tile.Locked&&!renameClick){e.Handled=true;return;}
            if(!Native.GetCursorPos(out anchor)||!Native.GetWindowRect(Hwnd,out before))return;
            pending.Stop();dragScale=WindowScale();dragged=false;
            if(Manager!=null)Activate();
            moving=grab.CaptureMouse();e.Handled=true;if(!moving)Schedule();
        };
        grab.MouseMove+=(_,e)=>{
            if(!moving)return;
            if(e.LeftButton!=MouseButtonState.Pressed){grab.ReleaseMouseCapture();return;}
            if(!Native.GetCursorPos(out var now))return;
            if(!dragged&&Math.Abs(now.X-anchor.X)<5&&Math.Abs(now.Y-anchor.Y)<5)return;
            renameClick=false;
            if(Tile.Locked)return;
            dragged=true;DragTo(now,false);
        };
        grab.MouseLeftButtonUp+=(_,e)=>{
            if(!moving)return;
            if(dragged&&Native.GetCursorPos(out var now))DragTo(now,true);
            bool edit=renameClick;grab.ReleaseMouseCapture();
            if(edit){e.Handled=true;BeginEdit();}
        };
        grab.LostMouseCapture+=(_,_)=>{
            if(!moving)return;
            moving=false;
            if(dragged)Remember();
            dragged=renameClick=false;Schedule();
        };
        grab.MouseRightButtonUp+=(_,e)=>{if(!editing){e.Handled=true;OpenMenu();}};
        frame.RowDefinitions.Add(head);frame.RowDefinitions.Add(new());
        frame.Children.Add(grab);
        scroll=new ScrollViewer{Content=items,Template=TileScrollTemplate,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Padding=M(6,5,6,8)};
        scroll.IsMouseCaptureWithinChanged+=(_,_)=>Schedule();
        scroll.PreviewMouseLeftButtonDown+=(_,e)=>{
            if(Manager==null)return;
            for(var el=e.OriginalSource as DependencyObject;el is Visual&&el!=scroll;el=VisualTreeHelper.GetParent(el))
                if(el is ScrollBar){Activate();break;}
        };
        surface=Box(scroll,"Transparent",0,0);
        surface.MouseRightButtonUp+=(_,e)=>{if(!e.Handled){e.Handled=true;OpenMenu();}};
        Grid.SetRow(surface,1);frame.Children.Add(surface);
        resize.Template=(ControlTemplate)System.Windows.Markup.XamlReader.Parse("""
          <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="Thumb">
             <Grid Background="Transparent"><Path Data="M 3,12 L 12,3 M 8,12 L 12,8" Stroke="#90E1EFF5" StrokeThickness="1.4"/></Grid>
          </ControlTemplate>
        """);
        resize.PreviewMouseLeftButtonDown+=(_,_)=>{if(Manager!=null)Activate();};
        resize.DragStarted+=(_,_)=>pending.Stop();
        resize.DragDelta+=(_,e)=>{
            if(Tile.Locked||Tile.Folded)return;
            var wa=Forms.Screen.FromHandle(Hwnd).WorkingArea;
            var scale=VisualTreeHelper.GetDpi(this);
            if(!Native.GetWindowRect(Hwnd,out var a))return;
            int right=wa.Right,bottom=wa.Bottom;
            if(Lab!=null&&Lab.Area(out var r)){right=r.R;bottom=r.B;}
            int maxW=Platform.Clamp((int)((right-a.L)/scale.DpiScaleX),206,3000);
            int maxH=Platform.Clamp((int)((bottom-a.T)/scale.DpiScaleY),130,2200);
            Width=Tile.Width=(int)Platform.Clamp(Math.Round(Width+e.HorizontalChange),206,maxW);
            Height=Tile.Height=(int)Platform.Clamp(Math.Round(Height+e.VerticalChange),130,maxH);
        };
        resize.DragCompleted+=(_,_)=>{Remember();Schedule();};
        Grid.SetRow(resize,1);frame.Children.Add(resize);
        shell=Box(frame,"Transparent",12,0,"#42FFFFFF");shell.ClipToBounds=true;Content=shell;
        shell.SizeChanged+=(_,_)=>ClipCorners();
        MouseEnter+=(_,_)=>Schedule();MouseLeave+=(_,_)=>Schedule();
        SourceInitialized+=(_,_)=>{Hwnd=Native.Handle(this);HwndSource.FromHwnd(Hwnd)?.AddHook(WndProc);};
        Closing+=(_,_)=>{if(CaptureLayout())Manager?.Changed();};
        Closed+=(_,_)=>{closed=true;pending.Stop();Hwnd=0;};
        IsVisibleChanged+=(_,_)=>{if(!IsVisible)pending.Stop();else Schedule();};
        if(manager!=null){
            AllowDrop=!tile.Mapped;
            PreviewDragEnter+=(sender,e)=>{
                DragOverTile(sender,e);
                if(e.Effects!=DragDropEffects.None)manager.PreviewIncoming();
            };
            PreviewDragOver+=DragOverTile;
            DragLeave+=(_,_)=>Schedule();
            PreviewDrop+=(_,e)=>{
                e.Handled=true;e.Effects=DragDropEffects.None;
                try{
                    e.Effects=manager.DropItems(Tile,e.Data,e.AllowedEffects,out var error);
                    if(error.Length>0)Dispatcher.BeginInvoke(()=>Warn(error));
                }catch(Exception ex){Dispatcher.BeginInvoke(()=>Warn(ex.Message));}
                finally{Schedule();}
            };
        }
        Refresh();
    }
    void DragOverTile(object sender,DragEventArgs e){
        pending.Stop();e.Handled=true;
        e.Effects=TileFiles.Effect(e.Data,e.AllowedEffects,Tile);
        if(e.Effects!=DragDropEffects.None&&Tile.Folded)Fold(false);
    }
    internal void DragHint(bool on){
        busy=on;
        if(on){pending.Stop();if(Tile.Folded)Fold(false);shell.BorderBrush=B("#72FFDA");}
        else{Sync();Schedule();}
    }
    internal void BeginEdit(){
        if(Manager==null||editing||closed)return;
        editing=true;pending.Stop();editor.Text=Tile.Title;
        label.Visibility=Visibility.Collapsed;editor.Visibility=Visibility.Visible;
        Activate();editor.Focus();Keyboard.Focus(editor);editor.SelectAll();
    }
    internal void EndEdit(bool save){
        if(!editing)return;
        editing=false;
        if(save)Manager!.Rename(Tile,editor.Text);
        editor.Visibility=Visibility.Collapsed;label.Visibility=Visibility.Visible;
        Sync();Schedule();
    }
    void ClipCorners(){
        if(shell.ActualWidth<1||shell.ActualHeight<1)return;
        double radius=Math.Min(Profile.RadiusOf(Tile),shell.ActualHeight/2);
        shell.CornerRadius=new(radius);
        shell.Clip=new RectangleGeometry(new Rect(0,0,shell.ActualWidth,shell.ActualHeight),radius,radius);
        double inset=Math.Max(1,radius*.27);
        resize.Margin=M(0,0,inset,inset);
    }
    static bool IsButton(DependencyObject? n){
        for(;n is Visual;n=VisualTreeHelper.GetParent(n))if(n is Button)return true;return false;
    }
    nint WndProc(nint h,int msg,nint wp,nint lp,ref bool handled) {
        if(msg==0x21&&!editing){handled=true;return 3;} // MA_NOACTIVATE except during inline editing
        if(msg==0x1F){if(moving)Mouse.Capture(null);}
        if(msg==0x02E0&&!moving&&Lab==null)Dispatcher.BeginInvoke(Place);
        return 0;
    }
    internal void MoveRaw(int x,int y)=>Native.SetWindowPos(Hwnd,0,x,y,0,0,0x15);
    double WindowScale(){
        uint dpi=Native.GetDpiForWindow(Hwnd);
        return dpi>0?dpi/96.0:VisualTreeHelper.GetDpi(this).DpiScaleX;
    }
    IEnumerable<Pixels> Neighbours(){
        if(Manager==null)yield break;
        foreach(var other in Manager.Windows){
            if(other==this||!other.IsVisible||other.closed)continue;
            nint h=other.Hwnd;
            if(h!=0&&!Native.IsIconic(h)&&Native.GetWindowRect(h,out var r)&&r.W>0&&r.H>0)
                yield return new(r.L,r.T,r.W,r.H);
        }
    }
    void EnterMonitor(Forms.Screen screen){
        if(Profile.Eq(Forms.Screen.FromHandle(Hwnd).DeviceName,screen.DeviceName))return;
        // Move fully onto the target first so GetDpiForWindow reports its scale,
        // even when restoring a very large tile onto a smaller monitor.
        var a=screen.WorkingArea;
        Native.SetWindowPos(Hwnd,0,a.X,a.Y,Math.Min(a.Width,Tile.Width),
            Math.Min(a.Height,Tile.Folded?Bar:Tile.Height),0x14);
    }
    void DragTo(Native.Pt now,bool finish){
        if(Tile.Locked)return;
        if(Lab!=null){
            if(Lab.Area(out var bounds)){
                MoveRaw(Platform.Clamp(before.L+now.X-anchor.X,bounds.L,Math.Max(bounds.L,bounds.R-before.W)),
                    Platform.Clamp(before.T+now.Y-anchor.Y,bounds.T,Math.Max(bounds.T,bounds.B-before.H)));
            }
            return;
        }
        var screen=Forms.Screen.FromPoint(new System.Drawing.Point(now.X,now.Y));
        if(finish)EnterMonitor(screen);
        double scale=WindowScale();
        var area=screen.WorkingArea;
        var size=TileAlignment.Resolve(Tile,area,scale);
        var raw=new Pixels(now.X-(int)Math.Round((anchor.X-before.L)*scale/dragScale),
            now.Y-(int)Math.Round((anchor.Y-before.T)*scale/dragScale),size.Width,size.Height);
        bool snap=Profile.SnapTiles&&(Keyboard.Modifiers&ModifierKeys.Alt)==0;
        var rect=TileAlignment.Snap(raw,area,scale,Neighbours(),snap);
        if(!finish){MoveRaw(rect.X,rect.Y);return;}
        // Use the monitor under the released cursor, not whichever monitor still
        // happens to contain most of a tile straddling two displays.
        rect.X=Platform.Clamp(rect.X,area.Left,area.Right-rect.Width);
        rect.Y=Platform.Clamp(rect.Y,area.Top,area.Bottom-rect.Height);
        Native.SetWindowPos(Hwnd,0,rect.X,rect.Y,rect.Width,rect.Height,0x14);
    }
    internal void Place(){
        if(closed||Lab!=null||moving||resize.IsDragging||Hwnd==0||Native.IsIconic(Hwnd))return;
        var s=Forms.Screen.AllScreens.FirstOrDefault(s=>Profile.Eq(s.DeviceName,Tile.Screen))??Forms.Screen.PrimaryScreen;
        if(s==null)return;
        var a=s.WorkingArea;
        if(a.Width<=0||a.Height<=0)return;
        EnterMonitor(s);
        double scale=WindowScale();
        var rect=TileAlignment.Resolve(Tile,a,scale);
        Width=Math.Min(Tile.Width,a.Width/scale);
        Height=Math.Min(Tile.Folded?Bar:Tile.Height,a.Height/scale);
        Native.SetWindowPos(Hwnd,0,rect.X,rect.Y,rect.Width,rect.Height,0x14);
    }
    internal bool CaptureLayout(){
        if(closed||Lab!=null||!IsVisible||Hwnd==0||Native.IsIconic(Hwnd)||
           !Native.GetWindowRect(Hwnd,out var r)||r.W<=0||r.H<=0)return false;
        var s=Forms.Screen.FromHandle(Hwnd);
        if(!dragged&&!resize.IsDragging&&!string.IsNullOrEmpty(Tile.Screen)&&
           !Profile.Eq(s.DeviceName,Tile.Screen)&&!Forms.Screen.AllScreens.Any(a=>Profile.Eq(a.DeviceName,Tile.Screen)))
            return false; // Only temporarily displayed here while the preferred monitor is disconnected.
        var rect=new Pixels(r.L,r.T,r.W,r.H);
        if(!s.WorkingArea.IntersectsWith(rect))return false;
        return TileAlignment.Capture(Tile,s.DeviceName,s.WorkingArea,WindowScale(),rect,dragged);
    }
    void Remember(){
        if(Lab!=null||closed)return;
        CaptureLayout();
        Place();Manager?.LayoutMoved();
    }
    // Only sample mouse buttons on a hover transition or its timer tick.
    // A press originating on the wallpaper may not be in WPF's input queue.
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    static bool MousePressed()=>Mouse.LeftButton==MouseButtonState.Pressed||
        GetAsyncKeyState(1)<0||GetAsyncKeyState(2)<0||GetAsyncKeyState(4)<0;
    void Schedule(){
        pending.Stop();
        if(closed||!IsVisible||IsBusy||!(Tile.Auto??Profile.AutoFold))return;
        if(IsMouseOver!=Tile.Folded)return;
        opening=Tile.Folded;
        if(opening&&MousePressed())return;
        int delay=opening?Profile.OpenMs:Profile.CloseMs;
        if(delay<=0){OnDelay();return;}
        pending.Interval=TimeSpan.FromMilliseconds(delay);pending.Start();
    }
    void OnDelay(){
        pending.Stop();
        if(closed||!IsVisible||IsBusy||!(Tile.Auto??Profile.AutoFold)||opening!=Tile.Folded||IsMouseOver!=opening)return;
        if(MousePressed()){
            if(!opening){pending.Interval=TimeSpan.FromMilliseconds(60);pending.Start();}
            return;
        }
        Fold(!opening);
    }
    internal void Fold(bool folded) {
        pending.Stop();
        Tile.Folded=folded;Height=folded?Bar:Tile.Height;
        SyncHeader();if(Lab==null)Place();
        Manager?.Changed();Lab?.Folded();
    }
    void ToggleLock(){
        Tile.Locked=!Tile.Locked;
        SyncHeader();
        Manager?.LayoutMoved();
    }
    internal void StyleChanged(){Sync();Schedule();}
    void Sync(){
        label.Text=Tile.Title;Title="栖格 • "+Tile.Title;
        var color=Profile.ColorOf(Tile);int alpha=Profile.OpacityOf(Tile);
        ink=OnColor(color,alpha);
        shell.Background=Tinted(color,alpha);
        shell.BorderBrush=alpha==0?Brushes.Transparent:B("#42FFFFFF");
        ClipCorners();
        label.Foreground=scroll.Foreground=B(ink);
        foreach(var c in captions)c.Foreground=B(ink);
        var contrast=alpha<55?new System.Windows.Media.Effects.DropShadowEffect{BlurRadius=4,ShadowDepth=1,Opacity=.95}:null;
        label.Effect=contrast;
        foreach(var c in captions)c.Effect=contrast;
        menuButton.Content=Glyph("\uE712",14,ink);
        SyncHeader();
    }
    void SyncHeader(){
        var action=Tile.Locked?"解锁位置和大小":"锁定位置和大小";
        lockButton.ToolTip=action;
        AutomationProperties.SetName(lockButton,action);
        var icon=Glyph(Tile.Locked?"\uE72E":"\uE785",15,ink);
        icon.Effect=label.Effect;
        lockButton.Content=icon;
        if(Manager!=null)label.ToolTip=Tile.Locked?"单击修改名称，位置已锁定":"单击修改名称，拖动移动格子";
        fold.Content=Glyph(Tile.Folded?"\uE70D":"\uE70E",14,ink);
        surface.Visibility=Tile.Folded?Visibility.Collapsed:Visibility.Visible;
        resize.Visibility=Tile.Folded||Tile.Locked?Visibility.Collapsed:Visibility.Visible;
    }
    internal void Refresh(){
        pending.Stop();captions.Clear();Sync();items.Children.Clear();
        if(Lab!=null){
            foreach(var sample in new[]{("编辑器","\uE70F","#91D4FF"),("终端","\uE756","#89E2D0"),("工程","\uE8B7","#FFD186"),("文档","\uE8A5","#A9BFF8"),("相册","\uEB9F","#FFBCB9"),("设置","\uE713","#B6EAD8")})
                items.Children.Add(Entry("",sample.Item1,sample.Item2,sample.Item3));
            if(IsVisible)Schedule();return;
        }
        var files=Manager!.Paths(Tile,out var err);
        if(files.Length==0||err!=null){
            var hint=Caption(err??(Tile.Mapped?"这个目录暂时为空":"拖进来分组，拖回桌面解除\n文件始终保留在原路径"),12.5);
            hint.TextAlignment=TextAlignment.Center;
            hint.SetBinding(WidthProperty,new System.Windows.Data.Binding("ActualWidth"){Source=items});
            items.Children.Add(hint.Gap(22,12));
        }
        foreach(var path in Files.Sorted(files,Tile.Sort).Take(500))
            items.Children.Add(Entry(path,Files.Title(path),"\uE8A5","#A7D8E2"));
        if(files.Length>500)items.Children.Add(Caption("当前显示前 500 项，请通过设置中心查找。",12));
        if(IsVisible)Schedule();
    }
    TextBlock Caption(string s,double size){
        var text=Txt(s,size,ink);text.Effect=label.Effect;captions.Add(text);return text;
    }
    FrameworkElement Entry(string path,string name,string glyph,string color){
        double size=Manager!=null&&Profile.FollowDesktopSize?Manager.DesktopIconPixels/VisualTreeHelper.GetDpi(this).DpiScaleX:Profile.IconSize;
        var icon=new Grid{Height=size+2,Width=size+4};
        var text=Caption(name,12);text.TextWrapping=TextWrapping.NoWrap;text.TextTrimming=TextTrimming.CharacterEllipsis;text.TextAlignment=TextAlignment.Center;
        var entry=Box(Stack(icon,text.Gap(5)),"Transparent",7,5);
        icon.Children.Add(Glyph(glyph,size-2,color));
        if(Lab==null){
            var image=new Image{Width=size,Height=size,Stretch=Stretch.Uniform};
            RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
            image.Loaded+=(_,_)=>{
                if(Profile.FollowDesktopSize){
                    var pixels=Manager!.DesktopIconPixels;
                    size=pixels/VisualTreeHelper.GetDpi(this).DpiScaleX;
                    icon.Width=size+4;icon.Height=size+2;image.Width=image.Height=size;
                    entry.Width=Math.Max(74,size+30);
                }
                if(image.Source==null)Files.FillIcon(image,path,icon.Children[0]);
            };
            icon.Children.Add(image);
        }
        if(!Profile.ArrowsOff&&(Lab==null?Files.Shortcut(path):name=="编辑器"||name=="终端")){
            var arrow=Box(Glyph("\uE8A7",10,"#1C66C4"),"White",2,1);
            arrow.VerticalAlignment=VerticalAlignment.Bottom;arrow.HorizontalAlignment=HorizontalAlignment.Left;
            icon.Children.Add(arrow);
        }
        entry.Width=Math.Max(74,size+30);entry.Margin=new(1,3,1,3);entry.ToolTip=Lab==null?path:"测试图标，不会启动应用";
        entry.MouseEnter+=(_,_)=>entry.Background=B("#28FFFFFF");entry.MouseLeave+=(_,_)=>entry.Background=Brushes.Transparent;
        if(Lab!=null)entry.MouseLeftButtonDown+=(_,e)=>{e.Handled=true;Lab.Inside();};
        else if(!Tile.Mapped)Manager!.BindDrag(entry,Tile,path);
        else entry.MouseLeftButtonDown+=(_,e)=>{e.Handled=true;if(e.ClickCount==2)Native.Open(path);};
        entry.MouseRightButtonUp+=(_,e)=>{
            e.Handled=true;
            if(Lab!=null){Lab.Inside();return;}
            var list=MenuOf(MI("打开",()=>Native.Open(path)));
            if(!path.StartsWith("::"))list.Items.Add(MI("打开所在位置",()=>Native.Reveal(path)));
            if(!Tile.Mapped)list.Items.Add(MI("移出格子，保留原件",()=>Manager!.RemovePath(Tile,path)));
            AppMenu(list);
            Popup(list);
        };
        return entry;
    }
    void Popup(ContextMenu m){
        pending.Stop();menu=true;
        m.Placement=PlacementMode.MousePoint;m.PlacementTarget=this;
        m.Closed+=(_,_)=>{menu=false;Schedule();};m.IsOpen=true;
    }
    void AppMenu(ContextMenu m){
        if(Manager==null)return;
        m.Items.Add(new Separator());
        m.Items.Add(MI("设置中心",()=>Manager.ShowSettings()));
        if(Manager.Complete)m.Items.Add(MI("恢复原生图标",()=>Manager.GroupIcons(false)));
        m.Items.Add(MI("退出栖格桌面",Manager.Quit));
    }
    void OpenMenu(){
        var m=MenuOf(MI(Tile.Folded?"展开格子":"收起格子",()=>Fold(!Tile.Folded)),
            MI("自动收起",()=>{Tile.Auto=!(Tile.Auto??Profile.AutoFold);Manager?.Changed();Schedule();},Tile.Auto??Profile.AutoFold),
            MI("锁定位置和大小",ToggleLock,Tile.Locked));
        if(Manager!=null){
            m.Items.Add(MI("跟随全局收起设置",()=>{Tile.Auto=null;Manager.Changed();Schedule();},Tile.Auto==null));
            if(Tile.Mapped)m.Items.Add(MI("打开映射目录",()=>Native.Open(Tile.Folder)));
            m.Items.Add(MI("重命名",()=>Dispatcher.BeginInvoke(BeginEdit)));
            var sort=MI("排列方式",()=>{});int idx=0;
            foreach(string choice in new[]{"手动","名称","类型","修改时间"}){int k=idx++;sort.Items.Add(MI(choice,()=>{Tile.Sort=k;Manager.Changed();Refresh();},Tile.Sort==k));}
            m.Items.Add(sort);
            m.Items.Add(MI("格子外观…",()=>Manager.ShowSettings(Settings.StylePage,Tile)));
            m.Items.Add(new Separator());m.Items.Add(MI("新建格子",()=>Manager.Create(false)));
            m.Items.Add(MI("移除格子",()=>Manager.Remove(Tile)));
            AppMenu(m);
        }
        Popup(m);
    }
}
