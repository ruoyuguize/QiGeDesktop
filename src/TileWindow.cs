using Pixels=System.Drawing.Rectangle;
using AutomationProperties=System.Windows.Automation.AutomationProperties;

namespace QiGe;

internal sealed partial class TileWindow : Window {
    internal const int Bar=44;
    internal readonly Tile Tile;
    internal readonly Profile Profile;
    readonly Manager Manager;
    internal nint Hwnd {get;private set;}
    readonly Border shell,surface;
    readonly Grid frame=new();
    readonly CompositionGlass backdrop=new();
    internal nint BackdropHwnd=>backdrop.Handle;
    readonly Border rim=new(){IsHitTestVisible=false,SnapsToDevicePixels=true};
    readonly Border dropEdge=new(){
        Visibility=Visibility.Collapsed,IsHitTestVisible=false,SnapsToDevicePixels=true,
        BorderBrush=B("#62FFE0"),Background=B("#1546EBD0")
    };
    readonly TextBlock label=Txt("",14.5,"White",true);
    readonly ScrollViewer scroll;
    readonly WrapPanel items=new();
    readonly RowDefinition head=new(){Height=new GridLength(Bar)};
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
    public bool IsBusy=>moving||busy||menu||editing||resize.IsDragging||surface.IsMouseCaptured||scroll.IsMouseCaptureWithin;

