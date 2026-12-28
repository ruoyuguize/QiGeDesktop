#if QIGE_CHECKS
namespace QiGe;
internal static class ItemRenameChecks {
    internal static void Run(Action<bool,string> expect,string directory){
        var root=Directory.CreateDirectory(Path.Combine(directory,Guid.NewGuid().ToString("N"))).FullName;
        string P(string name)=>Path.Combine(root,name);
        var config=new Profile();
        var tile=config.NewGroup("普通");
        var mapped=config.NewGroup("映射",root);
        var layout=P("layout.json");
        void Save(Profile p)=>Store.Save(p,layout);
        string Rename(Tile t,ItemRename.Draft draft,string value)=>ItemRename.Apply(config,t,draft,value,Save,out _);
        bool Reject(Action action){
            try{action();return false;}
            catch(IOException){return true;}
        }
        var link=P("示例.lnk");
        var doc=P("资料.v1.txt");
        var other=P("已有.txt");
        var folder=Directory.CreateDirectory(P("Folder.1")).FullName;
        var nested=Path.Combine(folder,"子项.txt");
        File.WriteAllText(doc,"原文");File.WriteAllText(other,"不可覆盖");File.WriteAllText(nested,"子项");
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true)!)!;
        dynamic shortcut=shell.CreateShortcut(link);
        shortcut.TargetPath=doc;shortcut.Save();
        Marshal.ReleaseComObject((object)shortcut);Marshal.ReleaseComObject((object)shell);
        var bytes=File.ReadAllBytes(link);
        tile.Paths.AddRange(new[]{doc,link,folder,nested});
        mapped.MappedOrder=new[]{Path.GetFileName(link),Path.GetFileName(doc),Path.GetFileName(folder)};
        var sub=config.NewGroup("嵌套映射",folder);
        var original=ItemRename.Edit(link);
        expect(original.Text=="示例"&&original.SelectionLength==2&&original.HiddenSuffix==".lnk"&&
            !ItemRename.ChangesExtension(original,"示例.v2"),"快捷方式编辑隐藏后缀，名称中的句点不改变链接类型");
        expect(ShellMenu.CheckRenameCommand(new[]{link})&&ShellMenu.CheckRenameCommand(new[]{doc})&&
            ShellMenu.CheckRenameCommand(new[]{folder})&&!ShellMenu.CheckRenameCommand(new[]{doc,link}),
            "单个原生文件、文件夹及快捷方式菜单提供重命名，取消多项内联改名");
        string renamed=Rename(tile,original,"示例.v2");
        expect(renamed==P("示例.v2.lnk")&&!File.Exists(link)&&bytes.SequenceEqual(File.ReadAllBytes(renamed))&&
            File.ReadAllText(doc)=="原文"&&tile.Paths[1]==renamed&&mapped.MappedOrder[0]=="示例.v2.lnk",
            "真实原件改名仅修改快捷方式，目标与链接内容、普通格和映射格顺序均保留");
        string changed=Rename(mapped,ItemRename.Edit(renamed),"示例.V2.lnk");
        expect(changed==P("示例.V2.lnk")&&Directory.GetFiles(root).Contains(changed)&&tile.Paths[1]==changed&&
            mapped.MappedOrder[0]=="示例.V2.lnk","映射格支持只改大小写，显式输入链接后缀不重复追加");
        var source=ItemRename.Edit(doc);
        var visible=source with{Text=Path.GetFileName(doc),HiddenSuffix=""};
        var hidden=source with{Text="资料.v1",HiddenSuffix=".txt"};
        expect(source.SelectionLength=="资料.v1".Length&&ItemRename.ChangesExtension(visible,"资料.v1.pdf")&&
            !ItemRename.ChangesExtension(visible,"资料备份.TXT")&&!ItemRename.ChangesExtension(hidden,"资料.pdf"),
            "普通文件预选主名，按系统扩展名可见性判断是否需要确认更换类型");
        expect(new[]{@"..\越界","子目录/越界","不可:用","COM1.txt","aux","",".","..","末尾. ","末尾.",new string('x',256)}
            .All(bad=>Reject(()=>Rename(tile,source,bad)))&&Reject(()=>ItemRename.Edit(DesktopOrder.Computer))&&
            File.ReadAllText(doc)=="原文","拒绝越界路径、非法名称、设备名、过长名称和虚拟项目");
        expect(Reject(()=>Rename(tile,source,"已有.txt"))&&File.ReadAllText(other)=="不可覆盖"&&
            File.ReadAllText(doc)=="原文","重名冲突不覆盖原件或已有文件");
        expect(Reject(()=>ItemRename.Apply(config,tile,hidden,"回滚",_=>throw new IOException("模拟布局失败"),out _))&&
            File.ReadAllText(doc)=="原文"&&!File.Exists(P("回滚.txt"))&&tile.Paths[0]==doc&&mapped.MappedOrder[1]=="资料.v1.txt",
            "布局保存失败时原件名称和映射顺序均回滚");
        var newDoc=Rename(mapped,hidden,"资料.v3");
        expect(newDoc==P("资料.v3.txt")&&File.ReadAllText(newDoc)=="原文"&&tile.Paths[0]==newDoc&&
            mapped.MappedOrder[1]=="资料.v3.txt","隐藏真实扩展名时保留原类型，允许名称中包含句点");
        var oldFolder=ItemRename.Edit(folder);
        string newFolder=Rename(tile,oldFolder,"folder.1");
        var saved=Store.Read(layout);
        expect(oldFolder.SelectionLength==oldFolder.Text.Length&&Directory.GetDirectories(root).Contains(newFolder)&&
            sub.Folder==newFolder&&tile.Paths[3]==Path.Combine(newFolder,"子项.txt")&&File.ReadAllText(tile.Paths[3])=="子项"&&
            saved.Tiles[0].Paths.SequenceEqual(tile.Paths)&&saved.Tiles[1].MappedOrder!.SequenceEqual(mapped.MappedOrder)&&
            saved.Tiles[2].Folder==newFolder,"带句点目录改大小写时同步嵌套路径与映射源，重读布局一致");
        var stale=ItemRename.Edit(newDoc);
        File.Move(newDoc,P("原件.txt"));File.WriteAllText(newDoc,"后来的文件");
        expect(Reject(()=>Rename(tile,stale,"禁止改名.txt"))&&File.ReadAllText(newDoc)=="后来的文件",
            "编辑时同一路径被其他文件替换，拒绝重命名新文件");
        var personal=Directory.CreateDirectory(P("个人桌面")).FullName;
        var shared=Directory.CreateDirectory(P("公共桌面")).FullName;
        var storage=new DesktopStorage(personal,shared,P("模拟收纳"));
        var url=Path.Combine(shared,"站点.url");File.WriteAllText(url,"[InternetShortcut]");
        tile.Paths.Add(url);
        var collected=storage.Apply(config,b=>b.Collect(config,new[]{url}),Save).Single();
        string stored=Rename(tile,ItemRename.Edit(collected),"新站点");
        var restored=storage.Apply(config,b=>b.Release(config,tile,new[]{stored}),Save).Single();
        expect(restored==Path.Combine(shared,"新站点.url")&&File.ReadAllText(restored)=="[InternetShortcut]"&&
            !File.Exists(stored)&&!File.Exists(url),"收纳后改名再移出，按新名称返回原桌面目录");
    }
}
#endif
