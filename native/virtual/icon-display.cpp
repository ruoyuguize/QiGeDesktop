// QiGe 0.6.5. Only the desktop's own view thread can edit this view.
// The optional display callback handles icon data, never input or file operations.
#define _WIN32_WINNT 0x0A00
#define NTDDI_VERSION 0x0A000000
#define _WIN32_IE 0x0900
#define UNICODE
#define _UNICODE
#include <windows.h>
#include <commctrl.h>
#include <shlobj.h>
#include <shobjidl.h>
#include <exdisp.h>
#include <shlguid.h>
#include <strsafe.h>
#include <vector>
#include <string>
#include <algorithm>
#include <memory>

namespace {
constexpr IID folderViewId={0x37A378C0,0xF82D,0x11CE,{0xAE,0x65,0x08,0,0x2B,0x2E,0x12,0x62}};
template<class T> struct Com {
    T* ptr=nullptr;
    ~Com(){if(ptr)ptr->Release();}
    T* operator->()const{return ptr;}
};
struct Desktop {
    Com<IShellView> view;
    Com<IFolderView> items;
    Com<IShellFolderView> edit;
    HRESULT open(HWND list){
        Com<IShellWindows> windows;
        Com<IDispatch> entry;
        Com<IServiceProvider> services;
        Com<IShellBrowser> browser;
        VARIANT loc{},root{};loc.vt=VT_I4;loc.lVal=0;
        long wh=0;HWND w=nullptr;
        if(CoCreateInstance(CLSID_ShellWindows,nullptr,CLSCTX_ALL,IID_PPV_ARGS(&windows.ptr))!=S_OK||
           windows->FindWindowSW(&loc,&root,SWC_DESKTOP,&wh,SWFO_NEEDDISPATCH,&entry.ptr)!=S_OK||!entry.ptr||
           entry->QueryInterface(IID_PPV_ARGS(&services.ptr))!=S_OK||
           services->QueryService(SID_STopLevelBrowser,IID_PPV_ARGS(&browser.ptr))!=S_OK||
           browser->QueryActiveShellView(&view.ptr)!=S_OK||!view.ptr||
           view->GetWindow(&w)!=S_OK||!w||w!=GetParent(list)||
           view->QueryInterface(IID_PPV_ARGS(&items.ptr))!=S_OK)return E_FAIL;
        return view->QueryInterface(folderViewId,(void**)&edit.ptr);
    }
};
constexpr auto request=L"QiGe.Virtual0517.Request";
constexpr auto ready=L"QiGe.Virtual0517.Ready";

constexpr auto tick=L"QiGe.Virtual0517.Tick";
constexpr auto back=L"QiGe.Virtual0517.List";
constexpr auto pulse=L"QiGe.Virtual0517.Pulse";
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

constexpr auto revision=L"QiGe.Virtual0517.Revision";
constexpr auto done=L"QiGe.Virtual0517.Applied";
constexpr auto removed=L"QiGe.Virtual0517.Count";
constexpr auto problem=L"QiGe.Virtual0517.Error";
constexpr auto hideArrows=L"QiGe.Virtual0517.HideArrows";
constexpr auto showDesktop=L"QiGe.Virtual0517.ShowDesktop";
void number(HWND w,LPCWSTR name,DWORD n){
    if(n)SetPropW(w,name,reinterpret_cast<HANDLE>(static_cast<ULONG_PTR>(n)));
    else RemovePropW(w,name);
}
struct Less {
    bool operator()(const std::wstring& a,const std::wstring& b)const{
        return CompareStringOrdinal(a.c_str(),-1,b.c_str(),-1,TRUE)==CSTR_LESS_THAN;
    }
};
using Paths=std::vector<std::wstring>;
bool same(const std::wstring& a,const std::wstring& b){
    return CompareStringOrdinal(a.c_str(),-1,b.c_str(),-1,TRUE)==CSTR_EQUAL;
}
// The client owns an immutable UTF-16 list. No PIDL, index, pointer, or
// command crosses the process boundary. Only names already enumerated by
// this desktop view can be matched.
bool readPaths(HWND ticket,DWORD version,Paths& paths){
    WCHAR name[96]{};
    if(FAILED(StringCchPrintfW(name,96,L"Local\\QiGe.Virtual0517.%u.%u",
            static_cast<UINT>(reinterpret_cast<ULONG_PTR>(ticket)),version)))return false;
    HANDLE map=OpenFileMappingW(FILE_MAP_READ,FALSE,name);
    if(!map)return false;
    const auto data=static_cast<const DWORD*>(MapViewOfFile(map,FILE_MAP_READ,0,0,0));
    CloseHandle(map);
    if(!data)return false;
    struct Unmap {const void* p;~Unmap(){UnmapViewOfFile(p);}} scope{data};
    MEMORY_BASIC_INFORMATION mem{};
    if(!VirtualQuery(data,&mem,sizeof mem))return false;
    const DWORD length=data[0];
    if(length>1048576||sizeof(DWORD)+length*sizeof(WCHAR)>mem.RegionSize)return false;
    std::wstring text(reinterpret_cast<const WCHAR*>(data+1),length);
    for(size_t i=0;i<text.size();){
        auto end=text.find(L'\0',i);
        if(end==std::wstring::npos||end==i||end-i>32768||paths.size()>=8192)return false;
        paths.emplace_back(text,i,end-i);
        i=end+1;
    }
    std::sort(paths.begin(),paths.end(),Less{});
    return stamp(ticket,revision)==version;
}
struct ShellFree {void operator()(void* p)const{CoTaskMemFree(p);}};
using Id=std::unique_ptr<ITEMIDLIST,ShellFree>;
struct Icon{
    Id id;
    POINT at;
    std::wstring path;
};
std::wstring getPath(PCUITEMID_CHILD id){
    PWSTR name=nullptr;
    bool fs=SHGetNameFromIDList(id,SIGDN_FILESYSPATH,&name)==S_OK&&name;
    if(!fs){
        CoTaskMemFree(name);name=nullptr;
        if(SHGetNameFromIDList(id,SIGDN_DESKTOPABSOLUTEPARSING,&name)!=S_OK||!name)return {};
    }
    std::unique_ptr<WCHAR,ShellFree> guard(name);
    if(!fs&&_wcsnicmp(name,L"shell:",6)==0)name+=6;
    return fs||wcsncmp(name,L"::{",3)==0?std::wstring(name):std::wstring{};
}
struct Session{
    Paths wanted;
    std::vector<Icon> held;
    DWORD version=0;
    int count=-1;
    DWORD sample=0;
};
// This state is accessed solely on the Explorer desktop thread.
HWND watched=nullptr,client=nullptr;
UINT_PTR timer=0;
Session* session=nullptr;
bool updating=false;
// Desktop is an owner-data list. The Shell supplies the overlay when the
// list requests its item data. Do not change the shared system image list.
HWND displayView=nullptr;
UINT linkMask=0;
constexpr UINT_PTR displayId=0x51476565;
LRESULT CALLBACK desktopDisplay(HWND view,UINT msg,WPARAM wp,LPARAM lp,UINT_PTR id,DWORD_PTR){
    if(msg==WM_NCDESTROY){
        RemoveWindowSubclass(view,desktopDisplay,id);
        if(view==displayView)displayView=nullptr;
    }
    auto header=msg==WM_NOTIFY?reinterpret_cast<NMHDR*>(lp):nullptr;
    const bool icon=header&&view==displayView&&watched&&header->hwndFrom==watched&&
        header->code==LVN_GETDISPINFOW;
    auto result=DefSubclassProc(view,msg,wp,lp);
    if(icon&&view==displayView&&linkMask){
        auto& item=reinterpret_cast<NMLVDISPINFOW*>(lp)->item;
        if((item.mask&LVIF_STATE)&&(item.state&LVIS_OVERLAYMASK)==linkMask)
            item.state&=~LVIS_OVERLAYMASK;
    }
    return result;
}
void setDesktopArrows(bool hide){
    if(hide==(displayView!=nullptr))return;
    if(hide){
        if(!desktopThread(watched))return;
        auto parent=GetParent(watched);
        const int link=SHGetIconOverlayIndexW(nullptr,IDO_SHGIOI_LINK);
        if(link<=0||link>15||!SetWindowSubclass(parent,desktopDisplay,displayId,0))return;
        linkMask=INDEXTOOVERLAYMASK(static_cast<UINT>(link));
        displayView=parent;
    }else{
        auto parent=displayView;displayView=nullptr;linkMask=0;
        if(parent)RemoveWindowSubclass(parent,desktopDisplay,displayId);
    }
    if(watched&&IsWindow(watched))InvalidateRect(watched,nullptr,FALSE);
}
void collapseStaleFocus(){
    DWORD hint=stamp(client,showDesktop);
    if(!hint)return;
    RemovePropW(client,showDesktop);
    if((GetTickCount()|1u)-hint>420||GetForegroundWindow()!=GetAncestor(watched,GA_ROOT)||
        GetFocus()!=watched||GetCapture()||ListView_GetEditControl(watched)||
        GetAsyncKeyState(VK_LBUTTON)<0||GetAsyncKeyState(VK_RBUTTON)<0||
        ListView_GetSelectedCount(watched)!=0)return;
    int index=ListView_GetNextItem(watched,-1,LVNI_FOCUSED);
    if(index<0)return;
    // Keep keyboard focus on Explorer. Clear only the unselected item's
    // stale focus bit, never the selection, anchor, coordinates or edit box.
    ListView_SetItemState(watched,index,0,LVIS_FOCUSED);
}
bool matches(const Paths& names,const std::wstring& name){
    return !name.empty()&&std::binary_search(names.begin(),names.end(),name,Less{});
}
int itemCount(HWND list){return static_cast<int>(SendMessageW(list,LVM_GETITEMCOUNT,0,0));}
bool readIcon(Desktop& d,int index,Icon& icon){
    PITEMID_CHILD pidl=nullptr;
    if(d.items->Item(index,&pidl)!=S_OK||!pidl)return false;
    icon.id.reset(pidl);
    if(d.items->GetItemPosition(pidl,&icon.at)!=S_OK)return false;
    icon.path=getPath(pidl);
    return true;
}
// On return, custom-sort desktops keep the old slot when it is still
// available. An occupied slot belongs to its current visible occupant.
bool restore(Desktop& d,Session& s,bool all){
    if(s.held.empty())return true;
    auto returning=[&](const Icon& icon){return all||!matches(s.wanted,icon.path);};
    if(std::none_of(s.held.begin(),s.held.end(),returning))return true;
    POINT spacing{};
    bool place=d.items->GetAutoArrange()==S_FALSE&&d.items->GetSpacing(&spacing)==S_OK&&
               spacing.x>0&&spacing.y>0;
    std::vector<POINT> reserved;
    Paths present;
    int count=0;
    if(d.items->ItemCount(SVGIO_ALLVIEW,&count)!=S_OK)return false;
    for(int i=0;i<count;i++){
        Icon icon{};
        if(!readIcon(d,i,icon))return false;
        reserved.push_back(icon.at);
        present.push_back(std::move(icon.path));
    }
    std::sort(present.begin(),present.end(),Less{});
    std::vector<PCUITEMID_CHILD> ids;
    std::vector<POINT> targets;
    // Keep the stored PIDLs alive until SelectAndPositionItems returns.
    ids.reserve(s.held.size());targets.reserve(s.held.size());
    for(auto& icon:s.held){
        if(!returning(icon)||matches(present,icon.path))continue;
        if(icon.path.compare(0,3,L"::{")!=0){
            DWORD flags=GetFileAttributesW(icon.path.c_str());
            if(flags==INVALID_FILE_ATTRIBUTES){
                DWORD error=GetLastError();
                if(error==ERROR_FILE_NOT_FOUND||error==ERROR_PATH_NOT_FOUND)continue;
                return false;
            }
        }
        UINT index=~0u;
        if(d.edit->AddObject(icon.id.get(),&index)!=S_OK||index==~0u)return false;
        if(place&&std::none_of(reserved.begin(),reserved.end(),[&](POINT p){
            return std::abs(p.x-icon.at.x)<spacing.x&&std::abs(p.y-icon.at.y)<spacing.y;
        })){
            ids.push_back(icon.id.get());targets.push_back(icon.at);
        }
    }
    if(!ids.empty())d.items->SelectAndPositionItems(static_cast<UINT>(ids.size()),ids.data(),
        targets.data(),SVSI_POSITIONITEM|SVSI_NOTAKEFOCUS);
    s.held.erase(std::remove_if(s.held.begin(),s.held.end(),returning),s.held.end());
    return true;
}

bool syncView(Session& s,DWORD version){
    if(s.version!=version){
        Paths next;
        if(!readPaths(client,version,next))return false;
        s.wanted.swap(next);s.version=version;
    }
    Desktop d;
    if(d.open(watched)!=S_OK||!restore(d,s,false))return false;
    int n=0;
    if(d.items->ItemCount(SVGIO_ALLVIEW,&n)!=S_OK)return false;
    for(int i=n-1;i>=0;i--){
        Icon icon{};
        if(!readIcon(d,i,icon)||!matches(s.wanted,icon.path))continue;
        if(!live(watched,client)||version!=stamp(client,revision))return false;
        auto it=std::find_if(s.held.begin(),s.held.end(),[&](const Icon& other){return same(icon.path,other.path);});
        bool fresh=it==s.held.end();
        if(fresh)s.held.push_back(std::move(icon));
        else it->id=std::move(icon.id); // F5 or Shell notification recreated an entry
        auto& entry=fresh?s.held.back():*it;
        UINT index=~0u;
        if(!entry.id||d.edit->RemoveObject(entry.id.get(),&index)!=S_OK||index==~0u){
            if(fresh)s.held.pop_back();
            return false;
        }
        --n;
    }
    s.count=n;
    s.sample=GetTickCount();
    return n==itemCount(watched);
}
void finish(){
    setDesktopArrows(false);
    if(session&&!session->held.empty()&&desktopThread(watched)){
        Desktop d;
        bool restored=false;
        try{restored=d.open(watched)==S_OK&&restore(d,*session,true);}catch(...){}
        if(!restored){
            // Refresh re-enumerates the physical desktop, including any
            // entries deleted/renamed while grouped. Never create files.
            if(d.view.ptr)d.view->Refresh();
            else SHChangeNotify(SHCNE_UPDATEDIR,SHCNF_IDLIST,nullptr,nullptr);
        }
    }
    delete session;session=nullptr;
    if(GetPropW(watched,ready)==client)RemovePropW(watched,ready);
    if(GetPropW(watched,request)==client)RemovePropW(watched,request);
    KillTimer(nullptr,timer);
    timer=0;watched=nullptr;client=nullptr;
}
void CALLBACK check(HWND,UINT,UINT_PTR key,DWORD){
    if(key!=timer||!timer||updating)return;
    updating=true; // Shell COM calls can pump messages on this thread.
    struct Guard {~Guard(){updating=false;}} guard;
    if(!live(watched,client)||GetPropW(watched,ready)!=client||!desktopThread(watched)){
        finish();return;
    }
    mark(client,pulse);
    setDesktopArrows(stamp(client,hideArrows)!=0);
    collapseStaleFocus();
    DWORD rev=stamp(client,revision);
    if(!rev)return;
    if(session&&session->version==rev&&session->count==itemCount(watched)&&
        GetTickCount()-session->sample<3000)return;
    bool ok=false;
    try{
        if(!session)session=new Session{};
        ok=syncView(*session,rev);
    }catch(...){}
    if(!ok){
        number(client,problem,1);
        finish();
        return;
    }
    number(client,removed,static_cast<DWORD>(session->held.size()));
    number(client,done,rev);
    mark(client,pulse);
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
       GetWindowThreadProcessId(list,&pid)!=thread||!pid)return nullptr;
    if(auto previous=static_cast<HWND>(GetPropW(list,request))){
        if(IsWindow(previous)||GetPropW(list,ready)==previous)return nullptr;
        RemovePropW(list,request);
    }
    HMODULE module=nullptr;
    if(!GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS|GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
        reinterpret_cast<LPCWSTR>(&onDesktopLayout),&module))return nullptr;
    RemovePropW(ticket,problem);RemovePropW(ticket,done);RemovePropW(ticket,removed);
    if(!SetPropW(ticket,back,list)||!mark(ticket,tick)||!SetPropW(list,request,ticket))return nullptr;
    auto link=SetWinEventHook(EVENT_OBJECT_CREATE,EVENT_OBJECT_LOCATIONCHANGE,module,
        onDesktopLayout,pid,thread,WINEVENT_INCONTEXT|WINEVENT_SKIPOWNPROCESS);
    if(!link)RemovePropW(list,request);
    return link;
}
extern "C" __declspec(dllexport) int QiGeDisplayReady(HWND list,HWND ticket){
    if(stamp(ticket,problem))return -2;
    if(!ticket||!desktopThread(list)||!live(list,ticket)||!mark(ticket,tick))return -1;
    if(GetPropW(list,ready)!=ticket||!stamp(ticket,pulse))return 0;
    return (GetTickCount()|1u)-stamp(ticket,pulse)<550?1:0;
}
extern "C" __declspec(dllexport) void QiGeStopDisplay(HWND list,HWND ticket,HWINEVENTHOOK link){
    if(!ticket||GetWindowThreadProcessId(ticket,nullptr)!=GetCurrentThreadId())return;
    if(link)UnhookWinEvent(link);

    if(GetPropW(list,request)==ticket&&GetPropW(list,ready)!=ticket)RemovePropW(list,request);
    if(GetPropW(ticket,back)==list)RemovePropW(ticket,back);
    RemovePropW(ticket,tick);RemovePropW(ticket,pulse);
}
