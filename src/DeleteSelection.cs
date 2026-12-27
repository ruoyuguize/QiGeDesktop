using Microsoft.Win32.SafeHandles;

namespace QiGe;

// Use the selected Shell items themselves. Resolving .lnk targets here would
// delete the referenced documents or applications instead of the shortcuts.
internal static class RecycleBin {
    [ComImport,Guid("3AD05575-8857-4850-9277-11B85BDB8E09")]
    class FileOperation {}
    [ComImport,Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFileOperation {
        void Advise();void Unadvise();
        void SetOperationFlags(uint flags);
        void SetProgressMessage();void SetProgressDialog();void SetProperties();
        void SetOwnerWindow(nint hwnd);
        void ApplyPropertiesToItem();void ApplyPropertiesToItems();
        void RenameItem();void RenameItems();void MoveItem();void MoveItems();void CopyItem();void CopyItems();
        void DeleteItem([MarshalAs(UnmanagedType.Interface)]DesktopView.IShellItem item,nint sink);
        void DeleteItems();void NewItem();
        void PerformOperations();
        void GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)]out bool aborted);
    }

    internal static string? Check(string[] paths){
        if(paths.Length==0||paths.Any(p=>!Platform.Absolute(p)))
            return "“此电脑”、回收站等系统图标不支持用 Delete 删除。请只选择文件、文件夹或快捷方式。";
        foreach(var path in paths){
            if(path[1]!=':'||!Profile.Eq(Path.GetFullPath(path),path)||
               string.IsNullOrEmpty(Path.GetFileName(path))||new DriveInfo(path.Substring(0,3)).DriveType!=DriveType.Fixed)
                return "Delete 仅支持本地固定磁盘上的普通项目。请检查选择，或使用 Windows 右键菜单。";
            if(!TileFiles.Exists(path))return "选中的项目已发生变化，请刷新后重新选择。";
        }
        return null;
    }
    // Capture the item itself (including a reparse point), never the link target.
    // A path alone cannot tell us if it was replaced while the dialog was open.
    [StructLayout(LayoutKind.Sequential)]
    struct HandleInfo {
        public uint Attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME Created,Accessed,Written;
        public uint Volume,SizeHigh,SizeLow,Links,IndexHigh,IndexLow;
    }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true,ExactSpelling=true)]
    static extern SafeFileHandle CreateFileW(string path,uint access,FileShare share,nint security,
        FileMode mode,uint flags,nint template);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool GetFileInformationByHandle(SafeFileHandle handle,out HandleInfo info);
    internal readonly record struct Stamp(uint Volume,ulong Index,ulong Created,ulong Written,ulong Size,uint Type);
    internal static Stamp Identify(string path){
        const uint backupSemantics=0x02000000,openReparsePoint=0x00200000;
        using var handle=CreateFileW(path,0,FileShare.ReadWrite|FileShare.Delete,0,FileMode.Open,
            backupSemantics|openReparsePoint,0);
        if(handle.IsInvalid||!GetFileInformationByHandle(handle,out var info))
            throw new IOException("无法核对项目，请刷新后重新选择。\n"+path);
        static ulong Pair(uint high,uint low)=>((ulong)high<<32)|low;
        static ulong Time(System.Runtime.InteropServices.ComTypes.FILETIME t)=>Pair((uint)t.dwHighDateTime,(uint)t.dwLowDateTime);
        return new Stamp(info.Volume,Pair(info.IndexHigh,info.IndexLow),Time(info.Created),Time(info.Written),
            Pair(info.SizeHigh,info.SizeLow),info.Attributes&(uint)(FileAttributes.Directory|FileAttributes.ReparsePoint));
    }
    internal static bool Matches(string[] paths,Stamp[] expected)=>
        paths.Length==expected.Length&&paths.Select(Identify).SequenceEqual(expected);

    internal static Window Confirmation(Window owner,string[] paths){
        bool links=paths.All(p=>Files.Shortcut(p)&&!Directory.Exists(p));
        var prompt=new Window{ShowInTaskbar=false,ResizeMode=ResizeMode.NoResize};
        Base(prompt,"栖格桌面  /  删除确认",516,Math.Min(430,259+Math.Max(0,paths.Length-1)*28));
        if(owner.IsVisible)prompt.Owner=owner;
        var title=Txt($"将 {paths.Length} 个{(links?"快捷方式":"项目")}移到回收站？",17,Ink,true);
        bool mapped=owner is TileWindow pane&&pane.Tile.Mapped;
        var description=Txt(links?"只移除快捷方式，目标程序和文件会保留。":
            mapped?"所选项目将从映射的源文件夹移除。快捷方式只移除链接。":
            "文件和文件夹会从原位置移除。快捷方式只移除链接，不影响目标。",13,Muted);
        var list=new TextBox{Text=string.Join(Environment.NewLine,paths),IsReadOnly=true,IsTabStop=false,
            FontSize=13,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            BorderBrush=B("#D5E2E9"),Padding=new(9),Foreground=B(Ink),Background=Brushes.White};
        var cancel=Btn("取消",()=>prompt.DialogResult=false);cancel.IsCancel=true;cancel.IsDefault=true;
        var confirm=Btn("移到回收站",()=>prompt.DialogResult=true,true);
        confirm.Background=confirm.BorderBrush=B("#AE3442");
        var actions=Row(cancel.Gap(right:10),confirm);actions.HorizontalAlignment=HorizontalAlignment.Right;
        var content=new DockPanel{Margin=new Thickness(20)};
        DockPanel.SetDock(title,Dock.Top);content.Children.Add(title);
        DockPanel.SetDock(description,Dock.Top);content.Children.Add(description.Gap(8,12));
        DockPanel.SetDock(actions,Dock.Bottom);content.Children.Add(actions.Gap(14));
        content.Children.Add(list);prompt.Content=new Border{Child=content,Background=prompt.Background};
        prompt.Loaded+=(_,_)=>cancel.Focus();
        return prompt;
    }
    internal static bool Send(nint owner,string[] paths,Stamp[] expected){
        if(Check(paths) is string problem)throw new InvalidOperationException(problem);
        var operation=(IFileOperation)new FileOperation();
        try{
            const uint recycleOnDelete=0x80000,addUndoRecord=0x20000000,warnIfPermanent=0x4000;
            operation.SetOperationFlags(recycleOnDelete|addUndoRecord|warnIfPermanent);
            if(owner!=0)operation.SetOwnerWindow(owner);
            var iid=typeof(DesktopView.IShellItem).GUID;
            foreach(string path in paths){
                ShellMenu.SHCreateItemFromParsingName(path,0,ref iid,out var item);
                try{operation.DeleteItem(item,0);}
                finally{Marshal.ReleaseComObject(item);}
            }
            if(!Matches(paths,expected))throw new IOException("确认期间选中的项目已更改，本次没有删除任何项目。请重新选择。");
            operation.PerformOperations();
            operation.GetAnyOperationsAborted(out bool aborted);
            return !aborted;
        }catch(COMException ex) when(ex.HResult==unchecked((int)0x800704C7)){return false;}
        finally{Marshal.ReleaseComObject(operation);}
    }
}

