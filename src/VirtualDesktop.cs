namespace QiGe;

// Only cards inside QiGe tiles use this drag gesture. Explorer handles its own
// selection, context menus, desktop keyboard commands and wallpaper input.
internal sealed partial class Manager {
    bool draggingItem;
    internal static bool OpenOnClick(int clicks,ModifierKeys keys)=>clicks==2&&keys==ModifierKeys.None;
    internal TileWindow? TileTarget(TileWindow? source,nint hwnd){
        var target=Windows.FirstOrDefault(w=>w.IsVisible&&w.Hwnd==hwnd);
        // A mapped view can reorder its own cards and supply references to a
        // regular tile. It never accepts new files from another source.
        return target!=null&&(target==source||!target.Tile.Mapped)?target:null;
    }
    internal bool DropInTile(TileWindow? source,TileWindow target,string[] paths,TileSlot? slot){
        if(target==source)return target.Reorder(paths,slot);
        if(target.Tile.Mapped)return false;
        int added=LinkItems(target.Tile,paths,out var error,slot);
        if(error.Length>0)Warn(error);
        return added>0;
    }
    internal void BindDrag(IconCard item,Image image,TileWindow pane){
        var from=pane.Tile;
        string path=item.Path;
        Native.Pt? press=null;
        bool dragging=false,collapse=false,rename=false;
        string[] dragPaths=Array.Empty<string>();
        TileWindow? hover=null;
        DragPreview? preview=null;
        Window? source=null;
        void Cancel(object sender,KeyEventArgs e){
            if(e.Key!=Key.Escape)return;
            e.Handled=true;
            item.ReleaseMouseCapture();
        }
        void Reset(){
            if(source!=null)source.PreviewKeyDown-=Cancel;
            source=null;
            if(dragging){
                draggingItem=false;
                item.ClearValue(UIElement.OpacityProperty);
                ToolTipService.SetIsEnabled(item,true);
                preview?.Close();preview=null;
            }
            press=null;dragging=false;collapse=rename=false;dragPaths=Array.Empty<string>();item.ClearValue(FrameworkElement.CursorProperty);
            hover?.DragHint(false);hover=null;
        }
        TileWindow? At(Native.Pt p)=>TileTarget(pane,Native.WindowFromPoint(p));
        item.MouseLeftButtonDown+=(_,e)=>{
            e.Handled=true;
            var keys=Keyboard.Modifiers&(ModifierKeys.Shift|ModifierKeys.Control);
            rename=e.ClickCount==1&&Keyboard.Modifiers==ModifierKeys.None&&item.Marked&&
                e.OriginalSource is TextBlock&&pane.SelectedPaths().Length==1;
            collapse=pane.PressIcon(item,keys);
            var owner=Window.GetWindow(item);
            owner?.Activate();item.Focus();
            if(!item.Marked)return;
            if(OpenOnClick(e.ClickCount,keys)){OpenItem(pane,path);return;}
            if(Native.GetCursorPos(out var p)&&item.CaptureMouse()){
                press=p;source=owner;
                if(source!=null)source.PreviewKeyDown+=Cancel;
            }
        };
        item.MouseMove+=(_,e)=>{
            if(press==null)return;
            if(e.LeftButton!=MouseButtonState.Pressed){item.ReleaseMouseCapture();return;}
            if(!Native.GetCursorPos(out var p))return;
            if(!dragging&&Math.Abs(p.X-press.Value.X)<5&&Math.Abs(p.Y-press.Value.Y)<5)return;
            if(!dragging){
                draggingItem=dragging=true;
                ToolTipService.SetIsEnabled(item,false);
                dragPaths=pane.SelectionFor(item);
                preview=new DragPreview(path,image,p,dragPaths.Length);
                item.Opacity=.4;
            }else preview?.Follow(p);
            var next=At(p);
            if(next!=hover){hover?.DragHint(false);hover=next;hover?.DragHint(true);}
            next?.InsertAt(p,next==pane);
            item.Cursor=next!=null||(!from.Mapped&&IsDesktopPoint(p))?Cursors.Hand:Cursors.No;
        };
        item.LostMouseCapture+=(_,_)=>Reset();
        item.Unloaded+=(_,_)=>{if(item.IsMouseCaptured)item.ReleaseMouseCapture();else if(press!=null)Reset();};
        item.MouseLeftButtonUp+=(_,e)=>{
            if(press==null)return;
            e.Handled=true;
            bool clicked=!dragging,edit=rename&&!dragging&&item.IsMouseOver;
            bool finish=Native.GetCursorPos(out var p)&&dragging;
            var target=finish?At(p):null;
            var slot=target?.InsertAt(p,target==pane);
            var destination=target?.TabAt(p)??-1;
            var paths=dragPaths;
            if(!dragging&&collapse){
                pane.SelectOnly(item);
            }
            item.ReleaseMouseCapture();
            target?.DragHint(false);
            if(clicked&&!Paused&&!quitting)pane.RevealIconName(item);
            if(edit&&!Paused&&!quitting)pane.ScheduleItemRename(item);
            if(!finish||Paused||quitting)return;
            if(target!=null){
                // Rebuild the cards only after the source has released capture.
                if(destination>=0){
                    if(target==pane){target.MoveTabItems(paths,destination);return;}
                    target.SwitchTab(destination);
                }
                DropInTile(pane,target,paths,slot);
            }else if(!from.Mapped&&IsDesktopPoint(p)){
                RemovePaths(from,paths.OrderByDescending(x=>Profile.Eq(path,x)).ToArray(),p);
            }
        };
    }
    bool IsDesktopPoint(Native.Pt p)=>IsDesktopWindow(Native.WindowFromPoint(p));
    bool IsDesktopWindow(nint hwnd){
        if(host==0||hwnd==0)return false;
        var root=Native.GetAncestor(hwnd,2);
        if(hwnd==host||root==host)return true;
        // When Windows hides desktop icons, the window under a wallpaper
        // can belong to a different desktop host. Exclude app windows and
        // Explorer directory windows, including on a secondary display.
        if(root==0||Native.ClassName(root) is not ("Progman" or "WorkerW"))return false;
        Native.GetWindowThreadProcessId(host,out var shellPid);
        Native.GetWindowThreadProcessId(root,out var pid);
        return pid!=0&&pid==shellPid;
    }
}
