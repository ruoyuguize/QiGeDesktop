// QiGe 0.5.9. Optional Windows 11 bottom taskbar layout extension.
// No input handling. Never reads a message payload belonging to another process.
#define UNICODE
#define _UNICODE
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <commctrl.h>
#include <stdint.h>

namespace {
constexpr wchar_t ownerKey[]=L"QiGe.059.Tray.Owner";
constexpr wchar_t targetKey[]=L"QiGe.059.Tray.Target";
constexpr wchar_t refreshKey[]=L"QiGe.059.Tray.Refresh";
constexpr wchar_t activeKey[]=L"QiGe.059.Tray.Active";
constexpr wchar_t countKey[]=L"QiGe.059.Tray.Adjusted";
constexpr wchar_t monitorKey[]=L"QiGe.059.Tray.Monitor";
constexpr wchar_t bridgeKey[]=L"QiGe.059.Tray.Bridge";
constexpr UINT_PTR id=0x51470509;
constexpr DWORD expiry=3200;

static bool bottomMove(const RECT& m,const RECT& r,LONG lift,const WINDOWPOS& p){
    const LONG w=r.right-r.left,h=r.bottom-r.top;
    if(lift<=0||lift>64||h<24||h>256||w<=h||lift*2>h||
       m.left!=r.left||m.right!=r.right||m.bottom-r.bottom!=lift||
       p.x!=r.left||p.y!=m.bottom-h||
       (p.flags&(SWP_NOMOVE|SWP_HIDEWINDOW|SWP_SHOWWINDOW|SWP_FRAMECHANGED)))return false;
    return (p.flags&SWP_NOSIZE)||(p.cx==w&&p.cy==h);
}
static DWORD value(HWND h, LPCWSTR k){return static_cast<DWORD>(reinterpret_cast<ULONG_PTR>(GetPropW(h,k)));}
static bool put(HWND h, LPCWSTR k,DWORD n){return SetPropW(h,k,reinterpret_cast<HANDLE>(static_cast<ULONG_PTR>(n)))!=0;}
static bool live(HWND bar,HWND ticket){
    if(!ticket||GetPropW(bar,ownerKey)!=ticket||GetPropW(ticket,ownerKey)!=bar)return false;
    return GetTickCount()-value(ticket,refreshKey)<expiry;
}
static HWND ticketFor(HWND bar){return static_cast<HWND>(GetPropW(bar,ownerKey));}
static DWORD shellThread(HWND bar){
    wchar_t cls[40]={};
    DWORD shell=0,owner=0;
    if(!GetClassNameW(bar,cls,40)||(lstrcmpW(cls,L"Shell_TrayWnd")&&lstrcmpW(cls,L"Shell_SecondaryTrayWnd")))return 0;
    GetWindowThreadProcessId(GetShellWindow(),&shell);
    DWORD thread=GetWindowThreadProcessId(bar,&owner);
    return shell&&owner==shell?thread:0;
}
static bool match(HWND bar,HWND ticket,WINDOWPOS& pos){
    if(pos.hwnd!=bar||!IsWindowVisible(bar)||IsIconic(bar))return false;
    const auto screen=MonitorFromWindow(bar,MONITOR_DEFAULTTONULL);
    MONITORINFO mi={};mi.cbSize=sizeof(mi);
    RECT r={},inner={};
    if(!screen||GetPropW(ticket,monitorKey)!=screen||!GetMonitorInfoW(screen,&mi)||
       !GetWindowRect(bar,&r)||!bottomMove(mi.rcMonitor,r,static_cast<LONG>(value(ticket,targetKey)),pos))return false;
    const auto bridge=static_cast<HWND>(GetPropW(ticket,bridgeKey));
    if(!bridge||GetParent(bridge)!=bar||!GetWindowRect(bridge,&inner)||!EqualRect(&inner,&r)||
       !live(bar,ticket))return false;
    // Retain all of Explorer's original flags, size, activation and z-order.
    pos.y=r.top;
    put(ticket,countKey,value(ticket,countKey)+1);
    return true;
}
static LRESULT CALLBACK TaskbarLayout(HWND bar,UINT msg,WPARAM wp,LPARAM lp,UINT_PTR key,DWORD_PTR context){
    const HWND ticket=reinterpret_cast<HWND>(context);
    if(msg==WM_NCDESTROY||((msg==WM_WINDOWPOSCHANGING||msg==WM_NULL)&&!live(bar,ticket))){
        RemoveWindowSubclass(bar,TaskbarLayout,key);
        if(GetPropW(ticket,activeKey)==bar)RemovePropW(ticket,activeKey);
        return DefSubclassProc(bar,msg,wp,lp);
    }
    const LRESULT result=DefSubclassProc(bar,msg,wp,lp);
    // Explorer itself can change a z-order-only request to a dock move.
    // Inspect the final proposal, before user32 commits it.
    if(msg==WM_WINDOWPOSCHANGING&&lp&&live(bar,ticket))
        match(bar,ticket,*reinterpret_cast<WINDOWPOS*>(lp));
    return result;
}
#ifndef QIGE_LAYOUT_TEST
// Windows delivers the layout notification on the owning UI thread. If it
// falls back to an external notification, leave the taskbar alone.
static void CALLBACK OnTrayLayout(HWINEVENTHOOK,DWORD event,HWND bar,LONG object,LONG child,DWORD thread,DWORD){
    if(event!=EVENT_OBJECT_LOCATIONCHANGE||object!=OBJID_WINDOW||child!=CHILDID_SELF||
       thread!=GetCurrentThreadId()||shellThread(bar)!=thread)return;
    const HWND ticket=ticketFor(bar);
    if(!live(bar,ticket)||GetPropW(ticket,activeKey)==bar)return;
    // comctl32 keeps no module reference. The callback must be addressable
    // even if QiGe terminates abruptly before the shell handles its next
    // position message. The small, inert image then lives until shell exit.
    HMODULE self=nullptr;
    if(!GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS|GET_MODULE_HANDLE_EX_FLAG_PIN,
        reinterpret_cast<LPCWSTR>(&TaskbarLayout),&self))return;
    if(SetWindowSubclass(bar,TaskbarLayout,id,reinterpret_cast<DWORD_PTR>(ticket))){
        if(!SetPropW(ticket,activeKey,bar)||!live(bar,ticket))RemoveWindowSubclass(bar,TaskbarLayout,id);
    }
}
#endif
}

