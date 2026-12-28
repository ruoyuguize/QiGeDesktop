// SPDX-License-Identifier: GPL-3.0-only
// QiGe Desktop 0.5.2, 2026-12-28. Integration adapter for the XAML arm of
// TranslucentTB 2026.4 TaskbarAttributeWorker::SetAttribute (Charles Milette
// and contributors). The build extracts that arm from the pinned upstream
// .cpp. No alternate Explorer loader or general-purpose window API is used.
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <unknwn.h>
#include <cstdint>
#include "ExplorerTAP/api.hpp"
#include "ExplorerTAP/TaskbarBrush.idl"

// COM implementations are supplied by a separate DLL and use the Windows
// ABI. Keep their interface types externally visible to the compiler.
#include "service-contract.inc"

namespace {
struct ColorValue {
    BYTE R,G,B,A;
    UINT ToABGR() const noexcept {
        return UINT(R)|(UINT(G)<<8)|(UINT(B)<<16)|(UINT(A)<<24);
    }
};
struct TaskbarAppearance { int Accent; ColorValue Color; float BlurRadius; };
struct Entry { struct { struct { HWND TaskbarWindow; } Taskbar; } second; };
enum { ACCENT_NORMAL=0, ACCENT_ENABLE_GRADIENT=1, ACCENT_ENABLE_BLURBEHIND=3,
       ACCENT_ENABLE_ACRYLICBLURBEHIND=4 };

// The official service proxy is held by one STA, for one shell instance.
ITaskbarAppearanceService* m_TaskbarService=nullptr;
HWND mainBar=nullptr;
DWORD ownerThread=0;
bool IsTray(HWND bar,bool primary=false) noexcept {
    if(!bar||!IsWindow(bar))return false;
    wchar_t name[64]={};
    DWORD shellPid=0,pid=0;
    GetWindowThreadProcessId(GetShellWindow(),&shellPid);
    GetWindowThreadProcessId(bar,&pid);
    if(!shellPid||pid!=shellPid||!GetClassNameW(bar,name,64))return false;
    return !lstrcmpW(name,L"Shell_TrayWnd")||
        (!primary&&!lstrcmpW(name,L"Shell_SecondaryTrayWnd"));
}
HRESULT Paint(Entry* taskbar,TaskbarAppearance config) noexcept {
    HRESULT status=E_UNEXPECTED;
    // Keep the real HRESULT instead of logging through the upstream GUI.
#define HresultVerify(expression, level, text) status=(expression)
#include "taskbar-xaml.inc"
#undef HresultVerify
    return status;
}
}

extern "C" __declspec(dllexport) HRESULT WINAPI QiGeOpenTaskbar() noexcept {
    if(m_TaskbarService)return HRESULT_FROM_WIN32(ERROR_ALREADY_INITIALIZED);
    HWND tray=FindWindowW(L"Shell_TrayWnd",nullptr);
    if(!IsTray(tray,true))return HRESULT_FROM_WIN32(ERROR_NOT_FOUND);
    ITaskbarAppearanceService* service=nullptr;
    HRESULT result=InjectExplorerTAP(tray,ServiceIID,reinterpret_cast<void**>(&service));
    if(FAILED(result)||!service)return FAILED(result)?result:E_NOINTERFACE;
    IVersionedApi* versioned=nullptr;
    result=service->QueryInterface(VersionIID,reinterpret_cast<void**>(&versioned));
    if(SUCCEEDED(result)&&versioned){
        DWORD ver=0;
        result=versioned->GetVersion(&ver);
        versioned->Release();
        if(SUCCEEDED(result)&&ver!=4)result=HRESULT_FROM_WIN32(ERROR_REVISION_MISMATCH);
    }else result=E_NOINTERFACE;
    if(SUCCEEDED(result))
        result=service->RestoreAllTaskbarsToDefaultWhenProcessDies(GetCurrentProcessId());
    if(FAILED(result)){service->Release();return result;}
    mainBar=tray;ownerThread=GetCurrentThreadId();m_TaskbarService=service;
    return S_OK;
}

extern "C" __declspec(dllexport) HRESULT WINAPI QiGeTaskbarStyle(HWND bar,int mode,UINT abgr,float blur,BOOL border) noexcept {
    if(!m_TaskbarService||ownerThread!=GetCurrentThreadId())return CO_E_NOTINITIALIZED;
    if(mainBar!=FindWindowW(L"Shell_TrayWnd",nullptr)||!IsTray(bar))return HRESULT_FROM_WIN32(ERROR_INVALID_WINDOW_HANDLE);
    if(mode<0||mode>4||!(blur>=0&&blur<=50))return E_INVALIDARG;
    TaskbarAppearance style{mode,{BYTE(abgr),BYTE(abgr>>8),BYTE(abgr>>16),BYTE(abgr>>24)},blur};
    Entry item{};item.second.Taskbar.TaskbarWindow=bar;
    HRESULT status=Paint(&item,style);
    if(FAILED(status))return status;
    return m_TaskbarService->SetTaskbarBorderVisibility(bar,border);
}

extern "C" __declspec(dllexport) HRESULT WINAPI QiGeCloseTaskbar() noexcept {
    if(!m_TaskbarService)return S_FALSE;
    if(ownerThread!=GetCurrentThreadId())return RPC_E_WRONG_THREAD;
    auto previous=m_TaskbarService;
    m_TaskbarService=nullptr;ownerThread=0;mainBar=nullptr;
    HRESULT result=previous->RestoreAllTaskbarsToDefault();
    previous->Release();
    return result;
}
