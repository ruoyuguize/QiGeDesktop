// Test only our own disposable tool window. Never touches the actual taskbar.
#define _WIN32_WINNT 0x0601
#include <initializer_list>
#define QIGE_LAYOUT_TEST
#include "../native/ttb/qige-tray-position.cpp"
#include <cstdio>
#define CHECK(test) do { if(!(test)){printf("FAIL at line %d: %s\n",__LINE__,#test);return 1;} ++n; }while(0)
int main(){
    int n=0;
    SetProcessDPIAware();
    for(LONG x:{-1920L,0L})for(LONG gap:{4L,12L,16L})for(LONG h:{32L,48L}){
        RECT m{x,0,x+1920,1080},r{x,1080-h-gap,x+1920,1080-gap};
        WINDOWPOS p{nullptr,nullptr,x,1080-h,1920,h,0};
        CHECK(bottomMove(m,r,gap,p));
        CHECK(!bottomMove(m,r,0,p));
        CHECK(!bottomMove(m,r,gap+1,p));
        p.y--;CHECK(!bottomMove(m,r,gap,p));p.y++;
        p.x++;CHECK(!bottomMove(m,r,gap,p));p.x--;
        p.cy++;CHECK(!bottomMove(m,r,gap,p));
        p.flags=SWP_NOSIZE;CHECK(bottomMove(m,r,gap,p));
        for(UINT flag:{SWP_NOMOVE,SWP_HIDEWINDOW,SWP_SHOWWINDOW,SWP_FRAMECHANGED}){
            p.flags=SWP_NOSIZE|flag;CHECK(!bottomMove(m,r,gap,p));
        }
    }
    const int w=GetSystemMetrics(SM_CXSCREEN),b=GetSystemMetrics(SM_CYSCREEN),gap=16;
    HWND h=CreateWindowExW(WS_EX_TOOLWINDOW|WS_EX_NOACTIVATE|WS_EX_LAYERED|WS_EX_TRANSPARENT,
         L"STATIC",L"QiGe layout verification",WS_POPUP,0,b-48-gap,w,48,nullptr,nullptr,nullptr,nullptr);
    CHECK(h&&SetLayeredWindowAttributes(h,0,0,LWA_ALPHA));
    ShowWindow(h,SW_SHOWNOACTIVATE);
    HWND bridge=CreateWindowExW(0,L"STATIC",nullptr,WS_CHILD|WS_VISIBLE,0,0,w,48,h,nullptr,nullptr,nullptr);
    HWND ticket=CreateWindowExW(0,L"STATIC",nullptr,0,0,0,0,0,HWND_MESSAGE,nullptr,nullptr,nullptr);
    CHECK(ticket&&bridge&&SetPropW(h,ownerKey,ticket)&&SetPropW(ticket,ownerKey,h)&&
          SetPropW(ticket,monitorKey,MonitorFromWindow(h,MONITOR_DEFAULTTONULL))&&SetPropW(ticket,bridgeKey,bridge));
    CHECK(put(ticket,targetKey,gap)&&put(ticket,refreshKey,GetTickCount())&&live(h,ticket));
    CHECK(SetWindowSubclass(h,TaskbarLayout,id,reinterpret_cast<DWORD_PTR>(ticket)));
    auto move=[&](int gap){
        RECT r={};
        return SetWindowPos(h,nullptr,0,b-48-gap,0,0,SWP_NOACTIVATE|SWP_NOZORDER|SWP_NOSIZE)
              &&GetWindowRect(h,&r)?b-r.bottom:-1;
    };
    for(int i=0;i<20;i++){CHECK(move(0)==gap);}
    CHECK(value(ticket,countKey)==20);
    CHECK(move(9)==9&&move(16)==16);
    CHECK(put(ticket,refreshKey,GetTickCount()-expiry-1));
    CHECK(move(0)==0);
    CHECK(put(ticket,refreshKey,GetTickCount())&&move(16)==16&&move(0)==0);
    CHECK(move(16)==16);
    CHECK(SetWindowSubclass(h,TaskbarLayout,id,reinterpret_cast<DWORD_PTR>(ticket)));
    DestroyWindow(ticket);
    CHECK(move(0)==0);
    CHECK(move(16)==16&&move(0)==0);
    RemovePropW(h,ownerKey);
    DestroyWindow(h);
    printf("PASS %d layout checks, including 20 native moves, lease expiry and owner exit\n",n);
    return 0;
}
