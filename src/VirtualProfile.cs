#if QIGE_VIRTUAL
using System.Text.Json;
namespace QiGe;

internal static class VirtualProfile {
    static string Home=>Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    internal static string SourceDir=>Path.Combine(Home,".QiGeDesktop");
    internal static string SourceJournal=>Path.Combine(SourceDir,"desktop-return.json");
    static string PreviousDir=>Path.Combine(Home,".QiGeDesktop-Preview-0516");
    internal static string PreviewDir=>Path.Combine(Home,".QiGeDesktop-Preview-0517");

    // Run only after winning the single-instance mutex. All subsequent saves,
    // undo snapshots, taskbar state and audio preferences use the preview root.
    internal static void Initialize(){
        Store.Dir=PreviewDir;
        Seed(SourceDir,Store.Dir,DesktopStorage.Current,PreviousDir);
    }

    internal static void Seed(string sourceDir,string previewDir,DesktopStorage storage,string? previousDir=null){
        bool SameDirectory(string path)=>Profile.Eq(Platform.TrimEnd(Path.GetFullPath(path)),Platform.TrimEnd(Path.GetFullPath(previewDir)));
        if(SameDirectory(sourceDir)||previousDir!=null&&SameDirectory(previousDir))
            throw new IOException("新测试版必须使用独立的配置目录。");
        var folder=Directory.CreateDirectory(previewDir);
        if((folder.Attributes&FileAttributes.ReparsePoint)!=0)
            throw new IOException("测试版配置目录不能是重解析点。");
        var layout=Path.Combine(previewDir,"layout.json");
        if(File.Exists(layout)||File.Exists(layout+".bak"))return;

        // A virtual profile already refers to the original paths. Do not run
        // the physical-storage journal conversion on it or inherit live state.
        if(previousDir!=null){
            var previous=Path.Combine(previousDir,"layout.json");
            var backup=previous+".bak";
            if(File.Exists(previous)||File.Exists(backup)){
                if(!File.Exists(previous))previous=backup;
                try{Store.Read(previous);}
                catch(Exception e)when((e is JsonException or InvalidDataException)&&previous!=backup&&File.Exists(backup)){
                    Store.Read(backup);
                    previous=backup;
                }
                foreach(var name in new[]{"taskbar.json","audio.json","before-sort.json"}){
                    var from=Path.Combine(previousDir,name);
                    var to=Path.Combine(previewDir,name);
                    if(File.Exists(from)&&!File.Exists(to))CopySnapshot(from,to);
                }
                // Write last so a failed first launch can safely retry.
                CopySnapshot(previous,layout);
                return;
            }
        }

        var source=Path.Combine(sourceDir,"layout.json");
        if(!File.Exists(source)&&File.Exists(source+".bak"))
            throw new InvalidDataException("正式版缺少当前布局，请先在正式版中确认备份。");
        var initial=File.Exists(source)
            ?Import(Store.Read(source),Path.Combine(sourceDir,"desktop-return.json"),storage)
            :Profile.New();
        // The layout is the last atomic write. An interrupted first launch
        // can retry without copying operational markers or changing originals.
        foreach(string name in new[]{"taskbar.json","audio.json"}){
            var from=Path.Combine(sourceDir,name);
            var to=Path.Combine(previewDir,name);
            if(!File.Exists(from)||File.Exists(to))continue;
            var data=File.ReadAllText(from);
            using var doc=JsonDocument.Parse(data);
            if(doc.RootElement.ValueKind!=JsonValueKind.Object)
                throw new InvalidDataException("无法导入正式版设置 "+name);
            Store.WriteText(to,data);
        }
        Store.Save(initial,layout);
    }

    static void CopySnapshot(string source,string destination){
        var temp=destination+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllBytes(temp,File.ReadAllBytes(source));
            File.Move(temp,destination);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }

    internal static Profile Import(Profile profile,string sourceJournal)=>
        Import(profile,sourceJournal,DesktopStorage.Current);
    internal static Profile Import(Profile profile,string sourceJournal,DesktopStorage storage){
        var copy=JsonSerializer.Deserialize<Profile>(JsonSerializer.Serialize(profile,Store.Json),Store.Json)
            ??throw new InvalidDataException("布局内容无效。");
        storage.MapReturnedReferences(copy,sourceJournal);
        return copy;
    }
}

internal sealed partial class DesktopStorage {
    // Reuse the stable release's journal validation and file identity check.
    // In particular, a public item may have returned to a suffixed personal
    // desktop name. A name-only fallback could bind an unrelated replacement.
    internal void MapReturnedReferences(Profile profile,string journal){
        var known=References(profile);
        if(!known.Any(p=>Original(p)!=null)||!File.Exists(journal))return;
        var rows=ReadReturns(journal).ToDictionary(row=>row.Stored,StringComparer.OrdinalIgnoreCase);
        foreach(var tile in profile.Tiles.Where(t=>!t.Mapped)){
            for(int i=0;i<tile.Paths.Count;i++){
                if(!rows.TryGetValue(tile.Paths[i],out var row)||known.Contains(row.Desktop))continue;
                try{
                    Validate(row.Desktop);
                    if(!SameItem(row,row.Desktop))continue;
                    tile.Paths[i]=row.Desktop;
                    known.Add(row.Desktop);
                }catch(IOException){ /* Missing or busy. Keep the original reference. */ }
                catch(UnauthorizedAccessException){ /* No identity proof. */ }
            }
        }
    }
}
#endif