internal sealed partial class Manager {
    internal bool Deleting {get;private set;}
#if QIGE_CHECKS
    internal Action<string[]>? CheckDeleteRequest;
#endif
    internal static bool DeleteKey(Key key,ModifierKeys modifiers,bool repeat)=>
        key==Key.Delete&&modifiers==ModifierKeys.None&&!repeat;
    internal void OnIconKey(Window owner,KeyEventArgs e){
        if(!DeleteKey(e.Key,Keyboard.Modifiers,e.IsRepeat)||!owner.IsActive||e.Handled)return;
        if(owner is TileWindow pane&&(pane.IsBusy||pane.Tile.Folded||selectedPane!=pane))return;
        if(owner is LooseIcon&&selectedPane!=null)return;
        if(Keyboard.FocusedElement is TextBoxBase)return;
        if(owner is TileWindow tile)tile.WithMenu(()=>e.Handled=DeleteSelection(owner));
        else e.Handled=DeleteSelection(owner);
    }
    bool DeleteSelection(Window owner){
        if(Deleting||Paused||Hidden||quitting||draggingItem||Mouse.Captured!=null||origin!=null||
           layerRetry.IsEnabled||ShellMenu.Showing||!owner.IsVisible)return false;
        var paths=owner is TileWindow pane?pane.SelectedPaths():selected.ToArray();
        if(paths.Length==0)return false;
#if QIGE_CHECKS
        if(Preview){CheckDeleteRequest?.Invoke(paths);return true;}
#endif
        if(Preview||owner is LooseIcon&&!Complete)return false;
        Deleting=true;
        try{
            if(RecycleBin.Check(paths) is string issue){Warn(issue);return true;}
            var expected=paths.Select(RecycleBin.Identify).ToArray();
            if(RecycleBin.Confirmation(owner,paths).ShowDialog()!=true||quitting||Paused||Hidden)return true;
            try{
                if(RecycleBin.Send(Native.Handle(owner),paths,expected)&&paths.Any(TileFiles.Exists))
                    Warn("部分项目仍在原位置，请检查 Windows 权限或文件占用情况。");
            }finally{RefreshDeleted(paths);}
        }catch(Exception ex){Warn("无法移到回收站。\n"+ex.Message);}
        finally{Deleting=false;}
        return true;
    }
    void RefreshDeleted(string[] paths){
        // Reconcile partial operations too. A disconnected or inaccessible
        // directory is not evidence that the user removed its contents.
        bool changed=false,desktop=false;
        var roots=Files.Roots();
        foreach(var path in paths){
            try{File.GetAttributes(path);continue;}
            catch(FileNotFoundException){}
            catch(DirectoryNotFoundException){if(!Directory.Exists(Path.GetDirectoryName(path)))continue;}
            catch(IOException){continue;}
            catch(UnauthorizedAccessException){continue;}
            Files.InvalidateIcon(path);incoming.Remove(path);SetSelected(path,false);
            foreach(var t in Config.Tiles)
                if(t.Mapped?Profile.Eq(t.Folder,Path.GetDirectoryName(path)??""):
                   t.Paths.Contains(path,StringComparer.OrdinalIgnoreCase))folderChanges.Add(t);
            changed|=Config.Forget(path);
            // An exclusion belongs to the old item that was dragged out of a
            // tile. A future shortcut with the same name is a new item.
            changed|=Config.Excluded.RemoveAll(p=>Profile.Eq(p,path))>0;
            desktop|=TileFiles.AtDesktop(path,roots);
        }
        if(changed){Changed();Watch();}
        if(desktop)CancelWarmup();
        QueueSync();
    }
}
