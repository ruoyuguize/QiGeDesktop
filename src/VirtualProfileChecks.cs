#if QIGE_CHECKS && QIGE_VIRTUAL
using System.Text.Json;
namespace QiGe;

internal static class VirtualProfileChecks {
    internal static void Run(string work,Action<bool,string> expect){
        var root=Path.Combine(work,Guid.NewGuid().ToString("N"));
        string Folder(string name)=>Directory.CreateDirectory(Path.Combine(root,name)).FullName;
        var mine=Folder("个人");var common=Folder("公共");
        var source=Folder("正式版");var preview=Path.Combine(root,"测试版");
        var storage=new DesktopStorage(mine,common,Folder("收纳"));
        string Saved(string name)=>Path.Combine(source,name);
        string Local(string name)=>Path.Combine(preview,name);
        var layout=Saved("layout.json");var journal=Saved("desktop-return.json");
        var exe=Path.Combine(mine,"程序.exe");var link=Path.Combine(common,"工具.lnk");
        var replaced=Path.Combine(mine,"已替换.txt");
        var other=Path.Combine(root,"外部.txt");File.WriteAllText(other,"外部");
        var cfg=Profile.New();var a=cfg.Tiles[0];var b=cfg.Tiles[1];
        var map=cfg.NewGroup("映射",Folder("映射目录"));map.MappedOrder=new[]{"乙","甲"};
        a.Sort=2;a.Y=24;a.Paths.AddRange(new[]{link,other,exe});b.Paths.Add(replaced);
        var entries=new[]{link,exe,replaced};
        foreach(var path in entries)File.WriteAllText(path,"原件");
        var stored=storage.Apply(cfg,batch=>batch.Collect(cfg,entries),p=>Store.Save(p,layout));

        // Use the production journal writer, including a public item which
        // had to take a different name on the simulated personal desktop.
        var conflict=Path.Combine(mine,Path.GetFileName(link));File.WriteAllText(conflict,"同名");
        storage.ReturnOnExit(cfg,journal);
        var returned=Directory.GetFiles(mine,"*.lnk").Single(p=>!Profile.Eq(p,conflict));
        File.AppendAllText(exe,"原地编辑");
        File.Move(replaced,Path.Combine(root,"原件另存.txt"));File.WriteAllText(replaced,"原件");
        Store.WriteText(Saved("taskbar.json"),"{\"Enabled\":true}");
        Store.WriteText(Saved("audio.json"),"{\"Version\":2,\"Enabled\":false,\"Presets\":[]}");
        Store.WriteText(Saved("desktop-owner.txt"),Guid.NewGuid().ToString("N"));
        var original=Directory.GetFiles(source).ToDictionary(p=>p,p=>File.ReadAllBytes(p));
        var desktop=Directory.GetFiles(mine);
        var ids=desktop.Select(RecycleBin.Identify).ToArray();

        VirtualProfile.Seed(source,preview,storage);
        var test=Store.Read(Local("layout.json"));
        expect(test.Tiles[0].Paths.SequenceEqual(new[]{returned,other,exe})&&
            test.Tiles[0].Sort==2&&test.Tiles[0].Y==24&&File.ReadAllText(conflict)=="同名",
            "测试版按归还清单识别公共桌面同名冲突和原地编辑，保留顺序与外部引用");
        expect(test.Tiles[1].Paths.Single()==stored[2]&&!TileFiles.Visible(test.Tiles[1]).Any()&&
            test.Tiles[2].Folder==map.Folder&&test.Tiles[2].MappedOrder!.SequenceEqual(map.MappedOrder!),
            "相同内容的新文件不会替代原件，映射目录及顺序不变");
        expect(Directory.GetFiles(preview).Length==3&&new[]{"audio.json","taskbar.json"}.All(name=>
            File.ReadAllBytes(Local(name)).SequenceEqual(original[Saved(name)])),
            "首次仅导入布局、任务栏与音频配置，跳过正式版运行标记和归还清单");

        var manual=Store.Read(layout);manual.Tiles[1].Paths.Add(returned);
        var imported=VirtualProfile.Import(manual,journal,storage);
        expect(imported.Tiles[0].Paths.SequenceEqual(new[]{stored[0],other,exe})&&
            imported.Tiles[1].Paths.Contains(returned)&&manual.Tiles[0].Paths.Last()==stored[1],
            "手动导入避让已有引用，不重复绑定或改写传入布局");
        var invalid=Path.Combine(root,"无效清单.json");
        Store.WriteText(invalid,JsonSerializer.Serialize(new[]{new{Stored=stored[0],Desktop=other,Id=RecycleBin.Identify(other)}},Store.Json));
        bool rejected=false;
        try{VirtualProfile.Import(cfg,invalid,storage);}catch(InvalidDataException){rejected=true;}
        expect(rejected,"即使文件身份匹配，也拒绝指向桌面外的归还记录");

        test.Tiles[0].Title="测试版自定义";Store.Save(test,Local("layout.json"));
        Store.WriteText(Local("taskbar.json"),"{\"Enabled\":false}");
        Store.WriteText(Local("audio.json"),"{\"Version\":2,\"Enabled\":true,\"Presets\":[]}");
        var saved=Directory.GetFiles(preview).ToDictionary(p=>p,p=>File.ReadAllBytes(p));
        VirtualProfile.Seed(source,preview,storage);
        expect(saved.All(pair=>File.ReadAllBytes(pair.Key).SequenceEqual(pair.Value)),
            "测试版二次启动保留独立布局、备份与偏好");
        expect(Directory.GetFiles(source).Length==original.Count&&original.All(pair=>File.ReadAllBytes(pair.Key).SequenceEqual(pair.Value))&&
            Directory.GetFiles(mine).Length==desktop.Length&&RecycleBin.Matches(desktop,ids)&&!stored.Any(TileFiles.Exists),
            "测试版迁移和重启不改写正式版数据，也不移动桌面原件");
    }
}
#endif
