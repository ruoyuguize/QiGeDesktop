#if QIGE_CHECKS
namespace QiGe;

internal static class MissingShortcutChecks {
    internal static void Run(Manager manager,TileWindow owner,string work,string output,Action<bool,string> expect){
        if(!manager.Preview)throw new InvalidOperationException();
        string dir=Directory.CreateDirectory(Path.Combine(work,"卸载测试")).FullName;
        string link=Path.Combine(dir,"示例软件.lnk"), url=Path.Combine(dir,"本地文件.url");
        string exe=Path.Combine(dir,"示例软件.exe"), saved=exe+".saved";
        File.WriteAllText(exe,"temporary test fixture");
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true)!)!;
        try{
            dynamic shortcut=shell.CreateShortcut(link);
            try{
                shortcut.TargetPath=exe;
                shortcut.IconLocation=exe+".missing.ico,0";
                shortcut.Save();
            }finally{Marshal.ReleaseComObject(shortcut);}
        }finally{Marshal.ReleaseComObject(shell);}
        var original=File.ReadAllBytes(link);
        expect(MissingShortcut.Inspect(link)==null,"目标存在时忽略丢失的图标资源");
        File.Move(exe,saved);
        var missing=MissingShortcut.Inspect(link);
        expect(missing?.Target==exe&&missing.PathName==link,"软件卸载后识别失效的本地快捷方式");
        expect(MissingShortcut.MissingFile(Path.Combine(dir,"已卸载","bin","app.exe"))!=null,
            "卸载时一并移除安装目录也能检测");
        expect(MissingShortcut.MissingFile(@"\\offline\share\app.exe")==null&&
            MissingShortcut.MissingFile(@"%QIGE_TEST_UNKNOWN%\app.exe")==null&&
            MissingShortcut.Inspect(exe)==null,"跳过网络路径、未展开的变量和非快捷方式");
        const string apps=@"::{4234D49B-0245-4DF3-B780-3893943456E1}\";
        const string absent="QiGe.Test.AbsentPackage_8wekyb3d8bbwe!App";
        expect(MissingShortcut.MissingPackage(apps+absent)==absent&&
            MissingShortcut.MissingPackage(apps+"Desktop.App")==null,
            "识别已卸载的应用包，保留普通 Shell 项目");
        string damaged=Path.Combine(dir,"损坏.lnk");
        File.WriteAllText(damaged,"invalid");
        expect(MissingShortcut.Inspect(damaged)==null,"无法解析快捷方式时不建议删除");
        foreach(var address in new[]{"https://example.org/","steam://rungameid/123","file://server/share/example.exe"}){
            File.WriteAllText(url,"[InternetShortcut]\r\nURL="+address+"\r\nIconFile="+exe);
            expect(MissingShortcut.Inspect(url)==null,"保留非本地链接 "+address);
        }
        File.WriteAllBytes(url,Encoding.ASCII.GetBytes("[InternetShortcut]\r\nURL=file:///C:/")
            .Concat(new byte[]{0xD6,0xD0,0x2E,0x65,0x78,0x65}).ToArray());
        expect(MissingShortcut.Inspect(url)==null,"跳过未知编码的本地文件网址，避免乱码误判");
        File.WriteAllText(url,"[InternetShortcut]\r\nURL="+new Uri(exe).AbsoluteUri);
        expect(MissingShortcut.Inspect(url)?.Target==exe,"只对明确指向失效本地文件的 URL 提示");
        File.Move(saved,exe);
        expect(MissingShortcut.Inspect(link)==null&&MissingShortcut.Inspect(url)==null,
            "确认前重新安装，原来的失效判断不再成立");
        File.Move(exe,saved);
        File.Move(link,link+".original");File.WriteAllBytes(link,original);
        expect(MissingShortcut.Inspect(link)!=missing,"确认期间同名替换后原确认失效");
        if(MissingShortcut.Inspect(link)==null)return; // never open a test program
        var tile=new Tile{Title="失效快捷方式",Paths=new(){link,url}};
        manager.Config.Tiles.Add(tile);
        string[]? requested=null;
        manager.CheckDeleteRequest=paths=>{
            requested=paths;
            if(paths.SequenceEqual(new[]{link}))File.Move(link,link+".removed");
        };
        void Open(bool confirm){
            bool seen=false;
            owner.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
                var prompt=owner.OwnedWindows.OfType<Window>().Single(w=>w.Title.Contains("删除确认"));
                try{
                    seen=true;
                    var buttons=Checks.Children<Button>(prompt).ToArray();
                    var details=Checks.Children<TextBox>(prompt).Single().Text;
                    expect(buttons.Single(b=>b.IsDefault).IsCancel&&details.Contains(link)&&details.Contains(exe),
                        "失效提示默认取消，显示链接和原目标");
                    if(!confirm)SavePicture((FrameworkElement)prompt.Content,Path.Combine(output,"missing-shortcut.png"));
                    buttons.Single(b=>b.IsCancel!=confirm).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }finally{if(prompt.IsVisible)prompt.DialogResult=false;}
            }));
            manager.OpenItem(owner,link);
            expect(seen&&!manager.Deleting,"打开失效快捷方式时显示并关闭确认窗口");
        }
        try{
            Open(false);
            expect(requested==null&&original.SequenceEqual(File.ReadAllBytes(link))&&tile.Paths.Count==2,
                "取消不会修改快捷方式或分组");
            Open(true);
            expect(requested!=null&&requested.SequenceEqual(new[]{link})&&tile.Paths.SequenceEqual(new[]{url})&&
                File.Exists(saved)&&File.Exists(url),"确认后仅请求回收所点链接，清除对应引用并保留其他项目");
        }finally{manager.CheckDeleteRequest=null;manager.Config.Tiles.Remove(tile);}
    }
}
#endif
