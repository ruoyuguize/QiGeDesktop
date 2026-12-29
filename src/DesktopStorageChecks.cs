#if QIGE_CHECKS
namespace QiGe;
internal static class DesktopStorageChecks {
    internal static void Run(string work,Action<bool,string> expect){
        var dir=Path.Combine(work,Guid.NewGuid().ToString("N"));
        string Folder(string name)=>Directory.CreateDirectory(Path.Combine(dir,name)).FullName;
        var mine=Folder("个人");var shared=Folder("公共");
        var storage=new DesktopStorage(mine,shared,Path.Combine(dir,"收纳"));
        var file=Path.Combine(mine,"程序.exe");var link=Path.Combine(shared,"程序.lnk");
        var folder=Directory.CreateDirectory(Path.Combine(mine,"工作")).FullName;
        string external=Path.Combine(folder,"内部.txt");
        File.WriteAllText(file,"data");File.WriteAllText(link,"lnk");File.WriteAllText(external,"nested");
        var entries=new[]{file,link,folder};
        var cfg=Profile.New();var tile=cfg.NewGroup("测试");
        tile.Paths.AddRange(entries);
        expect(storage.Stored(external)==null&&storage.Stored("::{test}")==null,"其他目录、子目录项目和系统图标不自动移动");
        var layout=Path.Combine(dir,"layout.json");
        void Save(Profile p)=>Store.Save(p,layout);
        try{storage.Apply(cfg,b=>b.Collect(cfg,entries),p=>throw new IOException("模拟保存失败"));}
        catch(IOException){}
        expect(entries.All(TileFiles.Exists)&&tile.Paths.SequenceEqual(entries),"写入布局失败时原件和引用均回滚");
        var moved=storage.Apply(cfg,b=>b.Collect(cfg,entries),Save);
        expect(!entries.Any(TileFiles.Exists)&&tile.Paths.SequenceEqual(moved)&&moved.Length==3&&
            File.ReadAllText(moved[0])=="data"&&File.ReadAllText(moved[1])=="lnk"&&
            File.ReadAllText(Path.Combine(moved[2],"内部.txt"))=="nested","桌面拖入移动个人 EXE、公共快捷方式、完整目录并保留原内容");
        var imported=Profile.New();var old=imported.NewGroup("旧布局");old.Paths.Add(file);
        storage.Reconcile(imported,cfg);
        expect(old.Paths.Single()==moved[0]&&moved.All(p=>imported.Tiles.Count(t=>t.Paths.Contains(p))==1),"导入历史布局找回原件，不遗失新收纳的项目");
        File.WriteAllText(link,"other");
        try{storage.Apply(cfg,b=>b.Release(cfg,tile,moved),Save);}catch(IOException){}
        expect(!File.Exists(file)&&File.ReadAllText(link)=="other"&&moved.All(TileFiles.Exists)&&tile.Paths.SequenceEqual(moved),
            "批量拖出遇到同名文件全部回滚，不覆盖");
        File.Move(link,Path.Combine(dir,"重复.lnk"));
        var restored=storage.Apply(cfg,b=>b.Release(cfg,tile,moved),Save);
        expect(restored.SequenceEqual(entries)&&!tile.Paths.Any()&&entries.All(TileFiles.Exists)&&
            entries.All(p=>cfg.Excluded.Contains(p))&&!moved.Any(TileFiles.Exists)&&cfg.Classify(entries)==0,
            "拖回各自的原生桌面，排除自动收回");
#if QIGE_INSTALLED
        var upgraded=Profile.New();var mixed=upgraded.NewGroup("升级");
        mixed.Paths.AddRange(new[]{file,link});
        var legacy=storage.Apply(upgraded,b=>b.Collect(upgraded,new[]{file}),Save).Single();
        var drop=storage.ReleaseMixed(upgraded,mixed,new[]{legacy,link},Save);
        expect(drop.SequenceEqual(new[]{file,link})&&mixed.Paths.Count==0&&!File.Exists(legacy)&&
            File.ReadAllText(file)=="data"&&File.ReadAllText(link)=="lnk"&&upgraded.Excluded.Contains(link),
            "升级后混合拖出仅归还旧收纳原件，虚拟项目原地解除分组");
#endif
        ExitCycle(dir,storage,entries,expect);
        OfflineChanges(Folder("退出后的操作"),expect);
        SessionRecovery(Folder("暂停和异常退出"),expect);
    }

