// QiGe desktop presentation, preview 0.5.16.
// The Shell list normally has no window region. The app may temporarily
// exclude grouped cells only while the desktop UI thread can undo it.
#define WIN32_LEAN_AND_MEAN
#define UNICODE
#define _UNICODE
#include <windows.h>

namespace {
constexpr auto request=L"QiGe.Virtual0516.Request";
constexpr auto ready=L"QiGe.Virtual0516.Ready";
constexpr auto visual=L"QiGe.Virtual0516.Region";
constexpr auto tick=L"QiGe.Virtual0516.Tick";
constexpr auto back=L"QiGe.Virtual0516.List";
constexpr auto pulse=L"QiGe.Virtual0516.Pulse";
bool cls(HWND w,LPCWSTR type){
    wchar_t name[48]{};
    return w&&GetClassNameW(w,name,48)&&lstrcmpW(name,type)==0;
}
DWORD desktopThread(HWND list){
    HWND view=GetParent(list),host=GetParent(view);
    if(!cls(list,L"SysListView32")||!cls(view,L"SHELLDLL_DefView")||
        (host!=GetShellWindow()&&!cls(host,L"WorkerW")))return 0;
    DWORD owner=0,shell=0;
    GetWindowThreadProcessId(GetShellWindow(),&shell);
    DWORD thread=GetWindowThreadProcessId(list,&owner);
    return shell&&shell==owner?thread:0;
}
DWORD stamp(HWND w,LPCWSTR key){
    return static_cast<DWORD>(reinterpret_cast<ULONG_PTR>(GetPropW(w,key)));
}
bool mark(HWND w,LPCWSTR key){
    return SetPropW(w,key,reinterpret_cast<HANDLE>(static_cast<ULONG_PTR>(GetTickCount()|1u)))!=FALSE;
}
bool live(HWND list,HWND ticket){
    return ticket&&GetPropW(list,request)==ticket&&GetPropW(ticket,back)==list&&
        (GetTickCount()|1u)-stamp(ticket,tick)<5000;
}
// State is only used by Explorer's desktop UI thread. No file access, input
// processing, shared pointers or commands in this callback.
HWND watched=nullptr,client=nullptr;
UINT_PTR timer=0;
void clearRegion(HWND list,HWND ticket){
    if(GetPropW(list,visual)==ticket&&desktopThread(list)){
        if(SetWindowRgn(list,nullptr,TRUE))RemovePropW(list,visual);
    }
}
void CALLBACK check(HWND,UINT,UINT_PTR key,DWORD){
    if(key!=timer||!timer)return;
    if(live(watched,client)&&GetPropW(watched,ready)==client){
        mark(client,pulse);
        return;
    }
    clearRegion(watched,client);
    if(GetPropW(watched,visual)==client&&IsWindow(watched))return;
    if(GetPropW(watched,ready)==client)RemovePropW(watched,ready);
    if(GetPropW(watched,request)==client)RemovePropW(watched,request);
    KillTimer(nullptr,timer);
    timer=0;watched=nullptr;client=nullptr;
}
HWND listFor(HWND host){
    auto view=FindWindowExW(host,nullptr,L"SHELLDLL_DefView",nullptr);
    return view?FindWindowExW(view,nullptr,L"SysListView32",nullptr):nullptr;
}
void CALLBACK onDesktopLayout(HWINEVENTHOOK,DWORD,HWND,LONG,LONG,DWORD thread,DWORD){
    if(thread!=GetCurrentThreadId()||timer)return;
    HWND list=listFor(GetShellWindow());
    for(HWND w=nullptr;!list&&(w=FindWindowExW(nullptr,w,L"WorkerW",nullptr));)list=listFor(w);
    if(!list||thread!=desktopThread(list))return;
    auto ticket=static_cast<HWND>(GetPropW(list,request));
    if(!live(list,ticket))return;
    // The OS may remove the notification subscription on client death, before
    // the last UI timer tick. Its callback must remain callable through cleanup.
    HMODULE image=nullptr;
    if(!GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS|GET_MODULE_HANDLE_EX_FLAG_PIN,
        reinterpret_cast<LPCWSTR>(&check),&image))return;
    timer=SetTimer(nullptr,0,40,check);
    if(!timer)return;
    watched=list;client=ticket;
    SetPropW(list,ready,ticket);
}
}

extern "C" __declspec(dllexport) HWINEVENTHOOK QiGeListen(HWND list,HWND ticket){
    DWORD thread=desktopThread(list),pid=0;
    if(!thread||!ticket||GetWindowThreadProcessId(ticket,nullptr)!=GetCurrentThreadId()||
       GetWindowThreadProcessId(list,&pid)!=thread||!pid||GetPropW(list,request))return nullptr;
    HMODULE module=nullptr;
    if(!GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS|GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
        reinterpret_cast<LPCWSTR>(&onDesktopLayout),&module))return nullptr;
    if(!SetPropW(ticket,back,list)||!mark(ticket,tick)||!SetPropW(list,request,ticket))return nullptr;
    auto link=SetWinEventHook(EVENT_OBJECT_CREATE,EVENT_OBJECT_LOCATIONCHANGE,module,
        onDesktopLayout,pid,thread,WINEVENT_INCONTEXT|WINEVENT_SKIPOWNPROCESS);
    if(!link)RemovePropW(list,request);
    return link;
}
extern "C" __declspec(dllexport) int QiGeDisplayReady(HWND list,HWND ticket){
    if(!ticket||!desktopThread(list)||!live(list,ticket)||!mark(ticket,tick))return -1;
    if(GetPropW(list,ready)!=ticket||!stamp(ticket,pulse))return 0;
    return (GetTickCount()|1u)-stamp(ticket,pulse)<550?1:0;
}
extern "C" __declspec(dllexport) int QiGeDisplayRegion(HWND list,HWND ticket,HRGN region){
    if(!ticket||GetWindowThreadProcessId(ticket,nullptr)!=GetCurrentThreadId())return 0;
    if(!region){clearRegion(list,ticket);return GetPropW(list,visual)!=ticket;}
    if(QiGeDisplayReady(list,ticket)!=1||!SetPropW(list,visual,ticket))return 0;
    return SetWindowRgn(list,region,TRUE)!=0;
}
extern "C" __declspec(dllexport) void QiGeStopDisplay(HWND list,HWND ticket,HWINEVENTHOOK link){
    if(!ticket||GetWindowThreadProcessId(ticket,nullptr)!=GetCurrentThreadId())return;
    if(link)UnhookWinEvent(link);
    clearRegion(list,ticket);
    if(GetPropW(list,request)==ticket)RemovePropW(list,request);
    if(GetPropW(ticket,back)==list)RemovePropW(ticket,back);
    RemovePropW(ticket,tick);RemovePropW(ticket,pulse);
}
