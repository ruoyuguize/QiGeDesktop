namespace QiGe;

// Appearance rules are optional. Avoiding application content is independent.
internal sealed partial class TaskbarScene {
    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] static extern nint GetTopWindow(nint h);
    [DllImport("user32.dll")] static extern bool IsZoomed(nint h);
    [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")] static extern nint GetStyle(nint h,int index);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(nint h,StringBuilder text,int len);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(nint h,int attr,out int data,int size);
    [StructLayout(LayoutKind.Sequential)] struct Power {public byte Line,Flags,Percent,Saver;public uint Remaining,Full;}
    [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out Power data);
    static string Title(nint h){
        var text=new StringBuilder(512);GetWindowText(h,text,text.Capacity);return text.ToString();
    }
    readonly Dictionary<uint,string> names=new();
    long expires;
    string Name(uint pid){
        if(names.TryGetValue(pid,out var existing))return existing;
        try{using var proc=Process.GetProcessById((int)pid);return names[pid]=proc.ProcessName+".exe";}
        catch(ArgumentException){}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
        return "";
    }
    internal static int Special(string process,string cls,string title){
        if(Profile.Eq(process,"StartMenuExperienceHost.exe"))return 3;
        if(Profile.Eq(process,"SearchUI.exe")||Profile.Eq(process,"SearchHost.exe")||Profile.Eq(process,"SearchApp.exe"))return 4;
        if(cls=="MultitaskingViewFrame"||cls=="TaskSwitcherWnd"||
           Profile.Eq(process,"explorer.exe")&&(title=="任务视图"||title=="Task View"))return 5;
        return 0;
    }
    internal int Read(TaskbarOptions options,nint tray){
        var styles=options.Scenes;
        if(!styles.Skip(1).Any(style=>style.Enabled))return 0;
        if(styles[6].Enabled&&GetSystemPowerStatus(out var power)&&power.Saver==1)return 6;
        long now=Platform.GetTickCount64();
        if(now>expires){names.Clear();expires=now+5000;}
        var focus=GetForegroundWindow();
        if(focus!=0){
            Native.GetWindowThreadProcessId(focus,out uint pid);
            if(pid!=Platform.GetCurrentProcessId()){
                int special=Special(Name(pid),Native.ClassName(focus),styles[5].Enabled?Title(focus):"");
                if(special!=0&&styles[special].Enabled)return special;
            }
        }
        if(!styles[1].Enabled&&!styles[2].Enabled)return 0;
        var ignore=options.IgnoreList();
        bool needTitle=options.Rules.Any(r=>r.Kind=="window_title");
        var monitor=Forms.Screen.FromHandle(tray).Bounds;
        int visible=-1,remaining=512;
        for(nint h=GetTopWindow(0);h!=0&&--remaining>0;h=Native.GetWindow(h,2)){
            if(!Native.IsWindowVisible(h)||Native.IsIconic(h)||(GetStyle(h,-20)&0x80)!=0)continue;
            Native.GetWindowThreadProcessId(h,out uint pid);
            if(pid==0||pid==Platform.GetCurrentProcessId()||!Native.GetWindowRect(h,out var b)||b.W<2||b.H<2||
                b.L>=monitor.Right||b.R<=monitor.Left||b.T>=monitor.Bottom||b.B<=monitor.Top)continue;
            string cls=Native.ClassName(h);
            if(cls is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Progman" or "WorkerW" or "#32768" or "Windows.UI.Input.InputSite.WindowClass")continue;
            if(TaskbarSession.InputSwitchOverlay(cls,pid)||
               DwmGetWindowAttribute(h,14,out var cloaked,4)==0&&cloaked!=0)continue;
            var process=Name(pid);
            if(string.IsNullOrEmpty(process)||ignore.Contains(process)||Special(process,cls,"")!=0)continue;
            if(!Forms.Screen.FromHandle(h).Bounds.Equals(monitor))continue;
            string title=needTitle?Title(h):"";
            if(styles[2].Enabled&&IsZoomed(h))return options.Choice(2,process,title,cls,h==focus);
            if(styles[1].Enabled&&visible<0){
                visible=options.Choice(1,process,title,cls,h==focus);
                if(!styles[2].Enabled)break;
            }
        }
        return Math.Max(0,visible);
    }
}
