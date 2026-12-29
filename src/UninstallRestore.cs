#if QIGE_INSTALLED
namespace QiGe;

internal static class UninstallRestore {
    internal static void Restore(DesktopStorage storage,string configDir){
        using var gate=new Mutex(false,@"Local\QiGe.Desktop.ReturnFiles");
        try{if(!gate.WaitOne(12000))throw new IOException("其他栖格进程正在归还文件。");}
        catch(AbandonedMutexException){ /* Resume from the persisted file identities. */ }
        try{storage.ReturnForUninstall(configDir);}
        finally{gate.ReleaseMutex();}
    }
}

internal sealed partial class DesktopStorage {
    // File.Exists also reports false on access errors. Only a confirmed absence
    // is safe to ignore before removing the user's layout.
    static bool Present(string path){
        try{File.GetAttributes(path);return true;}
        catch(FileNotFoundException){return false;}
        catch(DirectoryNotFoundException){return false;}
    }
    static void PlainFolder(string path){
        if((File.GetAttributes(path)&(FileAttributes.Directory|FileAttributes.ReparsePoint))!=FileAttributes.Directory)
            throw new IOException("无法确认目录，已停止归还。\n"+path);
    }
    internal void ReturnForUninstall(string configDir){
        if(!Present(root))return;
        PlainFolder(root);
        var originals=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(string dir in new[]{mine,shared}){
            if(!Present(dir))continue;
            PlainFolder(dir);
            foreach(string path in Directory.EnumerateFileSystemEntries(dir))
                if(!Profile.Eq(Path.GetFileName(path),"desktop.ini"))originals.Add(path);
        }
        var journal=Path.Combine(configDir,"desktop-return.json");
        if(originals.Count==0&&!Present(journal))return;
        PlainFolder(configDir);
        var layout=Path.Combine(configDir,"layout.json");
        Validate(layout);
        if(Present(journal))Validate(journal);
        var profile=Store.Read(layout);
        var known=References(profile);
        var rows=new List<Returned>();
        var pending=new List<Returned>();
        var reserved=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Reserve(string path)=>reserved.Add(Path.Combine(personal,Path.GetFileName(path)));
        foreach(string path in known.Where(p=>Personal(p)||Common(p)))Reserve(path);

        // Resume a completed move only after checking the file identity. A
        // stale record does not grant permission to move a replacement.
        foreach(var old in ReadReturns(journal)){
            if(!known.Contains(old.Stored))continue;
            if(originals.Contains(old.Stored)){
                if(!SameItem(old,old.Stored))
                    throw new IOException("收纳位置已有其他文件，请先核对。\n"+old.Stored);
                continue;
            }
            if(!Present(old.Desktop))continue;
            Validate(old.Desktop);
            if(!SameItem(old,old.Desktop))continue;
            if(known.Contains(old.Desktop))
                throw new IOException("已归还的原件已有其他分组，请先核对。\n"+old.Desktop);
            rows.Add(old);Reserve(old.Desktop);
        }
        if(originals.Count>0&&!known.Overlaps(originals)&&rows.Count==0)
            throw new IOException("无法根据当前布局确认收纳目录中的原件，请先核对。\n"+root);
        // Scan only to detect orphaned data. Never infer a move from a folder
        // listing, a stale backup, a mapped tile or a matching filename.
        foreach(string path in known.Where(originals.Contains)){
            ValidateMove(path,path);
            PlainFolder(personal);
            var id=RecycleBin.Identify(path);
            if(id.Index==0)throw new IOException("无法识别待归还的原件。");
            var destination=AvailableName(path,reserved);
            if(Child(path,shared)&&common.Length!=0&&Present(common)&&
               Profile.Eq(Path.GetPathRoot(path)!,Path.GetPathRoot(common)!)){
                PlainFolder(common);
                destination=Path.Combine(common,Path.GetFileName(destination));
            }
            var row=new Returned(path,destination,id);
            rows.Add(row);pending.Add(row);
        }
        if(rows.Count==0)return;
        if(Present(layout+".bak"))Validate(layout+".bak");
        WriteReturns(journal,rows);
        var moved=new List<Returned>();
        try{
            foreach(var row in pending){
                try{ReturnOne(row);}
                catch(UnauthorizedAccessException)when(Common(row.Desktop)){
                    // Normal users may lack write access to the public desktop.
                    // Persist the fallback before touching the source.
                    var local=row with{Desktop=Path.Combine(personal,Path.GetFileName(row.Desktop))};
                    rows[rows.IndexOf(row)]=local;
                    WriteReturns(journal,rows);
                    ReturnOne(local);
                }
            }
            foreach(var row in rows){
                if(!SameItem(row,row.Desktop)||!profile.RenameReference(row.Stored,row.Desktop))
                    throw new IOException("归还期间文件或分组发生变化。");
            }
            Store.Save(profile,layout);
        }catch{
            // Do not pull an item back if it has been replaced. The journal
            // remains available for a retry even if rollback is interrupted.
            for(int i=moved.Count-1;i>=0;i--){
                var row=moved[i];
                try{
                    ValidateMove(row.Stored,row.Desktop);
                    if(SameItem(row,row.Desktop))Move(row.Desktop,row.Stored);
                }catch(IOException){}catch(UnauthorizedAccessException){}
            }
            throw;
        }
        File.Delete(journal);

        void ReturnOne(Returned row){
            ValidateMove(row.Stored,row.Stored);
            PlainFolder(Path.GetDirectoryName(row.Desktop)!);
            if(!SameItem(row,row.Stored))throw new IOException("归还前原件已变化。");
            Move(row.Stored,row.Desktop);
            moved.Add(row);
        }
    }
}
#endif
