#if QIGE_INSTALLED && QIGE_CHECKS
namespace QiGe;

internal static class UninstallRestoreChecks {
    internal static void Run(string work,Action<bool,string> expect){
        string marker=Guid.NewGuid().ToString("N")+"|8576|66280|15|0";
        expect(TaskbarLift.ValidRecord(marker.Split('|'))&&
            TaskbarLift.ValidRecord((marker+"|tray|-1920|1920|60|1321").Split('|'))&&
            !TaskbarLift.ValidRecord((marker+"|note|-1920|1920|60|1321").Split('|'))&&
            !TaskbarLift.ValidRecord((marker+"多余内容").Split('|')),
            "校验新旧任务栏位置记录，忽略仿冒内容和非数值字段");
        var root=Directory.CreateDirectory(Path.Combine(work,"卸载-"+Guid.NewGuid().ToString("N"))).FullName;
        string Folder(string name)=>Directory.CreateDirectory(Path.Combine(root,name)).FullName;
        string mine=Folder("个人"),common=Folder("公共"),cfg=Folder("配置");
        string bin=Path.Combine(root,"收纳");
        var storage=new DesktopStorage(mine,common,bin);
        string layout=Path.Combine(cfg,"layout.json"),journal=Path.Combine(cfg,"desktop-return.json");
        void Restore()=>UninstallRestore.Restore(storage,cfg);
        bool Blocked(){
            try{Restore();return false;}
            catch(Exception e)when(e is IOException or UnauthorizedAccessException or
                System.Text.Json.JsonException or InvalidDataException){return true;}
        }
        Restore();
        expect(!Directory.Exists(bin)&&!File.Exists(layout),"卸载时没有旧收纳目录就不创建或修改布局");
        var first=Path.Combine(mine,"个人.lnk");var second=Path.Combine(common,"工具.url");
        var collision=Path.Combine(common,"个人.lnk");
        var other=Path.Combine(root,"外部.txt");var live=Path.Combine(mine,"虚拟.lnk");
        var mapped=Folder("映射");var member=Path.Combine(mapped,"原件.txt");
        var sources=new[]{first,second};
        foreach(var path in new[]{first,second,other,live,member})File.WriteAllText(path,path);
        var profile=Profile.New();var tile=profile.Tiles[0];
        profile.NewGroup("映射",mapped).MappedOrder=new[]{"原件.txt"};
        tile.Paths.AddRange(new[]{first,live,other,second});
        var collected=storage.Apply(profile,b=>b.Collect(profile,sources),p=>Store.Save(p,layout));
        string missing=Path.Combine(Path.GetDirectoryName(collected[0])!,"无效.lnk");
        tile.Paths.Add(missing);Store.Save(profile,layout);
        File.WriteAllText(collision,"原有同名");
        string copy=Path.Combine(mine,"个人 (栖格).lnk");
        string valid=File.ReadAllText(layout);
        File.Move(layout,layout+".saved");
        expect(Blocked()&&collected.All(TileFiles.Exists),"当前布局丢失时不猜测备份中的原件");
        File.WriteAllText(layout,"{");
        expect(Blocked()&&collected.All(TileFiles.Exists),"当前布局损坏阻止卸载，不移动旧收纳原件");
        File.WriteAllText(layout,"{}");
        expect(Blocked()&&collected.All(TileFiles.Exists),"空布局无法证明原件归属时停止卸载");
        File.WriteAllText(layout,valid);
        using(var locked=File.Open(collected[1],FileMode.Open,FileAccess.Read,FileShare.None)){
            expect(Blocked()&&collected.All(TileFiles.Exists)&&!File.Exists(copy)&&File.ReadAllText(layout)==valid,
                "有原件被占用，卸载停止并回滚已归还项目");
        }
        Restore();
        var after=Store.Read(layout);
        expect(File.ReadAllText(copy)==first&&File.ReadAllText(collision)=="原有同名"&&File.ReadAllText(second)==second&&
            !collected.Any(TileFiles.Exists)&&!File.Exists(journal),
            "卸载后还原个人和公共桌面，跨桌面同名时不覆盖并保留扩展名");
        expect(after.Tiles[0].Paths.SequenceEqual(new[]{copy,live,other,second,missing})&&
            after.Tiles[2].Folder==mapped&&File.ReadAllText(member)==member&&File.ReadAllText(live)==live&&
            File.ReadAllText(other)==other&&!File.Exists(missing),
            "卸载保留布局的路径与顺序，映射、虚拟、外部和失效引用保持原状");
        var saved=File.ReadAllText(layout);Restore();
        expect(File.ReadAllText(layout)==saved,"重复归还不会改动已完成的布局");

        // Replay an interrupted uninstall in which only the public file moved.
        var taken=storage.Apply(after,b=>b.Collect(after,new[]{copy,second}),p=>Store.Save(p,layout));
        var planned=taken.Select((p,i)=>new{Stored=p,Desktop=i==0?copy:second,Id=RecycleBin.Identify(p)}).ToArray();
        Store.WriteText(journal,System.Text.Json.JsonSerializer.Serialize(planned,Store.Json));
        File.Move(taken[1],second);
        Restore();
        expect(File.ReadAllText(second)==second&&File.ReadAllText(copy)==first&&!File.Exists(journal)&&
            Store.Read(layout).Tiles[0].Paths.SequenceEqual(new[]{copy,live,other,second,missing}),
            "卸载中断后按身份续传公共与个人原件，不重复移动");

        var one=Store.Read(layout);
        var previous=storage.Apply(one,b=>b.Collect(one,new[]{second}),p=>Store.Save(p,layout)).Single();
        var stale=new[]{new{Stored=previous,Desktop=second,Id=RecycleBin.Identify(previous)}};
        Store.WriteText(journal,System.Text.Json.JsonSerializer.Serialize(stale,Store.Json));
        File.Move(previous,Path.Combine(root,"原件另存.url"));
        File.WriteAllText(previous,"用户新文件");
        expect(Blocked()&&File.ReadAllText(previous)=="用户新文件"&&!File.Exists(second),
            "旧清单与同名新文件身份不符时阻止卸载");
    }
}
#endif
