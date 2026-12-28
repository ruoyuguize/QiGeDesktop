using System.Windows.Automation;
using ScreenBounds=System.Drawing.Rectangle;

namespace QiGe;

internal static partial class TaskbarPosition {
    // Indices match DesktopTaskbarLoSetting. Do not use APPBARDATA.uEdge.
    internal static readonly string[] Labels={"底部","顶部","左侧","右侧"};
    internal static string Label(int index)=>index is >=0 and <=3?Labels[index]:"未识别";
    static int Detect(ScreenBounds screen,Native.RectI bar){
        if(bar.H<=0||bar.W<=0||screen.Width<=0||screen.Height<=0)return -1;
        if(bar.W>bar.H&&bar.W>=screen.Width/2){
            int bottom=Math.Abs(screen.Bottom-bar.B),top=Math.Abs(screen.Top-bar.T);
            if(Math.Min(bottom,top)>bar.H)return -1;
            return bottom<top?0:1;
        }
        if(bar.H>bar.W&&bar.H>=screen.Height/2){
            int left=Math.Abs(screen.Left-bar.L),right=Math.Abs(screen.Right-bar.R);
            if(Math.Min(left,right)>bar.W)return -1;
            return left<right?2:3;
        }
        return -1;
    }
    internal static int Current(){
        var tray=Native.FindWindowEx(0,0,"Shell_TrayWnd",null);
        if(tray==0||!Native.GetWindowRect(tray,out var bounds))return -1;
        return Detect(Forms.Screen.FromHandle(tray).Bounds,bounds);
    }
    internal static string Describe(){
        string message=WindowsTaskbarLocation.Access(out int selected);
        return $"系统接口 = {(message.Length==0?"可用":message)}  系统设置 = {Label(selected)}  实际位置 = {Label(Current())}";
    }
    internal static async Task<string> ApplyAsync(int index){
        if(index<0||index>=Labels.Length)return "任务栏位置无效。";
        string error=WindowsTaskbarLocation.Access(out _,index);
        if(error.Length!=0)return error;
        // Settings apply asynchronously. Never claim success from HRESULT or
        // a saved preference alone. Wait for the native tray to move too.
        for(int attempt=0;attempt<18;attempt++){
            await Task.Delay(130);
            if(Current()!=index)continue;
            var result=WindowsTaskbarLocation.Access(out var selected);
            if(result.Length==0&&selected==index)return "";
        }
        return "尚未确认系统任务栏移动，请在 Windows 任务栏设置中检查。";
    }
}

internal sealed partial class Settings {
    void TaskbarPositionRows(){
        var info=Txt("",12,Muted);
        var caption=Txt("任务栏位置",14,Ink,true);
        int actual=-1;
        string reason="";
        Action? submit=null,updateButtons=null;
        var apply=Btn("应用位置",()=>submit?.Invoke());
        var location=Choice(TaskbarPosition.Labels,-1,_=>updateButtons?.Invoke());
        location.Width=98;
        var system=Btn("系统设置",()=>{if(!m.Preview)Native.Open("ms-settings:taskbar");});
        system.ToolTip="打开 Windows 设置中的个性化 → 任务栏 → 任务栏行为";
        AutomationProperties.SetName(location,"任务栏位置");
        AutomationProperties.SetName(apply,"应用任务栏位置");
        AutomationProperties.SetName(system,"打开 Windows 任务栏设置");
        void Buttons(){
            location.IsEnabled=!taskbarGeometryBusy&&(m.Preview||reason.Length==0);
            apply.IsEnabled=!taskbarGeometryBusy&&!m.Preview&&reason.Length==0&&
                location.SelectedIndex>=0&&location.SelectedIndex!=actual;
            system.IsEnabled=!taskbarGeometryBusy&&!m.Preview;
        }
        void Update(string error=""){
            actual=TaskbarPosition.Current();
            reason=WindowsTaskbarLocation.Access(out int chosen);
            location.SelectedIndex=actual>=0?actual:chosen;
            string notice=m.Preview?"预览模式仅展示四个位置，不改动系统。":
                error.Length>0?error:reason.Length>0?reason:"移动整条 Windows 任务栏，退出栖格后仍保留。";
            info.Text="当前"+TaskbarPosition.Label(actual)+"。"+notice;
            info.Foreground=B(!m.Preview&&(reason.Length>0||error.Length>0)?"#9D5723":Muted);
            Buttons();
        }
        async Task MoveBar(){
            if(m.Preview||taskbarGeometryBusy||!apply.IsEnabled)return;
            GeometryBusy(true);
            info.Text="正在核对 Windows 任务栏位置…";
            string error;
            try{
                error=await TaskbarPosition.ApplyAsync(location.SelectedIndex);
                if(error.Length==0)m.Taskbar.RefreshLater();
            }
            catch(Exception e){error="位置调整未完成。"+e.Message;}
            GeometryBusy(false);
            if(location.IsLoaded)Update(error);
        }
        void Returned(object? sender,EventArgs e){if(!taskbarGeometryBusy)Update();}
        void Changed(){if(taskbarGeometryBusy)Buttons();else Update();}
        var controls=Row(location,apply.Gap(left:8),system.Gap(left:8));
        submit=()=>_ = MoveBar();
        updateButtons=Buttons;
        var card=Card(Stack(Docked(caption,controls),info.Gap(7)));
        card.Loaded+=(_,_)=>{Activated+=Returned;geometryChanged+=Changed;};
        card.Unloaded+=(_,_)=>{Activated-=Returned;geometryChanged-=Changed;};
        Update();
        Add(card);
    }
}

