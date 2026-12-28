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
    }
}
#endif