    // Keep the real HWND in the layout and Z-order checks without drawing
    // duplicate groups or intercepting input before Explorer hands over.
    internal bool Staged {get;private set;}
    internal void Reveal(){
        if(!Staged)return;
        Staged=false;Opacity=1;IsHitTestVisible=true;
        UpdateBackdrop();Schedule();
    }
    public TileWindow(Tile tile,Profile p,Manager manager,bool staged=false){
        pending.Tick+=(_,_)=>OnDelay();
        Tile=tile;Profile=p;Manager=manager;
        Title="栖格 • "+tile.Title;FontFamily=Cn;ShowActivated=false;ShowInTaskbar=false;
        WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;AllowsTransparency=true;
        Background=Brushes.Transparent;UseLayoutRounding=true;WindowStartupLocation=WindowStartupLocation.Manual;
        if(staged){Staged=true;Opacity=0;IsHitTestVisible=false;}
        Width=tile.Width;Height=tile.Folded?Bar:tile.Height;Left=0;Top=0;
        menuButton=IconBtn("\uE712","格子菜单",()=>OpenMenu());
        fold=IconBtn("\uE70E","展开或收起",()=>Fold(!Tile.Folded));
        lockButton=IconBtn("\uE785","锁定名称、位置和大小",ToggleLock);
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
        Grid.SetColumn(label,1);title.Children.Add(label);
        Grid.SetColumn(editor,1);title.Children.Add(editor);
        AutomationProperties.SetName(editor,"格子名称");
        editor.PreviewKeyDown+=(_,e)=>{
            if(e.Key is not (Key.Enter or Key.Escape))return;
            e.Handled=true;EndEdit(e.Key==Key.Enter);
        };
        editor.LostKeyboardFocus+=(_,_)=>EndEdit(true);
        Deactivated+=(_,_)=>{
            if(!Manager.WatchesDesktopSelection&&!IsBusy)Manager.ForgetPane(this);
            EndEdit(true);
        };
        PreviewMouseDown+=(_,_)=>{if(editing&&!editor.IsMouseOver)EndEdit(true);};
        var grab=Box(title,"Transparent",0,0);
        grab.Padding=new(1);
        grab.MouseLeftButtonDown+=(_,e)=>{
            if(editing||IsButton(e.OriginalSource as DependencyObject))return;
            if(e.ClickCount>1){Fold(!Tile.Folded);e.Handled=true;return;}
            renameClick=e.OriginalSource==label;
            if(Tile.Locked){e.Handled=true;return;}
            if(!Native.GetCursorPos(out anchor)||!Native.GetWindowRect(Hwnd,out before))return;
            pending.Stop();dragScale=WindowScale();dragged=false;
            Activate();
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
            for(var el=e.OriginalSource as DependencyObject;el is Visual&&el!=scroll;el=VisualTreeHelper.GetParent(el))
                if(el is ScrollBar){Activate();break;}
        };
        surface=Box(scroll,"Transparent",0,0);
        surface.Padding=M(1,0,1,1);
        surface.MouseRightButtonUp+=(_,e)=>{if(!e.Handled){e.Handled=true;OpenMenu();}};
        Grid.SetRow(surface,1);frame.Children.Add(surface);
        BindSelection();
        resize.Template=(ControlTemplate)System.Windows.Markup.XamlReader.Parse("""
          <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="Thumb">
             <Grid Background="Transparent"><Path Data="M 3,12 L 12,3 M 8,12 L 12,8" Stroke="#90E1EFF5" StrokeThickness="1.4"/></Grid>
          </ControlTemplate>
        """);
        resize.PreviewMouseLeftButtonDown+=(_,_)=>{Activate();};
        resize.DragStarted+=(_,_)=>pending.Stop();
        resize.DragDelta+=(_,e)=>{
            if(Tile.Locked||Tile.Folded)return;
            var wa=Forms.Screen.FromHandle(Hwnd).WorkingArea;
            var scale=VisualTreeHelper.GetDpi(this);
            if(!Native.GetWindowRect(Hwnd,out var a))return;
            int right=wa.Right,bottom=wa.Bottom;
            int maxW=Platform.Clamp((int)((right-a.L)/scale.DpiScaleX),206,3000);
            int maxH=Platform.Clamp((int)((bottom-a.T)/scale.DpiScaleY),130,2200);
            Width=Tile.Width=(int)Platform.Clamp(Math.Round(Width+e.HorizontalChange),206,maxW);
            Height=Tile.Height=(int)Platform.Clamp(Math.Round(Height+e.VerticalChange),130,maxH);
        };
        resize.DragCompleted+=(_,_)=>{Remember();Schedule();};
        Grid.SetRow(resize,1);frame.Children.Add(resize);
        Grid.SetRowSpan(dropEdge,2);
        frame.Children.Add(dropEdge);
        // Keep the outline above the content and exactly the size of the shell.
        // Paint the tint beneath it, including at very low opacity.
        Grid.SetRowSpan(rim,2);frame.Children.Add(rim);
        shell=Box(frame,"Transparent",12,0);shell.ClipToBounds=true;Content=shell;
        shell.SizeChanged+=(_,_)=>ClipCorners();
        MouseEnter+=(_,_)=>Schedule();MouseLeave+=(_,_)=>Schedule();
        SourceInitialized+=(_,_)=>{Hwnd=Native.Handle(this);Native.DesktopWindow(Hwnd);HwndSource.FromHwnd(Hwnd)?.AddHook(WndProc);UpdateBackdrop();};
        Closing+=(_,_)=>{if(CaptureLayout())Manager.Changed();};
        Closed+=(_,_)=>{closed=true;Manager.ForgetPane(this);pending.Stop();Hwnd=0;backdrop.Dispose();};
        IsVisibleChanged+=(_,_)=>{UpdateBackdrop();if(!IsVisible){Manager.ForgetPane(this);pending.Stop();DragHint(false);}else Schedule();};
        AllowDrop=!tile.Mapped;
        PreviewDragEnter+=(sender,e)=>{
            DragOverTile(sender,e);
            if(e.Effects!=DragDropEffects.None)manager.PreviewIncoming();
        };
        PreviewDragOver+=DragOverTile;
        PreviewDragLeave+=(_,_)=>DragHint(false);
        PreviewDrop+=(_,e)=>{
            e.Handled=true;e.Effects=DragDropEffects.None;
            try{
                e.Effects=manager.DropItems(Tile,e.Data,e.AllowedEffects,out var error);
                if(error.Length>0)Dispatcher.BeginInvoke(()=>Warn(error));
            }catch(Exception ex){Dispatcher.BeginInvoke(()=>Warn(ex.Message));}
            finally{DragHint(false);Schedule();}
        };
        Refresh();
    }
    void DragOverTile(object sender,DragEventArgs e){
        e.Handled=true;
        e.Effects=ExternalDrag(e.Data,e.AllowedEffects);
    }
    internal bool ShowingHint=>dropEdge.IsVisible&&busy;
    internal DragDropEffects ExternalDrag(IDataObject data,DragDropEffects allowed){
        var effect=TileFiles.Effect(data,allowed,Tile);
        DragHint(effect!=DragDropEffects.None);
        return effect;
    }
    internal void DragHint(bool on){
        if(on==busy)return;
        busy=on;
        if(on){pending.Stop();if(Tile.Folded)Fold(false);}
        dropEdge.Visibility=on?Visibility.Visible:Visibility.Collapsed;
        PaintBorder();
        if(!on)Schedule();
    }
    void PaintBorder(){
        rim.BorderBrush=busy?B("#B9FFF0"):Glass.Edge(Profile.FrostedOf(Tile),Profile.OpacityOf(Tile));
    }
    internal void BeginEdit(){
        if(Tile.Locked||editing||closed)return;
        editing=true;pending.Stop();editor.Text=Tile.Title;
        label.Visibility=Visibility.Collapsed;editor.Visibility=Visibility.Visible;
        Activate();editor.Focus();Keyboard.Focus(editor);editor.SelectAll();
    }
    internal void EndEdit(bool save){
        if(!editing)return;
        editing=false;
        if(save&&!Tile.Locked)Manager.Rename(Tile,editor.Text);
        editor.Visibility=Visibility.Collapsed;label.Visibility=Visibility.Visible;
        Sync();Schedule();
    }
    void UpdateBackdrop(){
        backdrop.Update(Hwnd,!closed&&!Staged&&IsVisible&&Profile.FrostedOf(Tile)&&Profile.OpacityOf(Tile)>0,Profile.RadiusOf(Tile));
    }
    void ClipCorners(){
        UpdateBackdrop();
        if(shell.ActualWidth<1||shell.ActualHeight<1)return;
        var scale=VisualTreeHelper.GetDpi(shell).DpiScaleX;
        double stroke=Math.Max(1,Math.Round(scale))/scale;
        double highlight=Math.Round(scale*2)/scale;
        double radius=Math.Min(Profile.RadiusOf(Tile),Math.Min(shell.ActualWidth,shell.ActualHeight)/2);
        shell.CornerRadius=new(radius);
        rim.BorderThickness=new(stroke);
        rim.CornerRadius=Glass.BorderRadius(radius,stroke);
        dropEdge.Margin=new(stroke);
        dropEdge.BorderThickness=new(highlight);
        dropEdge.CornerRadius=Glass.BorderRadius(radius-stroke,highlight);
        shell.Clip=new RectangleGeometry(new Rect(0,0,shell.ActualWidth,shell.ActualHeight),radius,radius);
        double inset=stroke+Math.Max(1,radius*.27);
        resize.Margin=M(0,0,inset,inset);
    }
    static bool IsButton(DependencyObject? n){
        for(;n is Visual;n=VisualTreeHelper.GetParent(n))if(n is Button)return true;return false;
    }
    nint WndProc(nint h,int msg,nint wp,nint lp,ref bool handled) {
        if(msg==0x0047||msg==0x0005)UpdateBackdrop(); // WM_WINDOWPOSCHANGED / WM_SIZE
        if(msg==0x21&&!editing){handled=true;return 3;} // MA_NOACTIVATE except during inline editing
        if(msg==0x1F){if(moving)Mouse.Capture(null);}
        // WM_DPICHANGED arrives before WPF has updated its transform. A move
        // between screens can leave the tile's logical size unchanged.
        if(msg==0x02E0)Dispatcher.BeginInvoke(()=>{
            if(closed)return;
            Place();Refresh();
        });
        return 0;
    }
    internal void MoveRaw(int x,int y)=>Native.SetWindowPos(Hwnd,0,x,y,0,0,0x15);
    double WindowScale(){
        uint dpi=Native.GetDpiForWindow(Hwnd);
        return dpi>0?dpi/96.0:VisualTreeHelper.GetDpi(this).DpiScaleX;
    }
    IEnumerable<Pixels> Neighbours(){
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
        if(closed||moving||resize.IsDragging||Hwnd==0||Native.IsIconic(Hwnd))return;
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
        if(closed||!IsVisible||Hwnd==0||Native.IsIconic(Hwnd)||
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
        if(closed)return;
        CaptureLayout();
        Place();Manager.LayoutMoved();
    }
    // Only sample mouse buttons on a hover transition or its timer tick.
    // A press originating on the wallpaper may not be in WPF's input queue.
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    static bool MousePressed()=>Mouse.LeftButton==MouseButtonState.Pressed||
        GetAsyncKeyState(1)<0||GetAsyncKeyState(2)<0||GetAsyncKeyState(4)<0;
    void Schedule(){
        pending.Stop();
        if(closed||Staged||!IsVisible||IsBusy||!(Tile.Auto??Profile.AutoFold))return;
        if(IsMouseOver!=Tile.Folded)return;
        opening=Tile.Folded;
        if(opening&&MousePressed())return;
        int delay=opening?Profile.OpenMs:Profile.CloseMs;
        if(delay<=0){OnDelay();return;}
        pending.Interval=TimeSpan.FromMilliseconds(delay);pending.Start();
    }
    void OnDelay(){
        pending.Stop();
        if(closed||Staged||!IsVisible||IsBusy||!(Tile.Auto??Profile.AutoFold)||opening!=Tile.Folded||IsMouseOver!=opening)return;
        if(MousePressed()){
            if(!opening){pending.Interval=TimeSpan.FromMilliseconds(60);pending.Start();}
            return;
        }
        Fold(!opening);
    }
    internal void Fold(bool folded) {
        pending.Stop();
        Tile.Folded=folded;Height=folded?Bar:Tile.Height;
        SyncHeader();Place();
        Manager.Changed();Manager.RepackDesktop();
    }
    void ToggleLock(){
        Tile.Locked=!Tile.Locked;
        SyncHeader();
        Manager.LayoutMoved();
        Manager.Settings?.RefreshCounts();
    }
    internal void StyleChanged(){Sync();Schedule();}
    void Sync(){
        label.Text=Tile.Title;Title="栖格 • "+Tile.Title;
        var color=Profile.ColorOf(Tile);int alpha=Profile.OpacityOf(Tile);
        ink=OnColor(color,alpha);
        shell.Background=Glass.Tint(color,alpha,Profile.FrostedOf(Tile));
        PaintBorder();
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
        var action=Tile.Locked?"解锁名称、位置和大小":"锁定名称、位置和大小";
        lockButton.ToolTip=action;
        AutomationProperties.SetName(lockButton,action);
        var icon=Glyph(Tile.Locked?"\uE72E":"\uE785",15,ink);
        icon.Effect=label.Effect;
        lockButton.Content=icon;
        label.Cursor=Tile.Locked?Cursors.Arrow:Cursors.IBeam;
        label.ToolTip=Tile.Locked?"已锁定，请先解锁再修改名称":"单击修改名称，拖动移动格子";
        fold.Content=Glyph(Tile.Folded?"\uE70D":"\uE70E",14,ink);
        surface.Visibility=Tile.Folded?Visibility.Collapsed:Visibility.Visible;
        resize.Visibility=Tile.Folded||Tile.Locked?Visibility.Collapsed:Visibility.Visible;
    }
    internal void Refresh(){
        EndBand(true);
        var keep=new HashSet<string>(SelectedPaths(),StringComparer.OrdinalIgnoreCase);
        pending.Stop();captions.Clear();Sync();items.Children.Clear();
        var files=Manager.Paths(Tile,out var err);
        if(files.Length==0||err!=null){
            var hint=Caption(err??(Tile.Mapped?"这个目录暂时为空":"拖进来分组，拖回桌面解除\n文件始终保留在原路径"),12.5);
            hint.TextAlignment=TextAlignment.Center;
            hint.SetBinding(WidthProperty,new System.Windows.Data.Binding("ActualWidth"){Source=items});
            items.Children.Add(hint.Gap(22,12));
        }
        foreach(var path in Files.Sorted(files,Tile.Sort).Take(500)){
            var card=Entry(path,Files.Title(path));
            card.Mark(keep.Contains(path));items.Children.Add(card);
        }
        if(pivot!=null&&!Cards.Any(c=>c.Path==pivot))pivot=null;
        if(files.Length>500)items.Children.Add(Caption("当前显示前 500 项，请通过设置中心查找。",12));
        if(IsVisible)Schedule();
    }
    TextBlock Caption(string s,double size){
        var text=Txt(s,size,ink);text.Effect=label.Effect;captions.Add(text);return text;
    }
    IconCard Entry(string path,string name){
        double size=Profile.FollowDesktopSize?Manager.DesktopIconPixels/VisualTreeHelper.GetDpi(this).DpiScaleX:Profile.IconSize;
        var icon=new Grid{Height=size+2,Width=size+4};
        var text=Caption(name,12);text.TextWrapping=TextWrapping.NoWrap;text.TextTrimming=TextTrimming.CharacterEllipsis;text.TextAlignment=TextAlignment.Center;
        var entry=new IconCard(path,Stack(icon,text.Gap(5)),5);
        icon.Children.Add(Glyph("\uE8A5",size-2,"#A7D8E2"));
        var image=new Image{Width=size,Height=size,Stretch=Stretch.Uniform,SnapsToDevicePixels=true};
        RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
        image.Loaded+=(_,_)=>{
            if(Profile.FollowDesktopSize){
                var pixels=Manager.DesktopIconPixels;
                size=pixels/VisualTreeHelper.GetDpi(this).DpiScaleX;
                icon.Width=size+4;icon.Height=size+2;image.Width=image.Height=size;
                entry.Width=Math.Max(74,size+20);
            }
            int sourcePixels=Profile.FollowDesktopSize?Manager.DesktopIconPixels:
                (int)Math.Round(size*VisualTreeHelper.GetDpi(this).DpiScaleX);
            if(image.Source==null)Files.FillIcon(image,path,icon.Children[0],sourcePixels);
        };
        icon.Children.Add(image);
        if(!Profile.ArrowsOff&&Files.Shortcut(path)){
            var arrow=Box(Glyph("\uE8A7",10,"#1C66C4"),"White",2,1);
            arrow.VerticalAlignment=VerticalAlignment.Bottom;arrow.HorizontalAlignment=HorizontalAlignment.Left;
            icon.Children.Add(arrow);
        }
        entry.Width=Math.Max(74,size+(Profile.FollowDesktopSize?20:30));entry.Margin=new(1,3,1,3);entry.ToolTip=path;
        Manager.BindDrag(entry,image,this);
        entry.MouseRightButtonUp+=(_,e)=>{
            e.Handled=true;
            WithMenu(()=>ShellMenu.Show(this,SelectionFor(entry)));
        };
        return entry;
    }
    internal void WithMenu(Action action){
        pending.Stop();menu=true;
        try{action();}finally{menu=false;Schedule();}
    }
    void Popup(ContextMenu m){
        pending.Stop();menu=true;
        m.Placement=PlacementMode.MousePoint;m.PlacementTarget=this;
        m.Closed+=(_,_)=>{menu=false;Schedule();};m.IsOpen=true;
    }
    void OpenMenu(){
        var menu=MenuOf(
            MI(Tile.Folded?"\uE70D":"\uE70E",Tile.Folded?"展开格子":"收起格子",()=>Fold(!Tile.Folded)),
            MI(Tile.Locked?"\uE785":"\uE72E",Tile.Locked?"解锁格子":"锁定格子",ToggleLock));
        if(!Tile.Locked)menu.Items.Add(MI("\uE8AC","重命名",()=>Dispatcher.BeginInvoke(BeginEdit)));
        menu.Items.Add(MI("\uE790","格子外观…",()=>Manager.ShowSettings(Settings.StylePage,Tile)));
        var sort=MI("\uE8CB","排列方式",()=>{});
        var choices=new[]{"手动","名称","类型","修改时间"};
        var icons=new[]{"\uE7C9","\uE8D2","\uE8A5","\uE823"};
        for(int i=0;i<choices.Length;i++){
            int k=i;
            sort.Items.Add(MI(icons[i],choices[i],()=>{Tile.Sort=k;Manager.Changed();Refresh();},Tile.Sort==k));
        }
        menu.Items.Add(sort);
        menu.Items.Add(Divider());
        menu.Items.Add(MI("\uE73F","自动收起",()=>{Tile.Auto=!(Tile.Auto??Profile.AutoFold);Manager.Changed();Schedule();},Tile.Auto??Profile.AutoFold));
        menu.Items.Add(MI("\uE8B1","跟随全局收起设置",()=>{Tile.Auto=null;Manager.Changed();Schedule();},Tile.Auto==null));
        if(Tile.Mapped)menu.Items.Add(MI("\uE8B7","打开映射目录",()=>Native.Open(Tile.Folder)));
        menu.Items.Add(Divider());
        menu.Items.Add(MI("\uE710","新建格子",()=>Manager.Create(false)));
        menu.Items.Add(MI("\uE8A7","新建应用快捷方式…",()=>Dispatcher.BeginInvoke(()=>WithMenu(()=>Manager.NewShortcut(this)))));
        menu.Items.Add(MI("\uE738","移除格子…",()=>Manager.Remove(Tile),danger:true));
        menu.Items.Add(Divider());
        menu.Items.Add(MI("\uE713","设置中心",()=>Manager.ShowSettings()));
        if(Manager.Complete)menu.Items.Add(MI("\uE7F4","恢复原生图标",()=>Manager.GroupIcons(false)));
        menu.Items.Add(MI("\uE7E8","退出栖格桌面",Manager.Quit));
        Popup(menu);
    }
}