    static void SessionRecovery(string dir,Action<bool,string> expect){
        var mine=Directory.CreateDirectory(Path.Combine(dir,"个人")).FullName;
        var common=Directory.CreateDirectory(Path.Combine(dir,"公共")).FullName;
        var storage=new DesktopStorage(mine,common,Path.Combine(dir,"收纳"));
        var journal=Path.Combine(dir,"退出.json");var layout=Path.Combine(dir,"布局.json");
        var owner=Path.Combine(dir,"会话");
        var mutex=@"Local\QiGe.Checks."+Guid.NewGuid().ToString("N");
        DesktopSession Session()=>new(storage,journal,layout,owner,mutex);
        string Start(DesktopSession session){
            var token=Guid.NewGuid().ToString("N");
            session.Claim(token);
            return token;
        }
        bool Owns(string token)=>File.Exists(owner)&&File.ReadAllText(owner)==token;
        var cfg=Profile.New();
        var file=Path.Combine(mine,"工具.lnk");File.WriteAllText(file,"shortcut");
        var id=Identity(file);cfg.Tiles[0].Paths.Add(file);
        var stored=storage.Apply(cfg,b=>b.Collect(cfg,new[]{file}),p=>Store.Save(p,layout)).Single();
        var unlisted=Path.Combine(Path.GetDirectoryName(stored)!,"未收录.txt");File.WriteAllText(unlisted,"保留");
        bool Returned()=>File.Exists(file)&&Identity(file)==id&&!File.Exists(stored)&&
            Directory.GetFileSystemEntries(mine).Length==1&&File.Exists(unlisted)&&File.Exists(journal);
        bool Collected()=>File.Exists(stored)&&Identity(stored)==id&&!Directory.EnumerateFileSystemEntries(mine).Any()&&
            File.Exists(unlisted)&&!File.Exists(journal);

        var first=Session();
        expect(!first.Interrupted(),"首次启动没有异常退出标记");
        var key=Start(first);
        first.Suspend(key,cfg);first.Suspend(key,cfg);
        expect(Returned()&&first.Interrupted()&&Owns(key),
            "重复暂停只归还一次，保留当前会话和收回清单");
        first.Collect(key,cfg);
        expect(Collected()&&first.Interrupted()&&cfg.Tiles[0].Paths.Single()==stored,
            "同一会话恢复整理，原件回到原格子");
        static Task HoldBriefly(string path){
            var handle=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read);
            return Task.Run(()=>{using(handle)Thread.Sleep(160);});
        }
        var locked=HoldBriefly(stored);
        int failures=first.Suspend(key,cfg);
        locked.GetAwaiter().GetResult();
        expect(failures==0&&Returned(),"暂停时被短暂占用的快捷方式自动重试归还");
        locked=HoldBriefly(file);
        failures=first.Collect(key,cfg);
        locked.GetAwaiter().GetResult();
        expect(failures==0&&Collected(),"恢复整理时短暂占用的快捷方式自动收回且身份不变");
        first.Suspend(key,cfg);first.Finish(key,cfg);
        expect(Returned()&&!Session().Interrupted(),"再次暂停后正常退出不重复归还，清除会话标记");
        // Anything now added to the saved layout is outside the finished session.
        var later=Profile.New();later.Tiles[0].Paths.Add(unlisted);Store.Save(later,layout);
        first.Recover(key);
        expect(Returned(),"正常退出后旧会话不搬动后续新增项目");
        Store.Save(cfg,layout);

        // Omit Finish to simulate a forced termination. Recovery starts on the next launch.
        var active=Session();var crashed=Start(active);
        active.Collect(crashed,cfg);
        var next=Session();
        expect(Collected()&&next.Interrupted(),"整理中强退保留会话标记，原件仍在收纳目录");
        var current=Start(next);
        var loaded=Store.Read(layout);
        next.Suspend(current,loaded);
        active.Collect(crashed,cfg);
        expect(Returned()&&Owns(current),
            "异常退出后新会话先归还并保持暂停，旧会话无法收回原件");
        next.Collect(current,loaded);
        active.Suspend(crashed,cfg);active.Recover(crashed);active.Finish(crashed,cfg);
        expect(Collected()&&Owns(current),"恢复后旧会话的暂停、还原和退出不影响新会话");

