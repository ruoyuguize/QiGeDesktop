namespace QiGe;

// Publish the actual file names, including the .lnk or .url itself. Explorer
// can paste the selection even after its menu, tile and owning process close.
internal static class FileClipboard {
    internal enum Transfer { Copy=1,Cut=2 } // DROPEFFECT_COPY / DROPEFFECT_MOVE
    internal static Transfer? ForKey(Key key,ModifierKeys modifiers,bool repeat){
        if(repeat||modifiers!=ModifierKeys.Control)return null;
        return key switch{Key.C or Key.Insert=>Transfer.Copy,Key.X=>Transfer.Cut,_=>null};
    }
    internal static Transfer? ForVerb(string? verb)=>
        string.Equals(verb,"copy",StringComparison.OrdinalIgnoreCase)?Transfer.Copy:
        string.Equals(verb,"cut",StringComparison.OrdinalIgnoreCase)?Transfer.Cut:null;

    [DllImport("kernel32.dll")] static extern nint GlobalAlloc(uint flags,nuint length);
    [DllImport("kernel32.dll")] static extern nint GlobalLock(nint handle);
    [DllImport("kernel32.dll")] static extern bool GlobalUnlock(nint handle);
    [DllImport("kernel32.dll")] internal static extern nint GlobalFree(nint handle);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern uint RegisterClipboardFormat(string name);
    [DllImport("user32.dll")] static extern bool OpenClipboard(nint owner);
    [DllImport("user32.dll")] static extern bool EmptyClipboard();
    [DllImport("user32.dll")] static extern nint SetClipboardData(uint format,nint data);
    [DllImport("user32.dll")] static extern bool CloseClipboard();

    static nint Allocate(int bytes,Action<nint> write){
        const uint moveableZeroed=0x42;
        var handle=GlobalAlloc(moveableZeroed,(nuint)bytes);
        if(handle==0)throw new OutOfMemoryException();
        try{
            var address=GlobalLock(handle);
            if(address==0)throw new OutOfMemoryException();
            try{write(address);}finally{GlobalUnlock(handle);}
            return handle;
        }catch{GlobalFree(handle);throw;}
    }
    internal static nint FileList(string[] paths){
        if(paths.Length==0||paths.Any(p=>string.IsNullOrEmpty(p)||!Platform.Absolute(p)||p.IndexOf('\0')>=0))
            throw new IOException("请选择文件、文件夹或快捷方式。");
        // DROPFILES is 20 bytes on both x86 and x64. The UTF-16 list ends in
        // a second NUL. No parsing of a link or file transfer takes place.
        const int header=20;
        var names=(string.Join("\0",paths)+"\0\0").ToCharArray();
        return Allocate(checked(header+2*names.Length),address=>{
            Marshal.WriteInt32(address,header);
            Marshal.WriteInt32(address,16,1); // fWide
            Marshal.Copy(names,0,address+header,names.Length);
        });
    }
    internal static void Publish(nint owner,string[] paths,Transfer operation){
        const uint CF_HDROP=15;
        Native.GetWindowThreadProcessId(owner,out var pid);
        if(owner==0||pid!=Platform.GetCurrentProcessId())return;
        uint preferred=RegisterClipboardFormat("Preferred DropEffect");
        if(preferred==0)throw new IOException("Windows 文件剪贴板格式不可用。");
        nint files=0,effect=0;
        try{
            // Prepare both allocations before opening or replacing existing data.
            files=FileList(paths);
            effect=Allocate(sizeof(int),p=>Marshal.WriteInt32(p,(int)operation));
            for(int i=0;!OpenClipboard(owner);i++){
                if(i>=6)throw new IOException("剪贴板正被其他程序占用，请稍后重试。");
                Thread.Sleep(10);
            }
            try{
                if(!EmptyClipboard()||SetClipboardData(preferred,effect)==0)
                    throw new IOException("无法写入文件操作，请重试。");
                effect=0; // Windows owns each successful allocation.
                if(SetClipboardData(CF_HDROP,files)==0){
                    EmptyClipboard();
                    throw new IOException("无法将所选文件放入剪贴板。");
                }
                files=0;
            }finally{CloseClipboard();}
        }finally{
            if(effect!=0)GlobalFree(effect);
            if(files!=0)GlobalFree(files);
        }
    }
}

internal sealed partial class TileWindow {
    void BindClipboard(){
        PreviewKeyDown+=(_,e)=>{
            var operation=FileClipboard.ForKey(e.Key,Keyboard.Modifiers,e.IsRepeat);
            if(operation==null||e.Handled||!IsActive||!IsVisible||IsBusy||Tile.Folded||
               Manager.Deleting||Manager.Paused||Manager.Hidden||Manager.Preview||
               ShellMenu.Showing||Mouse.Captured!=null||Keyboard.FocusedElement is TextBoxBase)return;
            var paths=SelectedPaths();
            if(paths.Length==0)return;
            e.Handled=true;
            Run(()=>FileClipboard.Publish(Hwnd,paths,operation.Value));
        };
    }
}
