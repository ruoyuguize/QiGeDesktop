namespace QiGe;

// Validate references first. DesktopStorage handles physical moves in a batch.
internal static class TileFiles {
    internal static string LegacyRoot=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"栖格文件");
    internal static bool Exists(string path)=>path.StartsWith("::{",StringComparison.Ordinal)&&Guid.TryParse(path.Substring(2),out _)||File.Exists(path)||Directory.Exists(path);
    internal static string[] Visible(Tile t)=>t.Paths.Where(Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    internal static string[] VisiblePage(Tile t)=>t.PagePaths.Where(Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    internal static bool AtDesktop(string path,IEnumerable<string> roots)=>
        path.StartsWith("::")||roots.Any(root=>Profile.Eq(Path.GetDirectoryName(path)??"",root));
    internal static DragDropEffects Effect(IDataObject data,DragDropEffects allowed,Tile tile){
        if(tile.Mapped||!data.GetDataPresent(DataFormats.FileDrop))return DragDropEffects.None;
        if(allowed.HasFlag(DragDropEffects.Link))return DragDropEffects.Link;
        // QiGe performs its own desktop moves. Never ask an OLE source to delete originals.
        return allowed.HasFlag(DragDropEffects.Copy)?DragDropEffects.Copy:DragDropEffects.None;
    }
    internal static int Link(Profile config,Tile tile,IEnumerable<string> paths,out string error){
        if(tile.Mapped||!config.Tiles.Contains(tile)){error="此位置不接受拖入。";return 0;}
        var added=0;
        var errors=new List<string>();
        int total=Visible(tile).Length;
        foreach(var raw in paths.Distinct(StringComparer.OrdinalIgnoreCase)){
            try{
                bool shell=raw.StartsWith("::")&&Files.ShellNames.ContainsKey(raw);
                if(!shell&&!Platform.Absolute(raw))throw new IOException("需要完整文件路径。");
                var path=shell?raw:Platform.TrimEnd(Path.GetFullPath(raw));
                if(!Exists(path))throw new IOException("路径不可用。");
                var existing=tile.Paths.FindIndex(p=>Profile.Eq(p,path));
                if(existing>=0&&(tile.Tabs==null||tile.Tabs.PageAt(existing)==tile.ActiveTab))continue;
                if(existing<0&&total>=500)throw new IOException("格子已满，请新建一个格子。");
                if(config.Assign(tile,path)){added++;if(existing<0)total++;}
            }catch(Exception ex){errors.Add(Path.GetFileName(raw)+"  "+ex.Message);}
        }
        error=errors.Count==0?"":"有 "+errors.Count+" 项未加入格子\n"+string.Join("\n",errors.Take(5));
        return added;
    }
    // Version 0.2 stored real files in GUID directories. Attach existing items once
    // without changing their names/attributes or guessing where they came from.
    internal static bool AdoptLegacy(Profile config){
        if(config.LegacyChecked)return false;
        if(Directory.Exists(LegacyRoot)){
            if(File.GetAttributes(LegacyRoot).HasFlag(FileAttributes.ReparsePoint))return false;
            var known=config.Tiles.SelectMany(t=>t.Paths).Concat(config.Excluded).ToHashSet(StringComparer.OrdinalIgnoreCase);
            int recovered=0;
            foreach(var dir in Directory.EnumerateDirectories(LegacyRoot)){
                var id=Path.GetFileName(dir);
                if(!Guid.TryParseExact(id,"N",out _)||File.GetAttributes(dir).HasFlag(FileAttributes.ReparsePoint))continue;
                var tile=config.Tiles.FirstOrDefault(t=>!t.Mapped&&Profile.Eq(t.Id,id));
                foreach(var path in Directory.EnumerateFileSystemEntries(dir)){
                    if(Profile.Eq(Path.GetFileName(path),"desktop.ini")||!known.Add(path))continue;
                    if(tile==null||tile.Paths.Count>=500)tile=config.NewGroup("旧版文件 "+(++recovered));
                    tile.AppendPath(path,0);
                }
            }
        }
        config.LegacyChecked=true;
        return true;
    }
}
