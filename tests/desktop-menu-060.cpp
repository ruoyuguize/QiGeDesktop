#define _WIN32_WINNT 0x0A00
#define NTDDI_VERSION 0x0A000000
#define _WIN32_IE 0x0900
#define _UNICODE
#include <windows.h>
#include <shlobj.h>
#include <shobjidl.h>
#include <exdisp.h>
#include <shlguid.h>
#include <wrl/client.h>
#include <cstdio>
#include <cwchar>
using Microsoft::WRL::ComPtr;

struct Action { const wchar_t *arg, *label; };
static const Action actions[] = {
    {L"--toggle-organize", L"栖格桌面 · 开启或退出整理"},
    {L"--clean", L"栖格桌面 · 纯净壁纸模式"}
};
struct Popup {
    HMENU handle = CreatePopupMenu();
    ~Popup() { if (handle) DestroyMenu(handle); }
};
struct Item {
    MENUITEMINFOW info{};
    wchar_t label[512]{};
    bool read(HMENU menu, UINT pos) {
        info.cbSize = sizeof info;
        info.fMask = MIIM_STRING | MIIM_ID | MIIM_SUBMENU | MIIM_STATE | MIIM_FTYPE;
        info.dwTypeData = label;
        info.cch = ARRAYSIZE(label);
        return GetMenuItemInfoW(menu, pos, TRUE, &info) != FALSE;
    }
    bool enabled() const {
        return !(info.fState & MFS_DISABLED) && !(info.fType & MFT_SEPARATOR);
    }
};
#define CHECK(call) do { HRESULT h = (call); if(h != S_OK) { \
    fprintf(stderr, #call " failed: 0x%08lx\n", (unsigned long)h); return 2; } } while(0)

static int probe(const Action *action) {
    ComPtr<IShellWindows> windows;
    CHECK(CoCreateInstance(CLSID_ShellWindows, nullptr, CLSCTX_ALL, IID_PPV_ARGS(&windows)));
    VARIANT loc{}, empty{};
    loc.vt = VT_I4;
    long wh = 0;
    ComPtr<IDispatch> desk;
    CHECK(windows->FindWindowSW(&loc, &empty, SWC_DESKTOP, &wh, SWFO_NEEDDISPATCH, &desk));
    ComPtr<IServiceProvider> service;
    CHECK(desk.As(&service));
    ComPtr<IShellBrowser> browser;
    CHECK(service->QueryService(SID_STopLevelBrowser, IID_PPV_ARGS(&browser)));
    ComPtr<IShellView> view;
    CHECK(browser->QueryActiveShellView(&view));
    HWND owner{};
    CHECK(view->GetWindow(&owner));
    ComPtr<IContextMenu> menu;
    CHECK(view->GetItemObject(SVGIO_BACKGROUND, IID_PPV_ARGS(&menu)));
    Popup popup;
    if (!popup.handle) return 2;
    const HRESULT hr = menu->QueryContextMenu(popup.handle, 0, 1, 0x7fff, CMF_NORMAL|CMF_SYNCCASCADEMENU);
    if (FAILED(hr)) { fprintf(stderr, "QueryContextMenu failed: 0x%08lx\n", (unsigned long)hr); return 2; }
    UINT target = 0;
    const int count=GetMenuItemCount(popup.handle);
    int matched=0;
    for (int i = 0; i < count; ++i) {
        Item item;
        if (!item.read(popup.handle, i)) return 2;
        if(wcscmp(item.label,actions[0].label)&&wcscmp(item.label,actions[1].label))continue;
        ++matched;
        char label[2048]{};
        WideCharToMultiByte(CP_UTF8, 0, item.label, -1, label, sizeof label, nullptr, nullptr);
        printf("  id=%u enabled=%d %s\n", item.info.wID, item.enabled(), label);
        if (!action || wcscmp(item.label, action->label)) continue;
        if (target || !item.enabled() || item.info.hSubMenu || !item.info.wID ||
            item.info.wID > 0x7fff || item.info.wID > HRESULT_CODE(hr)) {
            fprintf(stderr, "Unusable or duplicate command\n"); return 4;
        }
        target = item.info.wID;
    }
    if (matched!=2) return 3;
    if (!action) return 0;
    if (!target) { fprintf(stderr, "Exact command absent\n"); return 4; }
    CMINVOKECOMMANDINFO args{};
    args.cbSize = sizeof args;
    args.hwnd = owner;
    args.lpVerb = MAKEINTRESOURCEA(target - 1);
    args.nShow = SW_SHOWNORMAL;
    CHECK(menu->InvokeCommand(&args));
    printf("Invoked id=%u\n", target);
    return 0;
}

int wmain(int argc, wchar_t **argv) {
    const Action *action = nullptr;
    if (argc == 2) for (const auto &item : actions)
        if (!wcscmp(argv[1], item.arg)) action = &item;
    if (argc != 2 || (!action && wcscmp(argv[1], L"--list"))) {
        fprintf(stderr, "Usage: desktop-menu-060 --list|--toggle-organize|--clean\n"); return 1;
    }
    if (FAILED(CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED))) return 2;
    const int result = probe(action);
    CoUninitialize();
    return result;
}
