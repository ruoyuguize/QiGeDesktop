using Area=System.Drawing.Rectangle;
using Pt=QiGe.Native.Pt;

namespace QiGe;

// Observe only the primary button edge while QiGe owns visible desktop icons.
// Leave the mouse and its capture with Explorer / Wallpaper Engine.
internal sealed partial class Manager {
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    static bool Down(int key)=>GetAsyncKeyState(key)<0;
    static ModifierKeys SelectionKeys()=>(Down(0x11)?ModifierKeys.Control:0)|(Down(0x10)?ModifierKeys.Shift:0);
    readonly HashSet<string> selected=new(StringComparer.OrdinalIgnoreCase);
    DispatcherTimer? selectionTimer;
    internal bool WatchesDesktopSelection=>selectionTimer?.IsEnabled==true;
    bool primaryDown,escapeHeld;
    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
    bool shellKeys,deleteHeld;
    bool DesktopHasFocus()=>IsDesktopWindow(GetForegroundWindow());
    // Marquee input stays with Explorer. Only observe a fresh Delete press
    // while that same desktop selection still has the foreground.
    void SampleDesktopDelete(){
        if(!shellKeys)return;
        if(!FreshDesktopDelete(DesktopHasFocus(),Down(0x2E))||
           SelectionKeys()!=ModifierKeys.None||Down(0x12)||Down(0x5B)||Down(0x5C))return;
        var owner=loose.Values.FirstOrDefault(i=>i.IsVisible&&i.Marked);
        if(owner!=null)DeleteSelection(owner);
    }
    bool FreshDesktopDelete(bool focused,bool down){
        if(!shellKeys||selected.Count==0||!focused){shellKeys=false;return false;}
        bool pressed=down&&!deleteHeld;
        deleteHeld=down;
        return pressed;
    }
    Pt? origin;
    Pt lastPointer;
    HashSet<string>? previousSelection;
    ModifierKeys selectionKeys;
    SelectionFrame? frame;
    readonly List<(string path,Area bounds)> candidates=new();

