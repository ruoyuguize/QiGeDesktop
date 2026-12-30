#if QIGE_CHECKS
namespace QiGe;

internal static class SteamInstallChecks {
    internal static void Run(string work,Action<bool,string> expect){
        string root=Directory.CreateDirectory(Path.Combine(work,"Steam 模拟")).FullName;
        string main=Directory.CreateDirectory(Path.Combine(root,"steamapps")).FullName;
        string other=Path.Combine(work,"第二库"),apps=Path.Combine(other,"steamapps");
        string vdf=Path.Combine(main,"libraryfolders.vdf");
        string Library(int index,string path,string entries="")=>
            $"\"{index}\" {{ \"path\" \"{path.Replace("\\","\\\\")}\" \"label\" \"\" \"apps\" {{ {entries} }} }}";
        string data="\"libraryfolders\"\r\n{\r\n"+Library(0,root)+"\n"+Library(1,other,"\"123\" \"5678\"")+"\n}";
        File.WriteAllText(vdf,data);
        expect(SteamInstall.Idle(0,0,0)&&!SteamInstall.Idle(null,0,0)&&!SteamInstall.Idle("0",0,0)&&
            !SteamInstall.Idle(1,0,0)&&!SteamInstall.Idle(0,1,0)&&!SteamInstall.Idle(0,0,1),
            "Steam 需明确未安装，运行、更新及未知状态均保留");
        expect(!new SteamInstall().Absent(root,"456"),"Steam 副库不可用时保留快捷方式");
        Directory.CreateDirectory(apps);
        expect(new SteamInstall().Absent(root.Replace('\\','/'),"456")&&!new SteamInstall().Absent(root,"123"),
            "Steam 支持多库和空库，保留副库已有的游戏");
        File.WriteAllText(Path.Combine(apps,"appmanifest_456.acf"),"");
        expect(!new SteamInstall().Absent(root,"456"),"Steam 已有安装清单时不依赖汇总缓存");
        Directory.CreateDirectory(Path.Combine(main,"downloading","789"));
        expect(!new SteamInstall().Absent(root,"789"),"Steam 正在下载的项目不得提示删除");
        foreach(var bad in new[]{data.Substring(0,data.Length-1),data+" garbage",data.Replace("\"apps\"","\"unknown\""),
            "\"libraryfolders\" {}", "\"libraryfolders\" {"+Library(0,other)+"}"}){
            File.WriteAllText(vdf,bad);
            expect(!new SteamInstall().Absent(root,"999"),"Steam 清单不完整、格式未知或缺主库时保留快捷方式");
        }
    }
}
#endif
