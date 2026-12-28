using System.Windows.Automation;
namespace QiGe;

// Windows 11 KB5120998 introduced a system-wide Size preset. This setting
// changes the tray height, unlike IconSizePreference or the retired TaskbarSi.
internal static partial class TaskbarHeight {
    internal static readonly string[] Labels={"标准","小型"};
    internal static string Access(out int index)=>WindowsTaskbarLocation.AccessSize(out index);
    internal static int Current(){
        var tray=Native.FindWindowEx(0,0,"Shell_TrayWnd",null);
        return tray!=0&&Native.GetWindowRect(tray,out var b)?Measure(b):0;
    }
    static int Measure(Native.RectI b)=>b.W>b.H&&b.H>=12?b.H:0;
    static bool Confirmed(int target,int before,int actual,int selected)=>
        selected==target&&before>0&&actual>0&&
        (target==1&&actual<before||target==0&&actual>before);
    internal static string Describe(){
        var error=Access(out var index);
        string preset=error.Length!=0?error:Labels[index];
        return $"系统档位 = {preset}  位置 = {TaskbarPosition.Label(TaskbarPosition.Current())}  主屏高度 = {Current()} px";
    }
    internal static async Task<string> ApplyAsync(int target){
        if(target is not (0 or 1))return "请选择系统支持的任务栏高度。";
        int edge=TaskbarPosition.Current(),before=Current();
        if(edge is not (0 or 1)||before==0)return "请先让任务栏位于屏幕顶部或底部。";
        var error=WindowsTaskbarLocation.AccessSize(out var previous,target);
        if(error.Length>0||previous==target)return error;
        // Wait for Explorer to finish sizing. An accepted setting alone
        // is not confirmation that the actual taskbar changed.
        int last=0;
        for(int i=0;i<24;i++){
            await Task.Delay(140);
            if(TaskbarPosition.Current()!=edge){last=0;continue;}
            int actual=Current();
            if(actual!=last){last=actual;continue;}
            if(Access(out int current).Length==0&&Confirmed(target,before,actual,current))
                return "";
        }
        return "尚未确认实际高度变化。可在 Windows 任务栏行为中检查大小，或选回原档位。";
    }
}

internal sealed partial class Settings {
    // Position and size are system preferences. They stay independent of
    // the appearance switch and are never saved to layout or theme files.
    bool taskbarGeometryBusy;
    event Action? geometryChanged;
    void GeometryBusy(bool value){
        taskbarGeometryBusy=value;
        geometryChanged?.Invoke();
    }
    void TaskbarHeightRows(){
        var caption=Txt("任务栏高度",14,Ink,true);
        var measured=Txt("",12,Accent,true);
        var info=Txt("",12,Muted);
        int selected=-1;
        bool available=false;
        Action? update=null,submit=null;
        var size=Choice(TaskbarHeight.Labels,-1,_=>update?.Invoke());
        size.Width=98;
        var apply=Btn("应用高度",()=>submit?.Invoke());
        var reset=Btn("恢复标准",()=>{if(!m.Preview&&available&&!taskbarGeometryBusy){size.SelectedIndex=0;submit?.Invoke();}});
        AutomationProperties.SetName(size,"任务栏高度");
        AutomationProperties.SetName(apply,"应用任务栏高度");
        AutomationProperties.SetName(reset,"恢复标准任务栏高度");
        reset.ToolTip="将 Windows 任务栏大小改回标准，同时恢复图标尺寸";
        void Buttons(){
            size.IsEnabled=!taskbarGeometryBusy&&(m.Preview||available);
            bool permit=!taskbarGeometryBusy&&!m.Preview&&available;
            apply.IsEnabled=permit&&size.SelectedIndex>=0&&size.SelectedIndex!=selected;
            reset.IsEnabled=permit&&selected==1;
        }
        void Refresh(string error=""){
            int edge=TaskbarPosition.Current(),pixels=TaskbarHeight.Current();
            bool horizontal=edge is 0 or 1&&pixels>0;
            string reason=TaskbarHeight.Access(out selected);
            available=horizontal&&reason.Length==0;
            measured.Text=horizontal?$"主屏 {pixels} px":"";
            if(edge is 2 or 3)reason="竖向任务栏仅支持标准大小。要调整高度，请先将任务栏移到顶部或底部。";
            else if(!horizontal)reason="暂时无法读取任务栏高度，请稍后再试。";
            size.SelectedIndex=available||m.Preview?selected:-1;
            info.Text=m.Preview?"预览模式仅显示高度选项，不改动系统。":
                error.Length>0?error:reason.Length>0?reason:
                "小型会同时缩小图标和任务栏。高度由 Windows 按显示缩放决定，退出后仍保留。";
            info.Foreground=B(!m.Preview&&(reason.Length>0||error.Length>0)?"#9D5723":Muted);
            Buttons();
        }
        async Task Apply(){
            if(m.Preview||taskbarGeometryBusy||!apply.IsEnabled)return;
            int target=size.SelectedIndex;
            GeometryBusy(true);
            info.Text="正在核对 Windows 任务栏高度…";
            string message;
            try{
                message=await TaskbarHeight.ApplyAsync(target);
                m.Taskbar.RefreshLater();
            }catch(Exception ex){message="高度调整未完成。"+ex.Message;}
            finally{GeometryBusy(false);}
            if(size.IsLoaded&&message.Length!=0)Refresh(message);
        }
        void Returned(object? sender,EventArgs e){if(!taskbarGeometryBusy)Refresh();}
        void Changed(){if(taskbarGeometryBusy)Buttons();else Refresh();}
        submit=()=>_ = Apply();update=Buttons;
        var controls=Row(size,apply.Gap(left:8),reset.Gap(left:8));
        var card=Card(Stack(Docked(Stack(caption,measured.Gap(4)),controls),info.Gap(7)));
        card.Loaded+=(_,_)=>{Activated+=Returned;geometryChanged+=Changed;};
        card.Unloaded+=(_,_)=>{Activated-=Returned;geometryChanged-=Changed;};
        Refresh();
        Add(card);
    }
}
