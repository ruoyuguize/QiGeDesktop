using System.Text.Json;
namespace QiGe;

// A normal exit lends the originals to the personal desktop. Tile paths,
// ordering and Excluded stay unchanged. Write the plan before the first move
// so that an interrupted exit or startup can be replayed item by item.
internal sealed partial class DesktopStorage {
    sealed record Returned(string Stored,string Desktop,RecycleBin.Stamp Id);
    static bool SameItem(Returned row,string path){
        var now=RecycleBin.Identify(path);
        // In-place edits are OK. A different item with the same name is not.
        return now.Index!=0&&now.Volume==row.Id.Volume&&now.Index==row.Id.Index&&
            now.Created==row.Id.Created&&now.Type==row.Id.Type;
    }
    static HashSet<string> References(Profile profile)=>profile.Tiles.Where(t=>!t.Mapped)
        .SelectMany(t=>t.Paths).ToHashSet(StringComparer.OrdinalIgnoreCase);
    bool ReturnDestination(Returned row){
#if QIGE_INSTALLED
        // Interrupted uninstall can also restore an originally public item
        // directly to its own public desktop. Classic exit stays personal.
        if(Child(row.Stored,shared)&&Common(row.Desktop))return true;
#endif
        return Personal(row.Desktop);
    }
    List<Returned> ReadReturns(string journal){
        if(!File.Exists(journal))return new();
        var rows=JsonSerializer.Deserialize<List<Returned>>(File.ReadAllText(journal),Store.Json)
            ??throw new InvalidDataException("退出清单为空。");
        var sources=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var targets=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var row in rows){
            if(row==null||Original(row.Stored)==null||!ReturnDestination(row)||
                !sources.Add(row.Stored)||!targets.Add(row.Desktop)||row.Id.Index==0)
                throw new InvalidDataException("退出清单中的项目无效。");
        }
        return rows;
    }
    static void WriteReturns(string journal,List<Returned> rows){
        if(rows.Count==0){if(File.Exists(journal))File.Delete(journal);}
        else Store.WriteText(journal,JsonSerializer.Serialize(rows,Store.Json));
    }
    string AvailableName(string path,HashSet<string> reserved){
        var name=Path.GetFileName(path);
        var ext=Directory.Exists(path)?"":Path.GetExtension(name);
        var stem=name.Substring(0,name.Length-ext.Length);
        for(int i=0;i<10000;i++){
            string file=i==0?name:stem+" (栖格"+(i==1?"":" "+i)+")"+ext;
            string dest=Path.Combine(personal,file);
            if(!TileFiles.Exists(dest)&&(common.Length==0||!TileFiles.Exists(Path.Combine(common,file)))&&
                reserved.Add(dest))return dest;
        }
        throw new IOException("桌面同名项目过多。");
    }
    void ValidateMove(string stored,string source){
        Validate(root);Validate(Path.GetDirectoryName(stored)!);Validate(source);
        if(personal.Length==0||!Directory.Exists(personal)||!Profile.Eq(Path.GetPathRoot(stored)!,Path.GetPathRoot(personal)!))
            throw new IOException("个人桌面不可用或与收纳目录不在同一驱动器。");
    }
    // Explorer can briefly hold .lnk files open while refreshing its icon
    // cache. Retry only sharing/lock violations, with one budget per batch.
    List<Returned> Transfer(List<Returned> batch,bool toDesktop){
        var failed=new List<Returned>();
        int[] delays={40,100,200,400,800,1200};
        for(int attempt=0;batch.Count!=0;attempt++){
            if(attempt>0)Thread.Sleep(delays[attempt-1]);
            var busy=new List<Returned>();
            foreach(var row in batch){
                try{
                    string from=toDesktop?row.Stored:row.Desktop;
                    ValidateMove(row.Stored,from);
                    if(!SameItem(row,from)){
                        if(toDesktop)throw new IOException("归还前原件已变化。");
                        continue;
                    }
                    Move(from,toDesktop?row.Desktop:row.Stored);
                }catch(IOException e)when(attempt<delays.Length&&(e.HResult&0xffff) is 32 or 33){
                    busy.Add(row);
                }catch(Exception e){failed.Add(row);Store.Log(e);}
            }
            batch=busy;
        }
        return failed;
    }
    internal int ReturnOnExit(Profile profile,string journal){
        int failed=0;
        try{
            var known=References(profile);
            List<Returned> rows;
            try{rows=ReadReturns(journal);}
            catch(Exception e)when(e is JsonException or InvalidDataException or ArgumentException or NotSupportedException or PathTooLongException){
                // Leave unknown desktop items alone, but allow future exits to
                // return the remaining originals with a new plan.
                Store.Log(e);
                File.Move(journal,journal+".damaged-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff"));
                rows=new();
            }
            // Keep outstanding moves across a retry, a paused launch or a
            // partial failure. Never overwrite a newer desktop or stored item.
            rows.RemoveAll(r=>!known.Contains(r.Stored)||!TileFiles.Exists(r.Desktop));
            var pending=rows.Select(r=>r.Stored).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var reserved=rows.Select(r=>r.Desktop).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var moves=new List<Returned>();
            foreach(string path in known){
                try{
                    if(Original(path)==null||!TileFiles.Exists(path))continue;
                    if(pending.Contains(path)){failed++;continue;}
                    ValidateMove(path,path);
                    var id=RecycleBin.Identify(path);
                    if(id.Index==0)throw new IOException("无法识别原件。");
                    moves.Add(new Returned(path,AvailableName(path,reserved),id));
                }catch(Exception e){failed++;Store.Log(e);}
            }
            if(moves.Count==0)return failed;
            rows.AddRange(moves);
            WriteReturns(journal,rows);
            failed+=Transfer(moves,true).Count;
        }catch(Exception e){failed++;Store.Log(e);}
        return failed;
    }
    internal int CollectOnStart(Profile profile,string journal){
        int failed=0;
        try{
            if(!File.Exists(journal))return 0;
            var known=References(profile);
            var rows=ReadReturns(journal);
            rows.RemoveAll(row=>!known.Contains(row.Stored)||!TileFiles.Exists(row.Desktop));
            var retry=Transfer(rows,false);
            failed+=retry.Count;
            WriteReturns(journal,retry);
        }catch(Exception e){failed++;Store.Log(e);}
        return failed;
    }
}