    void WatchSelection(){
        if(!Complete||loose.Count==0){StopSelection();return;}
        if(Preview||selectionTimer?.IsEnabled==true)return;
        primaryDown=PrimaryPressed();
        selectionTimer??=Timer(15,SampleSelection);
        selectionTimer.Start();
    }
    static bool PrimaryPressed()=>Down(Forms.SystemInformation.MouseButtonsSwapped?2:1);
    void StopSelection(){
        selectionTimer?.Stop();
        EndSelection(false);
        ClearSelection();
    }
    void SetSelected(string path,bool value){
        if(!loose.TryGetValue(path,out var icon))return;
        if(value?selected.Add(path):selected.Remove(path))icon.Mark(value);
    }
    void ClearSelection(){
        shellKeys=false;
        foreach(var path in selected)
            if(loose.TryGetValue(path,out var icon))icon.Mark(false);
        selected.Clear();
    }
    void SelectOnly(string path){
        if(selected.Count==1&&selected.Contains(path))return;
        ClearSelection();SetSelected(path,true);
    }
    // Preserve an existing selection on press until we know whether this is
    // a click on one item or a drag of the entire selection.
    bool PressIcon(string path,ModifierKeys keys){
        SelectPane(null);
        EndSelection(true);
        shellKeys=false;
        if((keys&ModifierKeys.Control)!=0)SetSelected(path,!selected.Contains(path));
        else if((keys&ModifierKeys.Shift)!=0)SetSelected(path,true);
        else if(!selected.Contains(path))SelectOnly(path);
        else return selected.Count>1;
        return false;
    }
    internal string[] SelectionFor(string path){
        SelectPane(null);
        if(!selected.Contains(path))SelectOnly(path);
        return loose.Where(k=>selected.Contains(k.Key)).OrderBy(k=>k.Value.Placed?.X)
            .ThenBy(k=>k.Value.Placed?.Y).Select(k=>k.Key).ToArray();
    }
    void SampleSelection(){
        bool down=PrimaryPressed(),wasDown=primaryDown;
        primaryDown=down;
        if(!Complete||!Available||loose.Count==0){StopSelection();return;}
        if(Deleting||ShellMenu.Showing)return;
        if(draggingItem||Mouse.Captured!=null||layerRetry.IsEnabled){
            EndSelection(true);return;
        }
        bool escape=(origin!=null||selected.Count>0)&&Down(0x1B)&&
            (origin!=null||DesktopHasFocus()||loose.Values.Any(icon=>icon.IsActive));
        if(!escape)escapeHeld=false;
        if(escape&&!escapeHeld){
            escapeHeld=true;
            if(origin!=null)EndSelection(true);else ClearSelection();
            return;
        }
        if(origin==null&&!down)SampleDesktopDelete();
        if(origin==null&&(!down||wasDown))return;
        if(!Native.GetCursorPos(out var p)){EndSelection(true);return;}
        if(origin==null){
            TryBeginSelection(p,SelectionKeys());
            return;
        }
        if(Down(Forms.SystemInformation.MouseButtonsSwapped?1:2)){EndSelection(true);return;}
        UpdateSelection(p);
        if(!down)EndSelection(false);
    }
    bool TryBeginSelection(Pt p,ModifierKeys keys){
        if(!IsDesktopPoint(p))return false;
        BeginSelection(p,keys);return true;
    }
    void BeginSelection(Pt start,ModifierKeys keys){
        SelectPane(null);
        origin=lastPointer=start;
        selectionKeys=keys;
        previousSelection=new HashSet<string>(selected,StringComparer.OrdinalIgnoreCase);
        if((keys&(ModifierKeys.Control|ModifierKeys.Shift))==0)ClearSelection();
    }
    internal static Area SelectionArea(Pt a,Pt b)=>Area.FromLTRB(Math.Min(a.X,b.X),Math.Min(a.Y,b.Y),
        Math.Max(a.X,b.X)+1,Math.Max(a.Y,b.Y)+1);
    internal static bool InSelection(bool was,bool hit,ModifierKeys keys)=>
        (keys&ModifierKeys.Control)!=0?was!=hit:(keys&ModifierKeys.Shift)!=0?was||hit:hit;
    void UpdateSelection(Pt point,bool includeCovered=false){
        if(origin is not Pt start||point.X==lastPointer.X&&point.Y==lastPointer.Y)return;
        lastPointer=point;
        var rect=SelectionArea(start,point);
        if(frame==null){
            if(rect.Width<=5&&rect.Height<=5)return;
            foreach(var pair in loose){
                var icon=pair.Value;
                if(!icon.IsVisible||!Native.GetWindowRect(icon.Hwnd,out var r))continue;
                var center=new Pt(r.L+r.W/2,r.T+DesktopIconPixels/2);
                if(!includeCovered&&Native.WindowFromPoint(center)!=icon.Hwnd)continue;
                candidates.Add((pair.Key,new Area(center.X-DesktopIconPixels/2,r.T,DesktopIconPixels,r.H)));
            }
            frame=new SelectionFrame();
            frame.Draw(rect);
            if(!Layer()){EndSelection(true);return;}
        }else frame.Draw(rect);
        foreach(var c in candidates)SetSelected(c.path,InSelection(previousSelection!.Contains(c.path),
            rect.IntersectsWith(c.bounds),selectionKeys));
    }
    void EndSelection(bool cancel,bool? desktopFocus=null){
        if(origin==null)return;
        origin=null;
        frame?.Close();frame=null;
        candidates.Clear();
        if(cancel&&previousSelection!=null){
            ClearSelection();
            foreach(var path in previousSelection)SetSelected(path,true);
        }
        previousSelection=null;
        // Esc restores a previous selection as well as its keyboard behavior.
        shellKeys=selected.Count!=0&&(desktopFocus??DesktopHasFocus());
        deleteHeld=shellKeys&&Down(0x2E);
    }
    // Exercise the same drag and selection state on live icon HWNDs without
    // sending mouse input or executing any verb from the Shell menu.
    async Task CheckDesktopSelection(Tile tile,Action<string> report){
        var icons=loose.Select(k=>{
            Native.GetWindowRect(k.Value.Hwnd,out var r);
            var center=new Pt(r.L+r.W/2,r.T+DesktopIconPixels/2);
            return (path:k.Key,r,center,visible:Native.WindowFromPoint(center)==k.Value.Hwnd);
        }).OrderByDescending(x=>x.visible).ToArray();
        if(icons.Length<2){report("未分组图标少于两个，跳过批量框选。");return;}
        var a=icons[0];
        var b=icons.Skip(1).OrderByDescending(i=>i.visible).ThenBy(i=>
            Math.Abs(i.r.L-a.r.L)+Math.Abs(i.r.T-a.r.T)).First();
        bool includeCovered=!b.visible;
        var first=new Pt(Math.Min(a.r.L,b.r.L)-1,Math.Min(a.r.T,b.r.T)-1);
        var last=new Pt(Math.Max(a.r.R,b.r.R),Math.Max(a.r.B,b.r.B));
        var bounds=SelectionArea(first,last);
        var before=Native.WindowFromPoint(a.center);
        if(a.visible&&TryBeginSelection(a.center,ModifierKeys.None))
            throw new InvalidOperationException("图标点击误触框选");
        bool exposed=TryBeginSelection(first,ModifierKeys.None);
        if(!exposed)BeginSelection(first,ModifierKeys.None);
        UpdateSelection(new Pt(first.X+2,first.Y+1));
        if(frame!=null)throw new InvalidOperationException("单击误触框选");
        UpdateSelection(last,includeCovered);
        await Task.Delay(90);
        if(frame==null||!Native.IsDesktopTool(frame.Hwnd)||!Native.GetWindowRect(frame.Hwnd,out var rect)||
            Math.Abs(rect.W-bounds.Width)>1||Math.Abs(rect.H-bounds.Height)>1||
            !selected.Contains(a.path)||!selected.Contains(b.path)||loose.Any(k=>k.Value.Marked!=selected.Contains(k.Key)))
            throw new InvalidOperationException("框选区域或图标高亮不符合预期");
        if(Native.WindowFromPoint(a.center)!=before||Native.WindowFromPoint(last)==frame.Hwnd)
            throw new InvalidOperationException("框选窗口拦截鼠标");
        var handle=frame.Hwnd;
        EndSelection(false);
        var marked=selected.ToArray();
        if(Native.IsWindow(handle))throw new InvalidOperationException("松开后选框未关闭");
        BeginSelection(last,ModifierKeys.None);UpdateSelection(first,includeCovered);EndSelection(false);
        if(!selected.SetEquals(marked))throw new InvalidOperationException("反向框选不一致");
        BeginSelection(first,ModifierKeys.Control);UpdateSelection(last,includeCovered);
        if(selected.Count!=0)throw new InvalidOperationException("Ctrl 反选失效");
        EndSelection(true);
        if(!selected.SetEquals(marked))throw new InvalidOperationException("取消时未恢复框选");
        BeginSelection(first,ModifierKeys.None);EndSelection(false);
        if(selected.Count!=0||loose.Values.Any(i=>i.Marked))throw new InvalidOperationException("空白单击未取消选择");
        report($"自动排序 {Config.SortsDesktop}，从实际桌面空白处命中 {exposed}。正反向框选 {marked.Length} 项，临时框尺寸、鼠标穿透、选中高亮、反选、取消和释放正常。"+(includeCovered?"遮挡状态下按真实窗口坐标检查。":"使用实际露出的图标。"));
        var links=icons.Select(i=>i.path).Where(Files.Shortcut).ToArray();
        if(links.Length<2)return;
        string x=links[0],y=links.Skip(1).FirstOrDefault(p=>!Profile.Eq(Path.GetDirectoryName(p)??"",Path.GetDirectoryName(x)??""))??links[1];
        PressIcon(x,ModifierKeys.None);PressIcon(y,ModifierKeys.Shift);PressIcon(x,ModifierKeys.Control);
        if(selected.Count!=1||!selected.Contains(y))throw new InvalidOperationException("按键多选不正确");
        PressIcon(x,ModifierKeys.Control);
        if(!PressIcon(x,ModifierKeys.None))throw new InvalidOperationException("拖动前丢失多选项");
        var paths=SelectionFor(x);
        if(paths.Length!=2||ShellMenu.Build(paths,0,default)<=0)throw new InvalidOperationException("多选系统菜单不可用");
        if(loose.ContainsKey(DesktopOrder.Computer)&&Config.SortsDesktop){
            int commands=ShellMenu.Build(new[]{DesktopOrder.Computer,x},0,default);
            if(commands<=0)throw new InvalidOperationException("系统图标与文件的混合菜单不可用");
            report($"此电脑与快捷方式的混合选择可构建系统菜单，共 {commands} 项。");
        }
        int prior=loose.Count;
        if(LinkItems(tile,paths,out var error)!=2)throw new InvalidOperationException("批量入格失败 "+error);
        await Dispatcher.Yield(DispatcherPriority.Loaded);
        if(loose.Count!=prior-2||paths.Any(loose.ContainsKey)||selected.Count!=0)
            throw new InvalidOperationException("批量入格后未去重或未清理选择");
        var pane=Windows.Single(w=>w.Tile==tile);
        var cards=pane.Cards.Where(c=>paths.Contains(c.Path)).ToArray();
        if(cards.Length!=2)throw new InvalidOperationException("未找到格内的两个快捷方式");
        pane.PressIcon(cards[0],ModifierKeys.None);pane.PressIcon(cards[1],ModifierKeys.Control);
        if(pane.SelectedPaths().Length!=2||cards.Any(c=>!c.Marked))throw new InvalidOperationException("格内选择失败");
        var area=Forms.Screen.AllScreens.Last().WorkingArea;
        var drop=new Pt(area.Left+area.Width/2,area.Top+area.Height/2);
        DropOnDesktop(tile,cards[1].Path,drop,pane.SelectionFor(cards[1]));
        await Dispatcher.Yield(DispatcherPriority.Loaded);
        if(pane.SelectedPaths().Length!=0)throw new InvalidOperationException("批量移出后格内选择未清理");
        if(loose.Count!=prior||paths.Any(p=>loose[p].Marked))throw new InvalidOperationException("批量移出后选择未清理");
        if(!DesktopLayout.Auto&&!Config.SortsDesktop){
            var returned=paths.Select(p=>loose[p].Placed!).ToArray();
            if(returned.Select(g=>(g.X,g.Y)).Distinct().Count()!=paths.Length)
                throw new InvalidOperationException("批量拖回后图标重叠");
            report($"手动排列，批量拖回落点所在屏幕 {returned.Count(g=>area.Contains(g.X,g.Y))}/{paths.Length} 项。");
        }
        report("Ctrl、Shift、两项原生菜单、格内多选、批量拖入去重与移出恢复正常。");
    }
    void MoveSelection(string[] paths,string anchor,Pt point){
        if(paths.Length<2){DropOnDesktop(null,anchor,point);return;}
        if(!Complete||DesktopLayout.Auto||Config.SortsDesktop||
           !loose.TryGetValue(anchor,out var source)||source.Placed is not DesktopGlyph start)return;
        foreach(string path in paths){
            if(!loose.TryGetValue(path,out var icon)||icon.Placed is not DesktopGlyph glyph)continue;
            dropped[path]=new System.Drawing.Point(point.X+glyph.X-start.X,point.Y+glyph.Y-start.Y);
        }
        PrioritizeDrop(anchor,paths);
        SyncVirtual();
    }
}

// Size only the current drag rectangle. It is below tiles and other apps,
// cannot activate, and the layered HWND lets pointer input pass through.
internal sealed class SelectionFrame:Window {
    internal readonly nint Hwnd;
    internal SelectionFrame(){
        Title="栖格框选";
        WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
        AllowsTransparency=true;Background=Brushes.Transparent;
        ShowActivated=false;ShowInTaskbar=false;Focusable=false;IsHitTestVisible=false;
        WindowStartupLocation=WindowStartupLocation.Manual;
        Width=Height=1;
        Content=IconCard.SelectionBox();
        Hwnd=new WindowInteropHelper(this).EnsureHandle();
        Native.DesktopWindow(Hwnd,passThrough:true);
    }
    internal void Draw(Area area){
        if(!IsVisible)Show();
        Native.SetWindowPos(Hwnd,0,area.Left,area.Top,area.Width,area.Height,0x0014);
    }
}
