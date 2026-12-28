#if QIGE_CHECKS
namespace QiGe;

internal static class FileClipboardChecks {
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)]
    static extern uint DragQueryFile(nint drop,uint index,StringBuilder? path,uint size);

    // Exercise Shell's own reader and menu verbs without touching the live
    // clipboard, invoking a command or moving anything out of the test folder.
    internal static void Run(string work,Action<bool,string> expect){
        using var paths=new ClipboardSample(work);
        var files=paths.Files;
        nint data=FileClipboard.FileList(files);
        try{
            var result=new List<string>();
            uint count=DragQueryFile(data,uint.MaxValue,null,0);
            for(uint i=0;i<count&&i<files.Length;i++){
                uint size=DragQueryFile(data,i,null,0)+1;
                var value=new StringBuilder((int)size);
                DragQueryFile(data,i,value,size);result.Add(value.ToString());
            }
            expect(count==files.Length&&result.SequenceEqual(files),"Windows 读取文件剪贴板数据，保留同名跨目录文件、文件夹、中文与快捷方式本身");
        }finally{FileClipboard.GlobalFree(data);}
        bool Invalid(string[] entries){
            try{FileClipboard.GlobalFree(FileClipboard.FileList(entries));return false;}
            catch(IOException){return true;}
        }
        expect(Invalid(Array.Empty<string>())&&Invalid(new[]{files[0],DesktopOrder.Computer})&&Invalid(new[]{"a.txt"})&&
            Invalid(new[]{files[0]+"\0"+files[1]}),"空选择、虚拟项目、相对路径与非法分隔符不能覆盖剪贴板");
        var ctrl=ModifierKeys.Control;
        expect(FileClipboard.ForKey(Key.C,ctrl,false)==FileClipboard.Transfer.Copy&&
            FileClipboard.ForKey(Key.X,ctrl,false)==FileClipboard.Transfer.Cut&&
            FileClipboard.ForKey(Key.Insert,ctrl,false)==FileClipboard.Transfer.Copy&&
            FileClipboard.ForKey(Key.C,ctrl,true)==null&&FileClipboard.ForKey(Key.X,ctrl|ModifierKeys.Shift,false)==null&&
            FileClipboard.ForKey(Key.C,ModifierKeys.None,false)==null,"格内复制、剪切只响应独立快捷键，不接管连按或组合修饰键");
        expect(FileClipboard.ForVerb("copy")==FileClipboard.Transfer.Copy&&FileClipboard.ForVerb("Cut")==FileClipboard.Transfer.Cut&&
            FileClipboard.ForVerb("copyaspath")==null&&FileClipboard.ForVerb("paste")==null&&FileClipboard.ForVerb("delete")==null,
            "复制和剪切按原生规范命令识别，复制文件路径及其他命令保持原行为");
        expect(ShellMenu.CheckClipboardCommands(new[]{files[0]}),"Windows 文件菜单可识别复制与剪切命令");
        expect(ShellMenu.CheckClipboardCommands(new[]{files[2]}),"Windows 快捷方式菜单可识别复制与剪切命令");
        expect(ShellMenu.CheckClipboardCommands(files.Take(2).ToArray()),"跨目录多选原生菜单可识别复制与剪切命令");
    }
    sealed class ClipboardSample:IDisposable {
        internal string[] Files {get;}
        readonly object shell,shortcut;
        internal ClipboardSample(string work){
            var root=Directory.CreateDirectory(Path.Combine(work,"文件剪贴板")).FullName;
            var folder=Directory.CreateDirectory(Path.Combine(root,"子 目录")).FullName;
            Files=new[]{Path.Combine(root,"样本.txt"),Path.Combine(folder,"样本.txt"),Path.Combine(root,"测试.lnk"),folder};
            File.WriteAllText(Files[0],"one");File.WriteAllText(Files[1],"two");
            shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true)!)!;
            shortcut=((dynamic)shell).CreateShortcut(Files[2]);
            ((dynamic)shortcut).TargetPath=Files[0];((dynamic)shortcut).Save();
        }
        public void Dispose(){
            Marshal.ReleaseComObject(shortcut);Marshal.ReleaseComObject(shell);
        }
    }
}
#endif
