/* Minimal native local COM server for the drop target experiment (tools/tests/com-experimento.ps1).
 * Serves the test class of ComServerExperiment.cs from C, with no .NET in between:
 *   servidor.exe <mode> <log>     mode: sta | mta
 * Build: x86_64-w64-mingw32-gcc -O2 -municode -mwindows servidor.c -o servidor.exe -lole32 -luuid -lshell32
 */
#define COBJMACROS
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <ole2.h>
#include <shellapi.h>
#include <stdio.h>
#include <wchar.h>

static const CLSID CLSID_Test = { 0x6B1E6F0E, 0x5A47, 0x4C3B, { 0x9C, 0x1D, 0x2E, 0x1F, 0x4A, 0x9B, 0x7C, 0x10 } };
static WCHAR g_log[MAX_PATH];
static DWORD g_start;

static void Log(const WCHAR *format, ...)
{
    WCHAR line[1024];
    va_list args;
    int n = swprintf(line, 1024, L"+%.1fs [t%lu] ", (GetTickCount() - g_start) / 1000.0, GetCurrentThreadId());
    va_start(args, format);
    vswprintf(line + n, 1024 - n, format, args);
    va_end(args);
    FILE *f = _wfopen(g_log, L"a, ccs=UTF-8");
    if (f) { fwprintf(f, L"%ls\n", line); fclose(f); }
}

/* ---------------------------------------------------------------- drop target */
typedef struct { IDropTarget iface; LONG refs; } DropTarget;

static HRESULT STDMETHODCALLTYPE DT_QueryInterface(IDropTarget *self, REFIID riid, void **ppv)
{
    if (IsEqualIID(riid, &IID_IUnknown) || IsEqualIID(riid, &IID_IDropTarget)) {
        *ppv = self; IDropTarget_AddRef(self); return S_OK;
    }
    *ppv = NULL; return E_NOINTERFACE;
}
static ULONG STDMETHODCALLTYPE DT_AddRef(IDropTarget *self) { return InterlockedIncrement(&((DropTarget *)self)->refs); }
static ULONG STDMETHODCALLTYPE DT_Release(IDropTarget *self)
{
    LONG refs = InterlockedDecrement(&((DropTarget *)self)->refs);
    if (refs == 0) HeapFree(GetProcessHeap(), 0, self);
    return refs;
}
static HRESULT STDMETHODCALLTYPE DT_DragEnter(IDropTarget *self, IDataObject *data, DWORD keys, POINTL pt, DWORD *effect)
{
    Log(L"DragEnter efeito %lu", *effect); return S_OK;
}
static HRESULT STDMETHODCALLTYPE DT_DragOver(IDropTarget *self, DWORD keys, POINTL pt, DWORD *effect) { return S_OK; }
static HRESULT STDMETHODCALLTYPE DT_DragLeave(IDropTarget *self) { Log(L"DragLeave"); return S_OK; }
static HRESULT STDMETHODCALLTYPE DT_Drop(IDropTarget *self, IDataObject *data, DWORD keys, POINTL pt, DWORD *effect)
{
    FORMATETC format = { CF_HDROP, NULL, DVASPECT_CONTENT, -1, TYMED_HGLOBAL };
    STGMEDIUM medium;
    HRESULT hr = IDataObject_GetData(data, &format, &medium);
    if (SUCCEEDED(hr)) {
        UINT count = DragQueryFileW((HDROP)medium.hGlobal, 0xFFFFFFFF, NULL, 0);
        WCHAR first[MAX_PATH] = L"";
        if (count > 0) DragQueryFileW((HDROP)medium.hGlobal, 0, first, MAX_PATH);
        Log(L"Drop: %u arquivo(s), o primeiro: %ls", count, first);
        ReleaseStgMedium(&medium);
    } else {
        Log(L"Drop: GetData 0x%08lX", hr);
    }
    *effect = DROPEFFECT_NONE;
    return S_OK;
}
static IDropTargetVtbl DropTargetVtbl = { DT_QueryInterface, DT_AddRef, DT_Release, DT_DragEnter, DT_DragOver, DT_DragLeave, DT_Drop };

