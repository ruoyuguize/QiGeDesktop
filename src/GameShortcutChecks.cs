#if QIGE_CHECKS
namespace QiGe;

internal static class GameShortcutChecks {
    internal static async Task Run(TileWindow owner,string work,string output,Action<bool,string> expect){
        SteamInstallChecks.Run(work,expect);
        string dir=Directory.CreateDirectory(Path.Combine(work,"游戏快捷方式")).FullName;
        string link=Path.Combine(dir,"测试游戏.lnk"),url=Path.Combine(dir,"示例游戏.url");
        string exe=Path.Combine(dir,"steam.exe"),games=Path.Combine(dir,"示例 Games");
        File.WriteAllText(exe,"fixture");
        static bool Removed(uint id)=>id==123;
        static string Address(string uri)=>"[InternetShortcut]\r\nURL="+uri;
        foreach(var uri in new[]{"steam://rungameid/123","STEAM://Run/123/","steam://launch/123"}){
            File.WriteAllText(url,Address(uri));
            expect(MissingShortcut.Inspect(url,Removed)?.Description.Contains("AppID 123")==true&&
                MissingShortcut.Inspect(url,_=>false)==null,"Steam 仅提示明确未安装的游戏 "+uri);
        }
        File.WriteAllBytes(url,Encoding.ASCII.GetBytes(Address("steam://run/123")+"\r\nIconFile=")
            .Concat(new byte[]{0xD6,0xD0,0x2E,0x69,0x63,0x6F}).ToArray());
        var steam=MissingShortcut.Inspect(url,Removed);
        expect(steam?.Steam==true&&steam.Target=="steam://rungameid/123","忽略非 UTF-8 图标字段，保留安全的 Steam 游戏入口");
        bool opened=false;
        var dialog=RecycleBin.Confirmation(owner,new[]{url},steam?.Description,()=>opened=true);
        try{
            dialog.Show();dialog.UpdateLayout();
            var options=Checks.Children<Button>(dialog).ToArray();
            expect(options.Single(b=>b.IsDefault).IsCancel&&options.Any(b=>b.Content as string=="用 Steam 打开")&&
                !opened,"未安装游戏可选择用 Steam 打开，默认操作仍为取消");
            SavePicture((FrameworkElement)dialog.Content,Path.Combine(output,"steam-dialog.png"));
        }finally{dialog.Close();}
        foreach(var address in new[]{"steam://store/123","steam://install/123","steam://run/123/extra",
            "steam://rungameid/123?x","steam://rungameid/123#x","steam://rungameid/0123","steam://rungameid/4294967299",
            "steam://run/123\r\nURL=steam://run/456","wegame://launch/123","https://example.org/steam://run/123",
            "com.epicgames.launcher://apps/game%3Aid%3Aartifact?action=launch"}){
            File.WriteAllText(url,Address(address));
            expect(MissingShortcut.Inspect(url,Removed)==null,"保留非游戏启动、未知或不完整的链接");
        }
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true)!)!;
        try{
            dynamic shortcut=shell.CreateShortcut(link);
            try{
                shortcut.TargetPath=exe;
                shortcut.Arguments="-applaunch 123";
                shortcut.Save();
            }finally{Marshal.ReleaseComObject(shortcut);}
        }finally{Marshal.ReleaseComObject(shell);}
        expect(MissingShortcut.Inspect(link,Removed)?.Description.Contains("AppID 123")==true&&
            MissingShortcut.Inspect(link,_=>false)==null&&File.Exists(exe),"启动器仍在时读取 .lnk 的 Steam 启动参数");
        expect(GameShortcut.Command("steam.exe","-- \"steam://run/123\"",Removed)!=null&&
            GameShortcut.Command("other.exe","-applaunch 123",Removed)==null&&
            GameShortcut.Command("steam.exe","-applaunch 123 extra",Removed)==null,"启动器参数必须与目标匹配");
        string epic="com.epicgames.launcher://apps/"+Uri.EscapeDataString(games.Replace('\\','/'))+"?action=launch&silent=true";
        string gog="/command=runGame /gameId=123 /path=\""+games+"\"";
        File.WriteAllText(url,Address(epic));
        expect(MissingShortcut.Inspect(url)?.Target.Contains(games)==true&&
            GameShortcut.Command("GalaxyClient.exe",gog,Removed)?.Contains(games)==true,"Epic 和 GOG 游戏路径含空格时仍能确认目标丢失");
        expect(GameShortcut.Address(epic.Replace("action=launch","action=installer"),Removed)==null&&
            GameShortcut.Address("com.epicgames.launcher://apps/%5C%5Cserver%5Cshare%5Cgame?action=launch",Removed)==null,
            "不将安装指令或网络路径识别为失效游戏");
        Directory.CreateDirectory(games);
        expect(MissingShortcut.Inspect(url)==null&&GameShortcut.Command("GalaxyClient.exe",gog,Removed)==null,
            "重新安装 Epic 和 GOG 游戏后不再建议删除");

        // Do not consult real registry state for the simulated -applaunch link.
        File.Move(link,link+".fixture");
        // No real launcher, desktop or deletion in this test.
        string second=Path.Combine(dir,"另一个失效入口.url");
        string first=Path.Combine(dir,"原游戏快捷方式.url");
        File.WriteAllText(first,Address(new Uri(Path.Combine(dir,"gone.exe")).AbsoluteUri));
        File.WriteAllText(second,Address(new Uri(Path.Combine(dir,"missing.exe")).AbsoluteUri));
        var profile=new Profile{Tiles=new(){new Tile{Paths=new(){first,first}},new Tile{Folder=games,Paths=new(){second}}}};
        var grouped=ShortcutScan.Grouped(profile);
        expect(grouped.SequenceEqual(new[]{first,first})&&ShortcutScan.Find(grouped,new[]{dir},default)
            .Select(m=>m.PathName).ToHashSet().SetEquals(new[]{first,second}),"扫描去重，包含普通格和桌面，不遍历映射目录");
        var scan=new ShortcutScan(owner,new[]{first,second,first},Array.Empty<string>());
        try{
            scan.Show();
            for(int i=0;i<60&&!Checks.Children<CheckBox>(scan).Any();i++)await Task.Delay(50);
            var boxes=Checks.Children<CheckBox>(scan).ToArray();
            var next=Checks.Children<Button>(scan).Single(b=>b.Content as string=="下一步");
            expect(boxes.Length==2&&!next.IsEnabled&&boxes.All(b=>b.IsChecked!=true),"扫描结果不默认勾选，未选时不能继续");
            if(boxes.Length>0){
                var all=Checks.Children<Button>(scan).Single(b=>b.Content as string=="全选");
                all.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                expect(boxes.All(b=>b.IsChecked==true)&&next.IsEnabled,"全选只勾选扫描结果");
                all.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                expect(boxes.All(b=>b.IsChecked==false)&&!next.IsEnabled,"取消全选后不能继续");
                boxes[0].IsChecked=true;
                expect(next.IsEnabled&&scan.Selection.Length==0,"勾选只启用下一步，尚未提交回收");
                SavePicture((FrameworkElement)scan.Content,Path.Combine(output,"shortcut-scan.png"));
            }
        }finally{scan.Close();}
        expect(scan.Selection.Length==0&&File.Exists(first)&&File.Exists(second),"取消扫描保留全部快捷方式");
    }
}
#endif
