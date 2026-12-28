namespace QiGe;

// Keep the original parsing path throughout the edit. Never follow a shortcut
// to its target, and never infer a real filename from a translated caption.
internal static class ItemRename {
    internal sealed record Draft(string Path,string Text,int SelectionLength,string HiddenSuffix,RecycleBin.Stamp Stamp){
        internal bool Folder=>(Stamp.Type&(uint)FileAttributes.Directory)!=0;
    }
    static bool HiddenExtension(string path,string stem){
        if(Files.Shortcut(path))return true;
        var iid=typeof(DesktopView.IShellItem).GUID;
        nint name=0;
        try{
            ShellMenu.SHCreateItemFromParsingName(path,0,ref iid,out var item);
            try{
                const uint parentRelativeEditing=0x80031001;
                return item.GetDisplayName(parentRelativeEditing,out name)==0&&name!=0&&
                    Profile.Eq(Marshal.PtrToStringUni(name)??"",stem);
            }finally{Marshal.ReleaseComObject(item);}
        }catch(COMException){return false;}
        finally{Marshal.FreeCoTaskMem(name);}
    }
    internal static Draft Edit(string path){
        if(!Platform.Absolute(path)||!Profile.Eq(Path.GetFullPath(path),path)||
           string.IsNullOrEmpty(Path.GetDirectoryName(path))||string.IsNullOrEmpty(Path.GetFileName(path))||
           Path.GetFileName(path).Contains(':')||Profile.Eq(Path.GetFileName(path),"desktop.ini"))
            throw new IOException("请选择一个文件、文件夹或快捷方式。");
        var stamp=RecycleBin.Identify(path);
        string name=Path.GetFileName(path);
        int dot=name.LastIndexOf('.');
        if((stamp.Type&(uint)FileAttributes.Directory)!=0||dot<=0)
            return new(path,name,name.Length,"",stamp);
        string stem=name.Substring(0,dot);
        bool hide=HiddenExtension(path,stem);
        return new(path,hide?stem:name,stem.Length,hide?name.Substring(dot):"",stamp);
    }
    static string Leaf(Draft draft,string text){
        if(string.IsNullOrWhiteSpace(text)||text.EndsWith(".")||text.EndsWith(" ")||
           text.IndexOfAny(Path.GetInvalidFileNameChars())>=0)
            throw new IOException("名称不能为空、不能以空格或句点结尾，也不能包含以下字符\n\\ / : * ? \" < > |");
        if(System.Text.RegularExpressions.Regex.IsMatch(text,@"^(?i:CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|COM[0-9¹²³]|LPT[0-9¹²³])\s*(?:\.|$)"))
            throw new IOException("此名称由 Windows 保留，请使用其他名称。");
        var suffix=draft.HiddenSuffix;
        if(text==draft.Text)return Path.GetFileName(draft.Path);
        var leaf=text.EndsWith(suffix,StringComparison.OrdinalIgnoreCase)?text:text+suffix;
        if(leaf.Length>255)throw new IOException("名称太长，请缩短后重试。");
        if(Profile.Eq(leaf,"desktop.ini"))throw new IOException("请不要使用桌面配置文件名 desktop.ini。");
        return leaf;
    }
    internal static bool ChangesExtension(Draft draft,string text){
        string leaf=Leaf(draft,text);
        return !draft.Folder&&draft.HiddenSuffix.Length==0&&draft.SelectionLength<draft.Text.Length&&
            !Profile.Eq(Path.GetExtension(draft.Path),Path.GetExtension(leaf));
    }

