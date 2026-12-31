using System.Windows.Automation;
using Element=System.Windows.Automation.AutomationElement;
namespace QiGe;

// Called on the controller's MTA worker. No element, tray handle or result
// survives a read: Explorer recreates the button tree on shell/display changes.
internal static class TaskbarIcons {
    static readonly PropertyCondition Frame=new(Element.AutomationIdProperty,"TaskbarFrame");
    static readonly PropertyCondition TrayIcons=new(Element.AutomationIdProperty,"SystemTrayIcon");
    static readonly OrCondition Buttons=new(
        new PropertyCondition(Element.ClassNameProperty,"Taskbar.TaskListButtonAutomationPeer"),
        new PropertyCondition(Element.AutomationIdProperty,"StartButton"),
        new PropertyCondition(Element.AutomationIdProperty,"SearchButton"),
        new PropertyCondition(Element.AutomationIdProperty,"SearchBox"),
        new PropertyCondition(Element.AutomationIdProperty,"TaskViewButton"),
        new PropertyCondition(Element.AutomationIdProperty,"TaskbarOverflowButton"));

    internal static Native.RectI? Measure(nint tray,Native.RectI bar,bool notificationArea=false){
        if(tray==0||bar.W<=0||bar.H<=0||!TaskbarSession.Valid(tray,out var owner))return null;
        // Windows 11 can detach a secondary taskbar's UIA descendants from
        // the tray and the composition bridge after a Start menu transition.
        // Its own input site still exposes the live buttons. Resolve it anew
        // on every read, and never subscribe to, alter or forward input.
        var bridge=Native.FindWindowEx(tray,0,"Windows.UI.Composition.DesktopWindowContentBridge",null);
        var input=bridge==0?0:Native.FindWindowEx(bridge,0,"Windows.UI.Input.InputSite.WindowClass",null);
        if(input!=0&&Native.GetAncestor(input,2)==tray){
            Native.GetWindowThreadProcessId(input,out var pid);
            if(pid==owner&&Read(input,bar,notificationArea) is {} direct)return direct;
        }
        return Read(tray,bar,notificationArea);
    }
    static Native.RectI? Read(nint host,Native.RectI bar,bool notificationArea){
        try{
            var root=Element.FromHandle(host);
            var frame=notificationArea?null:root.FindFirst(TreeScope.Descendants,Frame);
            // Fetch only the two properties used below, in one provider call.
            // Notification controls are a separate group from pinned app buttons.
            var request=new CacheRequest{AutomationElementMode=AutomationElementMode.None};
            request.Add(Element.BoundingRectangleProperty);
            request.Add(Element.IsOffscreenProperty);
            AutomationElementCollection items;
            using(request.Activate()){
                // Current Windows 11 exposes the buttons as immediate children.
                // Avoid walking each tray icon's subtree on every refresh.
                items=notificationArea?root.FindAll(TreeScope.Descendants,TrayIcons):
                    frame?.FindAll(TreeScope.Children,Buttons)??root.FindAll(TreeScope.Descendants,Buttons);
                if(frame!=null&&items.Count==0)items=frame.FindAll(TreeScope.Descendants,Buttons);
            }

            bool horizontal=bar.W>=bar.H;
            Rect group=Rect.Empty;
            foreach(Element element in items){
                var button=element.Cached;
                var r=button.BoundingRectangle;
                if(button.IsOffscreen||r.IsEmpty||r.Width<=0||r.Height<=0||
                   r.Left>=bar.R||r.Right<=bar.L||r.Top>=bar.B||r.Bottom<=bar.T||
                   r.Width>bar.W*(horizontal?1:2)||r.Height>bar.H*(horizontal?2:1))continue;
                group.Union(r);
            }
            if(group.IsEmpty)return null;
            // The minor axis is the real button hit box, not the glyph size.
            // Preserve its center even when a raised button extends past the
            // tray edge. The renderer clips both lines to the taskbar itself.
            var bounds=new Native.RectI{
                L=(int)Math.Floor(group.Left),T=(int)Math.Floor(group.Top),
                R=(int)Math.Ceiling(group.Right),B=(int)Math.Ceiling(group.Bottom)};
            if(horizontal){bounds.L=Math.Max(bounds.L,bar.L);bounds.R=Math.Min(bounds.R,bar.R);}
            else{bounds.T=Math.Max(bounds.T,bar.T);bounds.B=Math.Min(bounds.B,bar.B);}
            return bounds;
        }catch(Exception ex)when(ex is ElementNotAvailableException or InvalidOperationException or
            COMException or ArgumentException or System.ComponentModel.Win32Exception or NotSupportedException){
            // A temporarily unavailable provider should never create a full-width line.
            return null;
        }
    }
}