/* ---------------------------------------------------------------- class factory (static object) */
static HRESULT STDMETHODCALLTYPE CF_QueryInterface(IClassFactory *self, REFIID riid, void **ppv)
{
    if (IsEqualIID(riid, &IID_IUnknown) || IsEqualIID(riid, &IID_IClassFactory)) { *ppv = self; return S_OK; }
    *ppv = NULL; return E_NOINTERFACE;
}
static ULONG STDMETHODCALLTYPE CF_AddRef(IClassFactory *self) { return 2; }
static ULONG STDMETHODCALLTYPE CF_Release(IClassFactory *self) { return 1; }
static HRESULT STDMETHODCALLTYPE CF_CreateInstance(IClassFactory *self, IUnknown *outer, REFIID riid, void **ppv)
{
    Log(L"CreateInstance");
    if (outer) return CLASS_E_NOAGGREGATION;
    DropTarget *target = HeapAlloc(GetProcessHeap(), 0, sizeof(DropTarget));
    if (!target) return E_OUTOFMEMORY;
    target->iface.lpVtbl = &DropTargetVtbl;
    target->refs = 1;
    HRESULT hr = DT_QueryInterface(&target->iface, riid, ppv);
    DT_Release(&target->iface);
    return hr;
}
static HRESULT STDMETHODCALLTYPE CF_LockServer(IClassFactory *self, BOOL lock) { Log(L"LockServer %d", lock); return S_OK; }
static IClassFactoryVtbl FactoryVtbl = { CF_QueryInterface, CF_AddRef, CF_Release, CF_CreateInstance, CF_LockServer };
static IClassFactory Factory = { &FactoryVtbl };

static DWORD WINAPI MtaThread(LPVOID unused)
{
    DWORD cookie;
    HRESULT hr = CoInitializeEx(NULL, COINIT_MULTITHREADED);
    Log(L"CoInitializeEx(MTA) 0x%08lX", hr);
    hr = CoRegisterClassObject(&CLSID_Test, (IUnknown *)&Factory, CLSCTX_LOCAL_SERVER, REGCLS_MULTIPLEUSE, &cookie);
    Log(L"CoRegisterClassObject (MTA) 0x%08lX", hr);
    Sleep(INFINITE);
    return 0;
}

int WINAPI wWinMain(HINSTANCE instance, HINSTANCE previous, PWSTR commandLine, int show)
{
    int argc;
    WCHAR **argv = CommandLineToArgvW(GetCommandLineW(), &argc);
    g_start = GetTickCount();
    if (argc < 3) return 2;
    lstrcpynW(g_log, argv[2], MAX_PATH);
    Log(L"servidor nativo %ls: %ls", argv[1], GetCommandLineW());

    HRESULT hr = CoInitializeEx(NULL, COINIT_APARTMENTTHREADED);
    Log(L"CoInitializeEx(STA) 0x%08lX", hr);
    if (lstrcmpW(argv[1], L"mta") == 0) {
        CreateThread(NULL, 0, MtaThread, NULL, 0, NULL);
    } else {
        DWORD cookie;
        hr = CoRegisterClassObject(&CLSID_Test, (IUnknown *)&Factory, CLSCTX_LOCAL_SERVER, REGCLS_MULTIPLEUSE, &cookie);
        Log(L"CoRegisterClassObject (STA) 0x%08lX", hr);
    }

    HWND window = CreateWindowW(L"STATIC", L"Servidor COM nativo", WS_OVERLAPPEDWINDOW | WS_VISIBLE, 100, 100, 420, 160, NULL, NULL, instance, NULL);
    SetTimer(NULL, 0, 60000, NULL);
    MSG msg;
    while (GetMessageW(&msg, NULL, 0, 0) > 0) {
        if (msg.message == WM_TIMER && msg.hwnd == NULL) break;
        TranslateMessage(&msg);
        DispatchMessageW(&msg);
    }
    Log(L"fim");
    DestroyWindow(window);
    CoUninitialize();
    return 0;
}