// Native WinRT settings provider in recent Windows 11 builds. Its internal
// interface can disappear. Query the specific IID, policy, capability and
// current value before writing. Older systems use the Windows Settings link.
// The UI indexes (bottom, top, left, right) differ from APPBARDATA.uEdge.
// ABI reference: Windows.Foundation.IPropertyValue(Statics) and
// https://github.com/ramensoftware/windhawk-mods/blob/main/mods/taskbar-drag-lock.wh.cpp
internal static class WindowsTaskbarLocation {
    const string Location="SystemSettings.Desktop.Taskbar.DesktopTaskbarLoSetting";
    const string Size="SystemSettings.Desktop.Taskbar.DesktopTaskbarSizeSetting";
    static readonly Guid SettingId=new Guid("40C037CC-D8BF-489E-8697-D66BAA3221BF");
    static readonly Guid PropertyId=new Guid("4BD682DD-7554-40E9-9A9B-82654EDE7E62");
    static readonly Guid FactoryId=new Guid("629BDBC8-D932-4FF4-96B9-8D96C5C1E858");
    [DllImport("combase.dll")] static extern int RoInitialize(int mode);
    [DllImport("combase.dll")] static extern void RoUninitialize();
    [DllImport("combase.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int WindowsCreateString(string value,int length,out nint handle);
    [DllImport("combase.dll")] static extern int WindowsDeleteString(nint handle);
    [DllImport("combase.dll")] static extern int RoActivateInstance(nint name,out nint result);
    [DllImport("combase.dll")] static extern int RoGetActivationFactory(nint name,ref Guid iid,out nint result);
    delegate int GetFlag(nint item,out byte value);
    delegate int GetValue(nint item,nint name,out nint value);
    delegate int PutValue(nint item,nint name,nint value);
    delegate int ReadInt(nint value,out int result);
    delegate int BoxInt(nint factory,int value,out nint result);

    // Slot offsets below count from the end of IInspectable (six methods).
    static T Method<T>(nint target,int offset)where T:Delegate{
        if(target==0)throw new InvalidOperationException();
        var entry=Marshal.ReadIntPtr(Marshal.ReadIntPtr(target),(6+offset)*IntPtr.Size);
        return Marshal.GetDelegateForFunctionPointer<T>(entry);
    }
    static void Check(int hr)=>Marshal.ThrowExceptionForHR(hr);
    static nint StringHandle(string text){
        Check(WindowsCreateString(text,text.Length,out var handle));
        return handle;
    }
    static bool Flag(nint setting,int offset){
        Check(Method<GetFlag>(setting,offset)(setting,out var value));
        return value!=0;
    }
    static void Release(nint handle){if(handle!=0)Marshal.Release(handle);}
    static int Read(nint setting,nint name){
        nint boxed=0,scalar=0;
        try{
            Check(Method<GetValue>(setting,7)(setting,name,out boxed));
            var id=PropertyId;
            if(boxed==0)throw new InvalidOperationException();
            Check(Marshal.QueryInterface(boxed,ref id,out scalar));
            Check(Method<ReadInt>(scalar,5)(scalar,out int index)); // IPropertyValue.GetInt32
            if(index<0||index>3)throw new InvalidOperationException();
            return index;
        }finally{Release(scalar);Release(boxed);}
    }
    static void Write(nint setting,nint name,int index){
        nint factoryName=StringHandle("Windows.Foundation.PropertyValue"),factory=0,boxed=0;
        try{
            var id=FactoryId;
            Check(RoGetActivationFactory(factoryName,ref id,out factory));
            Check(Method<BoxInt>(factory,4)(factory,index,out boxed)); // IPropertyValueStatics.CreateInt32
            if(boxed==0)throw new InvalidOperationException();
            Check(Method<PutValue>(setting,8)(setting,name,boxed));
        }finally{Release(boxed);Release(factory);WindowsDeleteString(factoryName);}
    }
    internal static string Access(out int current,int? requested=null)=>
        ReadOrChange(Location,"位置",3,out current,requested);
    internal static string AccessSize(out int current,int? requested=null)=>
        ReadOrChange(Size,"高度",1,out current,requested);
    static string ReadOrChange(string provider,string label,int max,out int current,int? requested){
        current=-1;
        if(requested.HasValue&&(requested.Value<0||requested.Value>max))return $"任务栏{label}无效。";
        nint handlerName=0,handler=0,setting=0,key=0;
        bool initialized=false;
        try{
            Check(RoInitialize(Thread.CurrentThread.GetApartmentState()==ApartmentState.STA?0:1));
            initialized=true;
            handlerName=StringHandle(provider);
            Check(RoActivateInstance(handlerName,out handler));
            if(handler==0)throw new InvalidOperationException();
            var id=SettingId;
            Check(Marshal.QueryInterface(handler,ref id,out setting));
            if(Flag(setting,2))return $"任务栏{label}由组策略管理。";
            if(!Flag(setting,3)||!Flag(setting,4))return $"Windows 未开放{label}选项。请检查系统版本和任务栏行为设置。";
            if(Flag(setting,6))return "Windows 正在更新任务栏设置，请稍后重试。";
            key=StringHandle("Value");
            current=Read(setting,key);
            if(current>max){current=-1;return $"未识别的任务栏{label}选项，请打开 Windows 任务栏设置。";}
            if(requested.HasValue&&requested.Value!=current)Write(setting,key,requested.Value);
            return "";
        }catch(Exception ex){
            return $"无法访问系统{label}选项，请打开 Windows 任务栏设置。("+ex.HResult.ToString("X8")+")";
        }finally{
            if(key!=0)WindowsDeleteString(key);
            Release(setting);Release(handler);
            if(handlerName!=0)WindowsDeleteString(handlerName);
            if(initialized)RoUninitialize();
        }
    }
}