    // Same-directory MoveFileW never replaces another item. This also permits
    // case-only edits of a directory without a temporary name or a second move.
    [DllImport("kernel32.dll",ExactSpelling=true,CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool MoveFileW(string from,string to);
    static void Move(string from,string to,RecycleBin.Stamp expected){
        if(RecycleBin.Identify(from)!=expected)throw new IOException("编辑期间原项目已变化，请刷新后重新选择。");
        if(MoveFileW(from,to))return;
        int code=Marshal.GetLastWin32Error();
        if(code==80||code==183||!Profile.Eq(from,to)&&TileFiles.Exists(to))
            throw new IOException("已有同名项目，未覆盖 "+Path.GetFileName(to));
        throw new IOException("无法重命名。"+new System.ComponentModel.Win32Exception(code).Message);
    }

    // Stage all affected references, including nested references and mapped
    // folders. Keep the same Tile objects because open windows own those.
    internal static string Apply(Profile config,Tile tile,Draft draft,string text,Action<Profile>? save,out Tile[] affected){
        affected=Array.Empty<Tile>();
        string path=draft.Path,dir=Path.GetDirectoryName(path)!;
        if(!config.Tiles.Contains(tile)||!(tile.Mapped?Profile.Eq(Platform.TrimEnd(tile.Folder),dir):
            tile.Paths.Contains(path,StringComparer.OrdinalIgnoreCase)))
            throw new IOException("所选项目已离开这个格子，请重新选择。");
        string leaf=Leaf(draft,text),next=Path.Combine(dir,leaf);
        if(path==next)return path;
        if(!Profile.Eq(Path.GetFullPath(next),next)||!Profile.Eq(Path.GetDirectoryName(next)!,dir))
            throw new IOException("名称必须是当前文件夹内的有效文件名。");
        if(!Profile.Eq(next,path)&&TileFiles.Exists(next))throw new IOException("已有同名项目，未覆盖 "+leaf);
        string childPrefix=path+Path.DirectorySeparatorChar;
        string Map(string p)=>Profile.Eq(p,path)?next:
            draft.Folder&&p.StartsWith(childPrefix,StringComparison.OrdinalIgnoreCase)?next+p.Substring(path.Length):p;
        var updates=new List<(Tile tile,string folder,List<string> paths,string[]? order)>();
        var undo=new List<(Tile tile,string folder,List<string> paths,string[]? order)>();
        foreach(var t in config.Tiles){
            bool mapped=t.Mapped&&Profile.Eq(Platform.TrimEnd(t.Folder),dir);
            string folder=Map(t.Folder);
            if(!mapped&&folder==t.Folder&&!t.Paths.Any(p=>p!=Map(p)))continue;
            var order=t.MappedOrder;
            if(mapped&&order!=null){
                var old=Path.GetFileName(path);
                order=order.Where(n=>Profile.Eq(n,old)||!Profile.Eq(n,leaf))
                    .Select(n=>Profile.Eq(n,old)?leaf:n).ToArray();
            }
            undo.Add((t,t.Folder,t.Paths,t.MappedOrder));
            updates.Add((t,folder,t.Paths.Select(Map).ToList(),order));
        }
        if(!Profile.Eq(next,path)&&config.Tiles.Any(t=>t.Paths.Any(p=>Profile.Eq(p,next))))
            throw new IOException("这个名称已经被其他格内引用使用，请换一个名称。");
        var excluded=config.Excluded;
        var renamed=excluded.Select(Map).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if(updates.Any(u=>u.paths.Contains(next,StringComparer.OrdinalIgnoreCase)))
            renamed.RemoveAll(p=>Profile.Eq(p,next));
        affected=updates.Select(u=>u.tile).ToArray();
        Move(path,next,draft.Stamp);
        try{
            foreach(var u in updates){u.tile.Folder=u.folder;u.tile.Paths=u.paths;u.tile.MappedOrder=u.order;}
            config.Excluded=renamed;
            save?.Invoke(config);
        }catch(Exception ex){
            try{Move(next,path,draft.Stamp);}
            catch(Exception error){throw new IOException("无法保存布局，也无法还原名称，请检查原件位置\n"+next+"\n"+error.Message,ex);}
            foreach(var u in undo){u.tile.Folder=u.folder;u.tile.Paths=u.paths;u.tile.MappedOrder=u.order;}
            config.Excluded=excluded;
            throw new IOException("布局保存失败，已还原原件名称。\n"+ex.Message,ex);
        }
        Files.InvalidateIcon(path);Files.InvalidateIcon(next);
        return next;
    }
}

internal sealed partial class Manager {
    internal string RenameItem(Tile tile,ItemRename.Draft draft,string text){
#if !QIGE_CHECKS
        if(Preview)throw new IOException("预览窗口不能重命名原件。");
#endif
        if(Paused||Hidden||quitting||Deleting||draggingItem)throw new IOException("请在格子可用时重试。");
        string next=ItemRename.Apply(Config,tile,draft,text,Preview?null:p=>Store.Save(p),out var changed);
        if(changed.Length>0&&!Preview){
            // The caller refreshes its own selection synchronously on success.
            ReferencesChanged(changed.Where(t=>t!=tile));
        }
        return next;
    }
}
