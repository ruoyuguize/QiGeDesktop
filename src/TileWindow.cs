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
    TextBlock? notice;
    string ink="White";
    readonly DispatcherTimer pending=new(DispatcherPriority.Input);
    Native.Pt anchor;
    Native.RectI before;
    double dragScale;
    bool moving,dragged,busy,menu,opening,closed,renameClick,editing;
    public bool IsBusy=>moving||busy||menu||editing||itemEdit!=null||resize.IsDragging||surface.IsMouseCaptured||scroll.IsMouseCaptureWithin;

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
            if(!IsBusy)Manager.ForgetPane(this);
            EndEdit(true);
        };
        PreviewMouseDown+=(_,_)=>{if(editing&&!editor.IsMouseOver)EndEdit(true);};
        var grab=Box(title,"Transparent",0,0);
        grab.Height=Bar;grab.VerticalAlignment=VerticalAlignment.Top;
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
        frame.SizeChanged+=(_,e)=>{if(e.WidthChanged&&Tile.Tabs!=null)SyncTabs();};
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
        BindSelection();BindClipboard();BindItemEditing();BindIconViewport();
        BindResize();
        Grid.SetRowSpan(dropEdge,2);
        frame.Children.Add(dropEdge);
        // Keep the outline above the content and exactly the size of the shell.
        // Paint the tint beneath it, including at very low opacity.
        Grid.SetRowSpan(rim,2);frame.Children.Add(rim);
        shell=Box(frame,"Transparent",12,0);shell.ClipToBounds=true;Content=shell;
        shell.SizeChanged+=(_,_)=>ClipCorners();
        MouseEnter+=(_,_)=>Schedule();MouseLeave+=(_,_)=>Schedule();
        SourceInitialized+=(_,_)=>{Hwnd=Native.Handle(this);Native.DesktopWindow(Hwnd);HwndSource.FromHwnd(Hwnd)?.AddHook(WndProc);UpdateBackdrop();};
        Closing+=(_,_)=>{if(!Manager.ScreenLayoutPending&&CaptureLayout())Manager.Changed();};
        Closed+=(_,_)=>{closed=true;CancelFolder();Manager.ForgetPane(this);pending.Stop();Hwnd=0;backdrop.Dispose();};
        IsVisibleChanged+=(_,_)=>{
            UpdateBackdrop();
            if(!IsVisible){SuspendFolderRead();Manager.ForgetPane(this);pending.Stop();DragHint(false);}
            else Schedule();
        };
        AllowDrop=!tile.Mapped;
        PreviewDragEnter+=DragOverTile;
        PreviewDragOver+=DragOverTile;
        PreviewDragLeave+=(_,_)=>DragHint(false);
        PreviewDrop+=(_,e)=>{
            e.Handled=true;e.Effects=DragDropEffects.None;
            if(itemEdit!=null)return;
            try{
                var point=e.GetPosition(surface);
                var tab=TabAt(point);
                if(tab>=0&&TileFiles.Effect(e.Data,e.AllowedEffects,Tile)!=DragDropEffects.None)SwitchTab(tab);
                var slot=tab>=0?null:InsertAt(point);
                e.Effects=manager.DropItems(Tile,e.Data,e.AllowedEffects,out var error,slot);
                if(error.Length>0)Dispatcher.BeginInvoke(()=>Warn(error));
            }catch(Exception ex){Dispatcher.BeginInvoke(()=>Warn(ex.Message));}
            finally{DragHint(false);Schedule();}
        };
        Refresh();
    }
    void DragOverTile(object sender,DragEventArgs e){
        e.Handled=true;
        if(itemEdit!=null){e.Effects=DragDropEffects.None;return;}
        e.Effects=ExternalDrag(e.Data,e.AllowedEffects);
        if(e.Effects!=DragDropEffects.None)InsertAt(e.GetPosition(surface));
    }
    internal bool ShowingHint=>dropEdge.IsVisible&&busy;
    internal DragDropEffects ExternalDrag(IDataObject data,DragDropEffects allowed){
        var effect=TileFiles.Effect(data,allowed,Tile);
        DragHint(effect!=DragDropEffects.None);
        return effect;
    }
    internal void DragHint(bool on){
        if(!on)ClearInsertion();
        if(on==busy)return;
        busy=on;
        if(on){pending.Stop();if(Tile.Folded)Fold(false);}
        dropEdge.Visibility=on?Visibility.Visible:Visibility.Collapsed;
        PaintBorder();
        if(!on)Schedule();
    }
    void PaintBorder(){
        rim.Opacity=busy?1:Profile.EdgeOpacityOf(Tile)/100d;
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
        resize.Radius=radius;
        resize.InvalidateVisual();
    }
    static bool IsButton(DependencyObject? n){
        for(;n is Visual;n=VisualTreeHelper.GetParent(n))if(n is Button)return true;return false;
    }
    bool focusingSelection;
    internal void FocusSelection(FrameworkElement target){
        if(target.IsKeyboardFocused&&IsActive)return;
        if(IsActive){target.Focus();return;}
        focusingSelection=true;
        try{
            Activate();
            target.Focus();
        }finally{
            focusingSelection=false;
            // Windows may change the stacking order even without sending
            // WM_WINDOWPOSCHANGED. Repair the complete band before capture.
            Manager.Layer();
        }
    }
    nint WndProc(nint h,int msg,nint wp,nint lp,ref bool handled) {
        // Keyboard focus is needed for Delete/F2. Keep activation from lifting
        // just the WPF surface above its separate composition backdrop.
        if(msg==0x0046&&focusingSelection&&lp!=0){
            // WINDOWPOS.flags follows two HWNDs and four signed coordinates.
            int offset=2*IntPtr.Size+4*sizeof(int);
            const int noZOrder=0x0004,noActivate=0x0010;
            int flags=Marshal.ReadInt32(lp,offset);
            if((flags&(noActivate|noZOrder))==0)Marshal.WriteInt32(lp,offset,flags|noZOrder);
        }
        if(msg==0x001A||msg==0x007E)Manager.QueueWorkAreaCheck(); // Setting or display change
        if(msg==0x0047||msg==0x0005)UpdateBackdrop(); // WM_WINDOWPOSCHANGED / WM_SIZE
        if(msg==0x21&&!editing&&itemEdit==null){handled=true;return 3;} // MA_NOACTIVATE except during inline editing
        if(msg==0x1F){if(moving)Mouse.Capture(null);if(resize.IsDragging)resize.CancelDrag();}
        // WM_DPICHANGED arrives before WPF has updated its transform. A move
        // between screens can leave the tile's logical size unchanged.
        if(msg==0x02E0)Dispatcher.BeginInvoke(()=>{
            if(closed)return;
            Place();IconOptionsChanged();
        });
        return 0;
    }
    internal void MoveRaw(int x,int y)=>Native.SetWindowPos(Hwnd,0,x,y,0,0,0x15);
    double WindowScale(){
        uint dpi=Native.GetDpiForWindow(Hwnd);
        return dpi>0?dpi/96.0:VisualTreeHelper.GetDpi(this).DpiScaleX;
    }
    bool SnapEnabled=>Profile.SnapTiles&&(Keyboard.Modifiers&ModifierKeys.Alt)==0;
    IEnumerable<(Pixels Visible,Pixels Open)> Neighbours(Pixels area,double scale){
        foreach(var other in Manager.Windows){
            if(other==this||!other.IsVisible||other.closed)continue;
            nint h=other.Hwnd;
            if(h==0||Native.IsIconic(h)||!Native.GetWindowRect(h,out var r)||r.W<=0||r.H<=0||
               !area.Contains(r.L+r.W/2,r.T+r.H/2))continue;
            var visible=new Pixels(r.L,r.T,r.W,r.H);
            yield return (visible,other.Tile.Folded?TileAlignment.Expanded(visible,other.Tile.Height,area,scale):visible);
        }
    }
    void EnterMonitor(Forms.Screen screen){
        if(Profile.Eq(Forms.Screen.FromHandle(Hwnd).DeviceName,screen.DeviceName))return;
        // Move fully onto the target first so GetDpiForWindow reports its scale,
        // even when restoring a very large tile onto a smaller monitor.
        var a=Manager.AreaFor(screen);
        Native.SetWindowPos(Hwnd,0,a.X,a.Y,Math.Min(a.Width,Tile.Width),
            Math.Min(a.Height,Tile.Folded?Bar:Tile.Height),0x14);
    }
    void DragTo(Native.Pt now,bool finish){
        if(Tile.Locked)return;
        var screen=Forms.Screen.FromPoint(new System.Drawing.Point(now.X,now.Y));
        if(finish)EnterMonitor(screen);
        double scale=WindowScale();
        var area=Manager.AreaFor(screen);
        var size=TileAlignment.Resolve(Tile,area,scale);
        var raw=new Pixels(now.X-(int)Math.Round((anchor.X-before.L)*scale/dragScale),
            now.Y-(int)Math.Round((anchor.Y-before.T)*scale/dragScale),size.Width,size.Height);
        var rect=raw;
        if(SnapEnabled){
            var peers=Neighbours(area,scale).ToArray();
            rect=TileAlignment.Snap(raw,area,scale,peers.Select(p=>p.Visible),true);
            if(peers.Length>=2)
                rect=TileAlignment.EqualGaps(raw,rect,Tile.Height,area,scale,peers.Select(p=>p.Open).ToArray());
        }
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
        var a=Manager.AreaFor(s);
        if(a.Width<=0||a.Height<=0)return;
        EnterMonitor(s);
        double scale=WindowScale();
        lastProjection=WorkOffset(s,a,scale);
        lastArea=a;WorkAreaPending=false;
        var rect=TileAlignment.Resolve(Tile,a,scale,lastProjection);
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
        var area=Manager.Preview?s.WorkingArea:WorkArea.Read(s,WorkArea.Trays());
        if(!area.IntersectsWith(rect))return false;
        // Never save a shell-projected position or a transition frame on exit.
        if(!Manager.Preview&&!dragged&&(WorkAreaPending||(!lastArea.IsEmpty&&lastArea!=area)))return false;
        return Manager.Projection.Capture(Tile,s.DeviceName,area,WindowScale(),rect,dragged,lastProjection);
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
        if(folded&&itemEdit!=null&&!FinishItemRename(true))return;
        CancelSlowRename();HideIconName();
        pending.Stop();
        var opening=Tile.Folded&&!folded;
        if(folded)SuspendFolderRead();
        Tile.Folded=folded;Height=folded?Bar:Tile.Height;
        if(!folded&&(cardsDormant||folderStale))Refresh();else SyncHeader();
        Place();
        // Only fade the contents. The desktop can immediately receive input
        // outside the final bounds, including immediately after folding.
        if(opening&&Profile.FadeOnOpen&&!IsBusy&&!Manager.Preview&&SystemParameters.ClientAreaAnimation){
            surface.BeginAnimation(OpacityProperty,new System.Windows.Media.Animation.DoubleAnimation(
                .48,1,TimeSpan.FromMilliseconds(100)){FillBehavior=System.Windows.Media.Animation.FillBehavior.Stop});
        }else surface.BeginAnimation(OpacityProperty,null);
        Manager.Changed();
        // A warm open can reuse every card and never call RenderContents.
        // If the pointer is already outside, there may be no MouseLeave
        // event to start the closing timer. Respect hover, drag and editing.
        if(opening&&!Tile.Folded&&!pending.IsEnabled)Schedule();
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
        editor.FontSize=label.FontSize=Profile.TitleSizeOf(Tile);
        var color=Profile.ColorOf(Tile);int alpha=Profile.OpacityOf(Tile);
        var nextInk=OnColor(color,alpha);
        bool recolor=nextInk!=ink||(label.Effect!=null)!=(alpha<55);
        ink=nextInk;
        shell.Background=Glass.Tint(color,alpha,Profile.FrostedOf(Tile));
        PaintBorder();
        ClipCorners();
        label.Foreground=scroll.Foreground=B(ink);
        if(recolor){
            var contrast=alpha<55?new System.Windows.Media.Effects.DropShadowEffect{BlurRadius=4,ShadowDepth=1,Opacity=.95}:null;
            contrast?.Freeze();
            label.Effect=contrast;
            void Paint(TextBlock c){c.Foreground=label.Foreground;c.Effect=contrast;}
            if(notice!=null)Paint(notice);
            foreach(var card in Cards)if(card.Caption is {} text)Paint(text);
        }
        menuButton.Content=Glyph("\uE712",14,ink);
        SyncHeader();
    }
    void SyncHeader(){
        SyncTabs();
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
        if((Tile.Folded||Tile.Locked)&&resize.IsDragging)resize.CancelDrag();
        resize.Visibility=Tile.Folded||Tile.Locked?Visibility.Collapsed:Visibility.Visible;
    }
    internal void Refresh(){
        if(closed)return;
        if(itemEdit!=null){refreshAfterEdit=true;return;}
        if(Tile.Mapped&&!Manager.Preview){
            if(Tile.Folded||Manager.Hidden||(!IsVisible&&IsLoaded)){
                CancelFolder();folderStale=true;Sync();
            }else BeginFolderRead();
            return;
        }
        CancelFolder();folderStale=false;
        RenderContents();
    }
    void RenderContents(string[]? mapped=null,string? err=null){
        pending.Stop();Sync();
        if(DeferCards()){
            ClearCards(true);
            if(IsVisible)Schedule();
            return;
        }
        cardsDormant=false;
        var files=mapped??(Tile.Tabs==null?Manager.Paths(Tile,out err):TileFiles.VisiblePage(Tile));
        if(files.Length==0||err!=null){
            ClearCards(false);
            var hint=notice=Caption(err??(Tile.Mapped?"这个目录暂时为空":"将桌面项目拖到这里收纳\n其他目录的文件只添加引用"),12.5);
            hint.TextAlignment=TextAlignment.Center;
            hint.SetBinding(WidthProperty,new System.Windows.Data.Binding("ActualWidth"){Source=items});
            items.Children.Add(hint.Gap(22,12));
            pivot=null;
        }else{
            var ordered=mapped??DisplayOrder(files,Tile.Sort,Tile.Mapped?Tile.MappedOrder:null).Take(500).ToArray();
            UpdateCards(ordered,files.Length>500);
        }
        if(deferredOffset>0){scroll.ScrollToVerticalOffset(deferredOffset);deferredOffset=0;}
        if(IsVisible)Schedule();
    }
    TextBlock Caption(string s,double size){
        var text=Txt(s,size,ink);text.Effect=label.Effect;return text;
    }
    IconCard Entry(string path,string name,double size){
        var entry=new IconCard(path,name);
        SizeCard(entry,size);
        IconLabel.BindToolTip(entry);
        Manager.BindDrag(entry,entry.Image,this);
        ShellMenu.Bind(entry,this,()=>SelectionFor(entry));
        return entry;
    }
    // Keep native actions and automation names available even before a row
    // is rendered. Only construct the heavy visual subtree on first use.
    void PrepareCard(IconCard card){
        if(card.Caption!=null)return;
        var image=card.Image;
        var icon=new Grid{Height=image.Height+2,Width=image.Width+4};
        RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
        icon.Children.Add(image);
        var text=card.Caption=Caption(card.DisplayName,12);
        IconLabel.Format(text);
        card.Child=Stack(icon,text.Gap(2));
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
        menu.Items.Add(AlignmentMenu());
        if(!Tile.Mapped)menu.Items.Add(TabMenu());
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
#if QIGE_VIRTUAL
        menu.Items.Add(MI("\uE91B","纯净壁纸模式",()=>Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle,new Action(Manager.ToggleClean))));
#endif
        menu.Items.Add(MI("\uE713","设置中心",()=>Manager.ShowSettings()));
        menu.Items.Add(MI("\uE7E8","退出整理",()=>Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle,new Action(Manager.Quit))));
        Popup(menu);
    }
}