#ifndef QIGE_LAYOUT_TEST
// The ticket is a message-only window owned by QiGe, not a desktop surface.
// Windows destroys it on thread exit. Only handles and scalar values cross
// the window-property boundary. No command messages or pointers are accepted.
extern "C" __declspec(dllexport) HWND QiGeBeginTrayLayout(HWND bar,int lift,HWINEVENTHOOK* subscription){
    DWORD pid=0;
    DWORD thread=shellThread(bar);
    if(!subscription||!thread||lift<=0||lift>64||live(bar,ticketFor(bar))||
       GetWindowThreadProcessId(bar,&pid)!=thread||!pid)return nullptr;
    HWND bridge=FindWindowExW(bar,nullptr,L"Windows.UI.Composition.DesktopWindowContentBridge",nullptr);
    auto screen=MonitorFromWindow(bar,MONITOR_DEFAULTTONULL);
    if(!bridge||!screen)return nullptr;
    HMODULE dll=nullptr;
    if(!GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS|GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
                           reinterpret_cast<LPCWSTR>(&OnTrayLayout),&dll))return nullptr;
    HWND ticket=CreateWindowExW(0,L"STATIC",L"QiGe.TrayLayout",0,0,0,0,0,HWND_MESSAGE,nullptr,GetModuleHandleW(nullptr),nullptr);
    if(!ticket)return nullptr;
    if(SetPropW(ticket,ownerKey,bar)&&SetPropW(ticket,bridgeKey,bridge)&&SetPropW(ticket,monitorKey,screen)&&
       put(ticket,targetKey,lift)&&put(ticket,refreshKey,GetTickCount())&&SetPropW(bar,ownerKey,ticket)){
        *subscription=SetWinEventHook(EVENT_OBJECT_LOCATIONCHANGE,EVENT_OBJECT_LOCATIONCHANGE,
             dll,OnTrayLayout,pid,thread,WINEVENT_INCONTEXT|WINEVENT_SKIPOWNPROCESS);
        if(*subscription)return ticket;
        if(ticketFor(bar)==ticket)RemovePropW(bar,ownerKey);
    }
    DestroyWindow(ticket);
    return nullptr;
}
extern "C" __declspec(dllexport) int QiGeTrayLayoutStatus(HWND bar,HWND ticket,int lift){
    if(!ticket||ticketFor(bar)!=ticket||GetPropW(ticket,ownerKey)!=bar||lift<=0||lift>64||
       GetWindowThreadProcessId(ticket,nullptr)!=GetCurrentThreadId()||
       !put(ticket,targetKey,lift)||!put(ticket,refreshKey,GetTickCount()))return -1;
    return GetPropW(ticket,activeKey)==bar?1:0;
}
extern "C" __declspec(dllexport) void QiGeEndTrayLayout(HWND bar,HWND ticket,HWINEVENTHOOK subscription){
    if(!ticket||GetWindowThreadProcessId(ticket,nullptr)!=GetCurrentThreadId())return;
    if(ticketFor(bar)==ticket){
        RemovePropW(bar,ownerKey);
        PostMessageW(bar,WM_NULL,0,0);
    }
    if(subscription)UnhookWinEvent(subscription);
    DestroyWindow(ticket);
}
#endif