        next.Suspend(current,loaded);
        var restarted=Session();
        expect(restarted.Interrupted()&&Returned(),"暂停期间强退保留桌面原件和异常退出标记");
        var resumed=Start(restarted);
        restarted.Suspend(resumed,loaded);
        expect(Returned()&&Owns(resumed),"暂停中断后重开不会重复归还原件");
        restarted.Collect(resumed,loaded);
        expect(Collected(),"重新恢复整理仍可按原清单收回");
        Session().Restore();
        expect(Returned()&&!Session().Interrupted(),"未正常退出时可手动恢复并清除会话标记");

        var main=Session();
        main.Collect(Start(main),cfg);
        // Keep a valid .bak so this also detects an unsafe fallback to older data.
        Store.Save(cfg,layout);File.Delete(layout);
        foreach(bool damaged in new[]{false,true}){
            if(damaged)File.WriteAllText(layout,"{");
            main.Recover(Start(main));
            Session().Restore();
            expect(Collected()&&File.Exists(layout+".bak"),(damaged?"布局损坏":"布局缺失")+"时不扫描收纳目录或套用旧备份");
        }
    }

    static void ExitCycle(string dir,DesktopStorage storage,string[] entries,Action<bool,string> expect){
        var mine=Path.GetDirectoryName(entries[0])!;
        var journal=Path.Combine(dir,"退出.json");
        var layout=Path.Combine(dir,"分组.json");
        var cfg=Profile.New();
        var first=cfg.Tiles[0];var second=cfg.Tiles[1];
        first.Paths.AddRange(entries);
        var moved=storage.Apply(cfg,b=>b.Collect(cfg,entries),p=>Store.Save(p,layout));
        cfg.Assign(second,moved[2]);cfg.Assign(second,moved[0]);
        var external=Path.Combine(dir,"外部.txt");
        var mapped=cfg.NewGroup("映射",Directory.CreateDirectory(Path.Combine(dir,"映射")).FullName);
        var member=Path.Combine(mapped.Folder,"映射文件.txt");
        var missing=Path.Combine(Path.GetDirectoryName(moved[0])!,"失效.lnk");
        File.WriteAllText(external,"outside");File.WriteAllText(member,"inside");
        first.Paths.AddRange(new[]{external,missing});
        Store.Save(cfg,layout);
        var onDesktop=new[]{entries[0],Path.Combine(mine,Path.GetFileName(entries[1])),entries[2]};
        var ids=moved.Select(Identity).ToArray();
        storage.ReturnOnExit(cfg,journal);
        storage.ReturnOnExit(cfg,journal);
        expect(!moved.Any(TileFiles.Exists)&&!File.Exists(entries[1])&&onDesktop.Select(Identity).SequenceEqual(ids)&&
            File.ReadAllText(Path.Combine(entries[2],"内部.txt"))=="nested",
            "连续退出仅归还一次，个人 EXE、公共快捷方式和整个文件夹都在个人桌面");
        expect(File.Exists(external)&&File.Exists(member)&&!File.Exists(missing)&&
            Directory.GetFileSystemEntries(mine).Length==3,"映射、外部和失效引用不参与退出归还");

        // An interrupted transfer may leave some entries already back in storage.
        File.Move(onDesktop[0],moved[0]);
        var loaded=Store.Read(layout);
        storage.CollectOnStart(loaded,journal);
        storage.CollectOnStart(loaded,journal);
        expect(moved.Select(Identity).SequenceEqual(ids)&&!onDesktop.Any(TileFiles.Exists)&&
            loaded.Tiles[0].Paths.SequenceEqual(new[]{moved[1],external,missing})&&
            loaded.Tiles[1].Paths.SequenceEqual(new[]{moved[2],moved[0]})&&
            loaded.Tiles[2].Folder==mapped.Folder&&!loaded.Excluded.Any(),
            "中断后重复启动保留原件身份、公共来源、跨格顺序和映射");

        File.WriteAllText(entries[0],"个人同名");File.WriteAllText(entries[1],"公共同名");
        storage.ReturnOnExit(loaded,journal);
        var renamed=Directory.GetFiles(mine).Where(p=>!Profile.Eq(p,entries[0])).ToArray();
        expect(renamed.Length==2&&!File.Exists(onDesktop[1])&&renamed.All(p=>ids.Contains(Identity(p)))&&
            renamed.Any(p=>p.EndsWith(".lnk"))&&renamed.Any(p=>p.EndsWith(".exe")),
            "退出避让个人和公共桌面同名文件，临时改名保留扩展名");
        storage.CollectOnStart(loaded,journal);
        expect(moved.Select(Identity).SequenceEqual(ids)&&!renamed.Any(TileFiles.Exists)&&
            File.ReadAllText(entries[0])=="个人同名"&&File.ReadAllText(entries[1])=="公共同名",
            "临时改名的原件收回原路径，两个同名文件原样保留");
        storage.ReturnOnExit(loaded,journal);
        File.WriteAllText(moved[1],"占用收纳位置");
        var conflict=storage.CollectOnStart(loaded,journal);
        expect(conflict>0&&File.ReadAllText(moved[1])=="占用收纳位置"&&
            Directory.GetFiles(mine).Any(p=>Identity(p)==ids[1]),"收纳位置被占用时保留两份文件");
        File.Move(moved[1],Path.Combine(dir,"让出收纳位置"));
        storage.CollectOnStart(loaded,journal);
        expect(Identity(moved[1])==ids[1]&&!File.Exists(journal),"收纳位置空出后可重试上次未完成的收回");
    }

    static (uint,ulong) Identity(string path){
        var stamp=RecycleBin.Identify(path);
        return (stamp.Volume,stamp.Index);
    }

    static void OfflineChanges(string dir,Action<bool,string> expect){
        var mine=Directory.CreateDirectory(Path.Combine(dir,"个人")).FullName;
        var common=Directory.CreateDirectory(Path.Combine(dir,"公共")).FullName;
        var storage=new DesktopStorage(mine,common,Path.Combine(dir,"收纳"));
        var journal=Path.Combine(dir,"退出.json");
        var cfg=Profile.New();
        var files=new[]{"替换.txt","删除.txt","改名.txt","正常.txt"}.Select(n=>Path.Combine(mine,n)).ToArray();
        foreach(var path in files)File.WriteAllText(path,"原件");
        cfg.Tiles[0].Paths.AddRange(files);
        var moved=storage.Apply(cfg,b=>b.Collect(cfg,files),p=>Store.Save(p,Path.Combine(dir,"布局.json")));
        storage.ReturnOnExit(cfg,journal);
        var replacement=Path.Combine(dir,"同内容替身.txt");var renamed=Path.Combine(mine,"用户改名.txt");
        File.WriteAllText(replacement,"原件");
        var replacementId=Identity(replacement);
        File.Delete(files[0]);File.Move(replacement,files[0]);
        File.Delete(files[1]);File.Move(files[2],renamed);
        storage.CollectOnStart(cfg,journal);
        expect(Identity(files[0])==replacementId&&!File.Exists(files[1])&&File.Exists(renamed)&&
            !moved.Take(3).Any(TileFiles.Exists)&&File.Exists(moved[3])&&!File.Exists(files[3]),
            "替换、删除、改名均尊重用户操作，仅收回身份匹配的原件");
        storage.ReturnOnExit(cfg,journal);
        File.WriteAllText(journal,"{");
        storage.CollectOnStart(cfg,journal);
        expect(!moved.Any(TileFiles.Exists)&&File.Exists(files[3])&&File.Exists(renamed)&&
            Identity(files[0])==replacementId,"清单损坏时不按同名猜测或搬动桌面文件");
        cfg.Assign(cfg.Tiles[1],files[0]);
        storage.Apply(cfg,b=>b.Collect(cfg,new[]{files[0]},explicitDrop:true),p=>Store.Save(p,Path.Combine(dir,"布局.json")));
        expect(Identity(moved[0])==replacementId&&cfg.Tiles[1].Paths.Single()==moved[0]&&
            !cfg.Tiles[0].Paths.Contains(moved[0]),"主动重新拖入时允许替换旧的失效引用");
        storage.ReturnOnExit(cfg,journal);
        storage.CollectOnStart(cfg,journal);
        expect(Directory.GetFiles(dir,"退出.json.damaged-*").Length==1&&File.Exists(files[3])&&
            Identity(moved[0])==replacementId,"损坏清单已留档，新的退出和收回不受影响");
    }
}
#endif
