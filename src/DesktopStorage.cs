namespace QiGe;

// Only immediate desktop children participate. A shared directory per origin
// keeps paths stable while a user renames a tile or reorders its contents.
internal sealed partial class DesktopStorage {
    internal static readonly string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"栖格收纳");
    internal static readonly DesktopStorage Current=new(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
        Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),Root);
    readonly string personal,common,root,mine,shared;
    internal DesktopStorage(string personal,string common,string root){
        this.personal=personal;this.common=common;this.root=root;
        mine=Path.Combine(root,"个人桌面");shared=Path.Combine(root,"公共桌面");
    }
    static bool Child(string path,string dir)=>dir.Length!=0&&Platform.Absolute(path)&&
        Profile.Eq(Path.GetDirectoryName(path)??"",dir)&&Profile.Eq(path,Path.GetFullPath(path));
    internal bool Personal(string path)=>Child(path,personal);
    internal bool Common(string path)=>Child(path,common);
    internal string? Stored(string path)=>Personal(path)?Path.Combine(mine,Path.GetFileName(path)):
        Common(path)?Path.Combine(shared,Path.GetFileName(path)):null;
    internal string? Original(string path)=>Child(path,mine)?Path.Combine(personal,Path.GetFileName(path)):
        Child(path,shared)?Path.Combine(common,Path.GetFileName(path)):null;
    internal void Reconcile(Profile next,Profile previous){
        // Recover the current path when importing a layout from either side of a move.
        var known=next.Tiles.SelectMany(t=>t.Paths).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach(var t in next.Tiles.Where(t=>!t.Mapped)){
            for(int i=0;i<t.Paths.Count;i++){
                string p=t.Paths[i];
                if(TileFiles.Exists(p))continue;
                var alternate=Stored(p)??Original(p);
                if(alternate!=null&&TileFiles.Exists(alternate)&&known.Add(alternate))t.Paths[i]=alternate;
            }
        }
        Tile? recovered=null;
        foreach(string path in previous.Tiles.Where(t=>!t.Mapped).SelectMany(t=>t.Paths)){
            if(Original(path)==null||!TileFiles.Exists(path)||!known.Add(path))continue;
            if(recovered==null||recovered.Paths.Count>=500)recovered=next.NewGroup("已收纳");
            recovered.Paths.Add(path);
        }
    }
    static void Validate(string path){
        var a=File.GetAttributes(path);
        if((a&(FileAttributes.ReparsePoint|FileAttributes.System))!=0||
            Profile.Eq(Path.GetFileName(path),"desktop.ini")||Path.GetFileName(path).Contains(':'))
            throw new IOException("不能移动系统项目或重解析点。");
    }
    static void Move(string from,string to){
        if(!Profile.Eq(Path.GetPathRoot(from)!,Path.GetPathRoot(to)!))
            throw new IOException("桌面与收纳目录不在同一驱动器，已取消移动。");
        if(TileFiles.Exists(to))throw new IOException("已有同名项目，未覆盖 "+to);
        if(Directory.Exists(from))Directory.Move(from,to);
        else File.Move(from,to);
    }
    // A failed batch restores the in-memory lists and reverses completed moves.
    // Move never overwrites another item even if a conflict appeared during rollback.
    internal sealed class Batch {
        readonly DesktopStorage storage;
        readonly List<(string from,string to)> moved=new();
        internal Batch(DesktopStorage storage){this.storage=storage;}
        internal string[] Destinations=>moved.Select(pair=>pair.to).ToArray();
        internal void Undo(){
            var failures=new List<string>();
            for(int i=moved.Count-1;i>=0;i--){
                var (from,to)=moved[i];
                try{Move(to,from);}
                catch(Exception e){failures.Add(to+"  "+e.Message);}
            }
            if(failures.Count>0)throw new IOException("以下原件仍在列出的路径，请从这里取回\n"+string.Join("\n",failures));
        }
        internal void Collect(Profile profile,IEnumerable<string> paths,bool explicitDrop=false){
            foreach(var path in paths.Distinct(StringComparer.OrdinalIgnoreCase).ToArray()){
                if(storage.Stored(path) is not string destination)continue;
                // An explicit re-drop can replace an obsolete reference after
                // an offline rename. Move still refuses an occupied slot.
                if(!explicitDrop&&profile.Tiles.Any(t=>t.Paths.Contains(destination,StringComparer.OrdinalIgnoreCase)))
                    throw new IOException("收纳目录已有关联的同名项目，未覆盖 "+destination);
                Validate(path);
                var dir=Path.GetDirectoryName(destination)!;
                if(destination.StartsWith(path+@"\",StringComparison.OrdinalIgnoreCase))throw new IOException("无法收纳此文件夹。");
                Directory.CreateDirectory(storage.root);Validate(storage.root);
                Directory.CreateDirectory(dir);Validate(dir);
                Move(path,destination);moved.Add((path,destination));
                if(!profile.RenameReference(path,destination))throw new IOException("格子引用已变化，请重新拖入。");
            }
        }
        internal void Release(Profile profile,Tile tile,IEnumerable<string> paths){
            foreach(string path in paths.Distinct(StringComparer.OrdinalIgnoreCase).ToArray()){
                if(!tile.Paths.Contains(path,StringComparer.OrdinalIgnoreCase))continue;
                string? dest=storage.Original(path);
                if(dest!=null&&TileFiles.Exists(path)){
                    Validate(storage.root);Validate(Path.GetDirectoryName(path)!);Validate(path);
                    var local=Path.Combine(storage.personal,Path.GetFileName(path));
                    var global=Path.Combine(storage.common,Path.GetFileName(path));
                    if(TileFiles.Exists(local)||TileFiles.Exists(global))throw new IOException("桌面已有同名项目，未覆盖 "+Path.GetFileName(path));
                    try{Move(path,dest);}
                    catch(UnauthorizedAccessException)when(storage.Common(dest)&&storage.personal.Length>0){
                        dest=local;Move(path,dest);
                    }
                    moved.Add((path,dest));
                    profile.Forget(path);
                    if(!profile.Excluded.Contains(dest,StringComparer.OrdinalIgnoreCase))profile.Excluded.Add(dest);
                }else profile.RemoveRef(tile,path);
            }
        }
    }
#if QIGE_INSTALLED
    // Only explicit release of a pre-upgrade, physically stored item moves a file.
    // Batch.Release retains collision checks and rolls back a mixed drop atomically.
    internal string[] ReleaseMixed(Profile profile,Tile tile,string[] paths,Action<Profile> save){
        var returned=Apply(profile,b=>b.Release(profile,tile,paths),save);
        return paths.Select(p=>Original(p)==null?p:
            returned.FirstOrDefault(dest=>Profile.Eq(Path.GetFileName(dest),Path.GetFileName(p)))??p).ToArray();
    }
#endif
    internal string[] Apply(Profile profile,Action<Batch> change,Action<Profile> save){
        var batch=new Batch(this);
        var tiles=profile.Tiles.Select(t=>(tile:t,paths:t.Paths.ToArray(),inbox:t.Inbox,
            pages:t.Tabs?.Membership.ToList())).ToArray();
        var excluded=profile.Excluded.ToArray();
        try{
            change(batch);
            var result=batch.Destinations;
            if(result.Length>0)save(profile);
            return result;
        }catch{
            profile.Tiles.Clear();
            foreach(var row in tiles){
                row.tile.Paths.Clear();row.tile.Paths.AddRange(row.paths);row.tile.Inbox=row.inbox;
                if(row.tile.Tabs!=null&&row.pages!=null)row.tile.Tabs.Membership=row.pages;
                profile.Tiles.Add(row.tile);
            }
            profile.Excluded.Clear();profile.Excluded.AddRange(excluded);
            batch.Undo();
            throw;
        }
    }
}
