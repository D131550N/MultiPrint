// MultiPrint.Shell.dll: "Imprimir com MultiPrint" in the first File Explorer menu of Windows 11 (the one shown
// before "Mostrar mais opções").
//
// Windows 11 puts there only commands of programs with package identity. MultiPrint registers a small identity
// package (installer/menu-windows-11/AppxManifest.xml) whose manifest names this DLL as the IExplorerCommand of
// the command; Explorer loads it in a COM surrogate (dllhost.exe) when the menu opens. The classic verb (Windows 7
// to 10, and "Mostrar mais opções" of Windows 11) stays as it is: see src/MultiPrint/Shell.
//
// GetState shows the command only where the classic verb is registered, so the Options dialog and --unregister
// rule both menus. Invoke writes the selected paths to a list in the temporary folder, one per line, and starts
// MultiPrint.exe --lista <file>, which shows them (in the window already open, if there is one), as
// MultiPrint.Menu.exe does for the classic verb. Explorer starts it, so that it runs outside the package (see
// StartProgram).
//
// Plain Win32 and COM, no C++ library. Built for x64 and ARM64 by build/build-menu-windows-11.ps1 (MSVC);
// also compiles with MinGW-w64.

#ifndef UNICODE
#define UNICODE
#endif
#ifndef _UNICODE
#define _UNICODE
#endif
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <objbase.h>
#include <oleauto.h>
#include <servprov.h>
#include <shobjidl.h>
#include <exdisp.h>
#include <shldisp.h>
#include <new>

// The class of the command. The same CLSID is in installer/menu-windows-11/AppxManifest.xml.
static const CLSID CLSID_MenuCommand = { 0xc59933d7, 0x912d, 0x47a3, { 0x85, 0x17, 0x35, 0xa3, 0xc0, 0xe5, 0x53, 0xb3 } };
static const IID IID_ExplorerCommand = { 0xa08ce4d0, 0xfa25, 0x44ab, { 0xb5, 0x7c, 0xc7, 0xb1, 0xc3, 0x23, 0xe0, 0xb9 } };

static const wchar_t FileTitle[] = L"Imprimir com MultiPrint";
static const wchar_t FolderTitle[] = L"Imprimir arquivos com MultiPrint";

// Name of the classic verb (ShellIntegration.VerbName): ProgID\shell\MultiPrint\DropTarget.
static const wchar_t ClassicVerb[] = L"\\shell\\MultiPrint\\DropTarget";

// Same prefix as ComServer.WriteList: MultiPrint deletes the list once it has read it.
static const wchar_t ListPrefix[] = L"MultiPrint-lista-";

// Enough to decide what the menu shows, and quick on a selection of thousands of files.
static const DWORD ItemsToExamine = 64;

static const DWORD PathCapacity = 2048;

static HMODULE g_module;
static LONG g_users; // live objects, references to the class factory and LockServer locks

// ------------------------------------------------------------------ strings

static size_t Length(const wchar_t* s)
{
    size_t n = 0;
    while (s[n] != L'\0')
        n++;
    return n;
}

// Appends text to buffer (capacity in characters, terminator included). False, buffer unchanged, when it does not fit.
static bool Append(wchar_t* buffer, size_t capacity, const wchar_t* text)
{
    size_t used = Length(buffer);
    size_t add = Length(text);
    if (used + add + 1 > capacity)
        return false;
    for (size_t i = 0; i <= add; i++)
        buffer[used + i] = text[i];
    return true;
}

static bool Copy(wchar_t* buffer, size_t capacity, const wchar_t* text)
{
    if (capacity == 0)
        return false;
    buffer[0] = L'\0';
    return Append(buffer, capacity, text);
}

static wchar_t* LastBackslash(wchar_t* s)
{
    wchar_t* last = nullptr;
    for (; *s != L'\0'; s++)
    {
        if (*s == L'\\')
            last = s;
    }
    return last;
}

static void AppendNumber(wchar_t* buffer, size_t capacity, unsigned long value, int digits)
{
    wchar_t text[16];
    int n = 0;
    do
    {
        text[n++] = static_cast<wchar_t>(L'0' + value % 10);
        value /= 10;
    } while (value != 0 && n < 15);
    while (n < digits && n < 15)
        text[n++] = L'0';
    wchar_t reversed[16];
    for (int i = 0; i < n; i++)
        reversed[i] = text[n - 1 - i];
    reversed[n] = L'\0';
    Append(buffer, capacity, reversed);
}

static void AppendHex(wchar_t* buffer, size_t capacity, unsigned long value)
{
    wchar_t text[11] = L"0x";
    for (int i = 0; i < 8; i++)
        text[2 + i] = L"0123456789ABCDEF"[(value >> (28 - 4 * i)) & 0xF];
    text[10] = L'\0';
    Append(buffer, capacity, text);
}

// For IExplorerCommand: the caller frees the copy with CoTaskMemFree.
static HRESULT Duplicate(const wchar_t* text, LPWSTR* copy)
{
    if (copy == nullptr)
        return E_POINTER;
    size_t bytes = (Length(text) + 1) * sizeof(wchar_t);
    *copy = static_cast<LPWSTR>(CoTaskMemAlloc(bytes));
    if (*copy == nullptr)
        return E_OUTOFMEMORY;
    CopyMemory(*copy, text, bytes);
    return S_OK;
}

// UTF-8 text that grows as needed.
class Utf8Text
{
public:
    Utf8Text() : _data(nullptr), _length(0), _capacity(0), _failed(false) { }
    ~Utf8Text()
    {
        if (_data != nullptr)
            HeapFree(GetProcessHeap(), 0, _data);
    }

    bool Append(const wchar_t* text)
    {
        int needed = WideCharToMultiByte(CP_UTF8, 0, text, -1, nullptr, 0, nullptr, nullptr);
        if (needed <= 0 || !Reserve(_length + static_cast<DWORD>(needed)))
        {
            _failed = true;
            return false;
        }
        int written = WideCharToMultiByte(CP_UTF8, 0, text, -1, _data + _length, static_cast<int>(_capacity - _length), nullptr, nullptr);
        if (written <= 0)
        {
            _failed = true;
            return false;
        }
        _length += static_cast<DWORD>(written) - 1; // without the terminator
        return true;
    }

    const char* Data() const { return _data; }
    DWORD Size() const { return _length; }
    bool Failed() const { return _failed; }

private:
    Utf8Text(const Utf8Text&);
    Utf8Text& operator=(const Utf8Text&);

    bool Reserve(DWORD size)
    {
        if (size <= _capacity)
            return true;
        DWORD capacity = _capacity < 4096 ? 4096 : _capacity;
        while (capacity < size)
        {
            if (capacity > 0x40000000)
                return false;
            capacity *= 2;
        }
        void* data = _data == nullptr ? HeapAlloc(GetProcessHeap(), 0, capacity) : HeapReAlloc(GetProcessHeap(), 0, _data, capacity);
        if (data == nullptr)
            return false;
        _data = static_cast<char*>(data);
        _capacity = capacity;
        return true;
    }

    char* _data;
    DWORD _length;
    DWORD _capacity;
    bool _failed;
};

// ------------------------------------------------------------------ MultiPrint

// Folder of MultiPrint.exe: this DLL is in <folder>\menu-windows-11\<architecture>\.
static bool ProgramFolder(wchar_t* folder, size_t capacity)
{
    DWORD length = GetModuleFileNameW(g_module, folder, static_cast<DWORD>(capacity));
    if (length == 0 || length >= capacity)
        return false;
    for (int level = 0; level < 3; level++) // the file, the architecture folder, menu-windows-11
    {
        wchar_t* slash = LastBackslash(folder);
        if (slash == nullptr)
            return false;
        *slash = L'\0';
    }
    return true;
}

static bool ProgramFile(wchar_t* program, size_t capacity)
{
    return ProgramFolder(program, capacity) && Append(program, capacity, L"\\MultiPrint.exe");
}

// The same log as MultiPrint (%LOCALAPPDATA%\MultiPrint\MultiPrint.log), so the menu shows up in it.
static void Log(const wchar_t* message)
{
    wchar_t path[PathCapacity];
    DWORD length = GetEnvironmentVariableW(L"LOCALAPPDATA", path, PathCapacity);
    if (length == 0 || length >= PathCapacity || !Append(path, PathCapacity, L"\\MultiPrint"))
        return;
    CreateDirectoryW(path, nullptr);
    if (!Append(path, PathCapacity, L"\\MultiPrint.log"))
        return;

    SYSTEMTIME now;
    GetLocalTime(&now);
    wchar_t line[1024] = L"";
    AppendNumber(line, 1024, now.wYear, 4);
    Append(line, 1024, L"-");
    AppendNumber(line, 1024, now.wMonth, 2);
    Append(line, 1024, L"-");
    AppendNumber(line, 1024, now.wDay, 2);
    Append(line, 1024, L" ");
    AppendNumber(line, 1024, now.wHour, 2);
    Append(line, 1024, L":");
    AppendNumber(line, 1024, now.wMinute, 2);
    Append(line, 1024, L":");
    AppendNumber(line, 1024, now.wSecond, 2);
    Append(line, 1024, L".");
    AppendNumber(line, 1024, now.wMilliseconds, 3);
    Append(line, 1024, L" [");
    AppendNumber(line, 1024, GetCurrentProcessId(), 1);
    Append(line, 1024, L"] INFO ");
    Append(line, 1024, message);
    Append(line, 1024, L"\r\n");

    Utf8Text text;
    if (!text.Append(line))
        return;
    HANDLE file = CreateFileW(path, FILE_APPEND_DATA, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, nullptr, OPEN_ALWAYS,
                              FILE_ATTRIBUTE_NORMAL, nullptr);
    if (file == INVALID_HANDLE_VALUE)
        return;
    DWORD written;
    WriteFile(file, text.Data(), text.Size(), &written, nullptr);
    CloseHandle(file);
}

static void LogError(const wchar_t* what, DWORD error)
{
    wchar_t message[512];
    Copy(message, 512, L"Menu do Windows 11: ");
    Append(message, 512, what);
    Append(message, 512, L" (erro ");
    AppendNumber(message, 512, error, 1);
    Append(message, 512, L")");
    Log(message);
}

// True when the classic verb is registered for this ProgID, by the user or for the computer (the two halves of
// HKEY_CLASSES_ROOT, read one by one: Wine's HKEY_CLASSES_ROOT leaves out the user's).
static bool ClassicVerbRegistered(const wchar_t* progId)
{
    wchar_t key[256];
    if (!Copy(key, 256, L"Software\\Classes\\") || !Append(key, 256, progId) || !Append(key, 256, ClassicVerb))
        return false;
    HKEY hives[] = { HKEY_CURRENT_USER, HKEY_LOCAL_MACHINE };
    for (HKEY hive : hives)
    {
        HKEY handle;
        if (RegOpenKeyExW(hive, key, 0, KEY_QUERY_VALUE, &handle) == ERROR_SUCCESS)
        {
            RegCloseKey(handle);
            return true;
        }
    }
    return false;
}

enum ItemKind
{
    NotPrintable,
    PrintableFile,
    PrintableFolder,
};

static ItemKind KindOf(IShellItem* item)
{
    SFGAOF attributes = 0;
    if (FAILED(item->GetAttributes(SFGAO_FILESYSTEM | SFGAO_FOLDER | SFGAO_STREAM, &attributes)) || (attributes & SFGAO_FILESYSTEM) == 0)
        return NotPrintable;
    if ((attributes & SFGAO_FOLDER) != 0 && (attributes & SFGAO_STREAM) == 0) // a folder, not a .zip
        return ClassicVerbRegistered(L"Directory") ? PrintableFolder : NotPrintable;

    PWSTR path = nullptr;
    if (FAILED(item->GetDisplayName(SIGDN_FILESYSPATH, &path)))
        return NotPrintable;
    ItemKind kind = NotPrintable;
    wchar_t* name = LastBackslash(path);
    name = name != nullptr ? name + 1 : path;
    wchar_t* dot = nullptr;
    for (wchar_t* c = name; *c != L'\0'; c++)
    {
        if (*c == L'.')
            dot = c;
    }
    wchar_t progId[96];
    if (dot != nullptr && dot[1] != L'\0' && Copy(progId, 96, L"SystemFileAssociations\\") && Append(progId, 96, dot) &&
        ClassicVerbRegistered(progId))
    {
        kind = PrintableFile;
    }
    CoTaskMemFree(path);
    return kind;
}

// Whether the command applies to the selection (some item MultiPrint prints) and whether it holds only folders.
static void Examine(IShellItemArray* items, bool* printable, bool* onlyFolders)
{
    *printable = false;
    *onlyFolders = false;
    DWORD count = 0;
    if (items == nullptr || FAILED(items->GetCount(&count)) || count == 0)
        return;
    *onlyFolders = true;
    for (DWORD i = 0; i < count && i < ItemsToExamine; i++)
    {
        IShellItem* item = nullptr;
        if (FAILED(items->GetItemAt(i, &item)) || item == nullptr)
            continue;
        ItemKind kind = KindOf(item);
        item->Release();
        if (kind != NotPrintable)
            *printable = true;
        if (kind != PrintableFolder)
            *onlyFolders = false;
    }
}

// The paths in a new file of the temporary folder: no command line holds thousands of them.
static bool WriteList(const Utf8Text& text, wchar_t* list, size_t capacity)
{
    wchar_t temp[MAX_PATH + 2];
    DWORD length = GetTempPathW(MAX_PATH + 2, temp);
    if (length == 0 || length > MAX_PATH + 1)
        return false;
    GUID guid;
    if (FAILED(CoCreateGuid(&guid)))
        return false;
    static const wchar_t Hex[] = L"0123456789abcdef";
    const BYTE* bytes = reinterpret_cast<const BYTE*>(&guid);
    wchar_t name[33];
    for (int i = 0; i < 16; i++)
    {
        name[2 * i] = Hex[bytes[i] >> 4];
        name[2 * i + 1] = Hex[bytes[i] & 15];
    }
    name[32] = L'\0';
    if (!Copy(list, capacity, temp) || !Append(list, capacity, ListPrefix) || !Append(list, capacity, name) ||
        !Append(list, capacity, L".txt"))
    {
        return false;
    }

    HANDLE file = CreateFileW(list, GENERIC_WRITE, 0, nullptr, CREATE_NEW, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (file == INVALID_HANDLE_VALUE)
        return false;
    DWORD written = 0;
    bool ok = WriteFile(file, text.Data(), text.Size(), &written, nullptr) && written == text.Size();
    DWORD error = GetLastError();
    CloseHandle(file);
    if (!ok)
    {
        DeleteFileW(list);
        SetLastError(error);
    }
    return ok;
}

// The shell automation of StartThroughExplorer (exdisp.h, shldisp.h, servprov.h, shlguid.h and shobjidl.h), here
// so that no import library has to provide it.
static const CLSID ShellWindowsClass = { 0x9ba05972, 0xf6a8, 0x11cf, { 0xa4, 0x42, 0x00, 0xa0, 0xc9, 0x0a, 0x8f, 0x39 } };
static const IID ShellWindowsIid = { 0x85cb6900, 0x4d95, 0x11cf, { 0x96, 0x0c, 0x00, 0x80, 0xc7, 0xf4, 0xee, 0x85 } };
static const IID ServiceProviderIid = { 0x6d5140c1, 0x7436, 0x11ce, { 0x80, 0x34, 0x00, 0xaa, 0x00, 0x60, 0x09, 0xfa } };
static const GUID TopLevelBrowserService = { 0x4c96be40, 0x915c, 0x11cf, { 0x99, 0xd3, 0x00, 0xaa, 0x00, 0x4a, 0xe8, 0x37 } };
static const IID ShellBrowserIid = { 0x000214e2, 0x0000, 0x0000, { 0xc0, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x46 } };
static const IID FolderViewDualIid = { 0xe7a1af80, 0x4d96, 0x11cf, { 0x96, 0x0c, 0x00, 0x80, 0xc7, 0xf4, 0xee, 0x85 } };
static const IID ShellDispatch2Iid = { 0xa4c6892c, 0x3ba9, 0x11d2, { 0x9d, 0xea, 0x00, 0xc0, 0x4f, 0xb1, 0x61, 0x62 } };
static const long DesktopFolder = 0; // CSIDL_DESKTOP

template <class T> static void Release(T*& object)
{
    if (object != nullptr)
    {
        object->Release();
        object = nullptr;
    }
}

// Asks Explorer to start the program, as it starts what is double-clicked: IShellDispatch2::ShellExecute of the
// desktop ("How can I launch an unelevated process from my elevated process?", The Old New Thing). The program is
// then a process of Explorer, outside the package of this command.
static HRESULT StartThroughExplorer(const wchar_t* program, const wchar_t* parameters, const wchar_t* folder)
{
    IShellWindows* windows = nullptr;
    IDispatch* desktop = nullptr;
    IServiceProvider* provider = nullptr;
    IShellBrowser* browser = nullptr;
    IShellView* view = nullptr;
    IDispatch* background = nullptr;
    IShellFolderViewDual* folderView = nullptr;
    IDispatch* application = nullptr;
    IShellDispatch2* shell = nullptr;

    HRESULT hr = CoCreateInstance(ShellWindowsClass, nullptr, CLSCTX_LOCAL_SERVER, ShellWindowsIid, reinterpret_cast<void**>(&windows));
    if (SUCCEEDED(hr))
    {
        VARIANT location;
        VariantInit(&location);
        location.vt = VT_I4;
        location.lVal = DesktopFolder;
        VARIANT root;
        VariantInit(&root);
        long window = 0;
        hr = windows->FindWindowSW(&location, &root, SWC_DESKTOP, &window, SWFO_NEEDDISPATCH, &desktop);
        if (hr == S_FALSE || (SUCCEEDED(hr) && desktop == nullptr))
            hr = HRESULT_FROM_WIN32(ERROR_NOT_FOUND); // no desktop of Explorer (another shell)
    }
    if (SUCCEEDED(hr))
        hr = desktop->QueryInterface(ServiceProviderIid, reinterpret_cast<void**>(&provider));
    if (SUCCEEDED(hr))
        hr = provider->QueryService(TopLevelBrowserService, ShellBrowserIid, reinterpret_cast<void**>(&browser));
    if (SUCCEEDED(hr))
        hr = browser->QueryActiveShellView(&view);
    if (SUCCEEDED(hr))
        hr = view->GetItemObject(SVGIO_BACKGROUND, IID_IDispatch, reinterpret_cast<void**>(&background));
    if (SUCCEEDED(hr))
        hr = background->QueryInterface(FolderViewDualIid, reinterpret_cast<void**>(&folderView));
    if (SUCCEEDED(hr))
        hr = folderView->get_Application(&application);
    if (SUCCEEDED(hr) && application == nullptr)
        hr = E_NOINTERFACE;
    if (SUCCEEDED(hr))
        hr = application->QueryInterface(ShellDispatch2Iid, reinterpret_cast<void**>(&shell));
    if (SUCCEEDED(hr))
    {
        BSTR file = SysAllocString(program);
        VARIANT arguments, directory, operation, show;
        VariantInit(&arguments);
        arguments.vt = VT_BSTR;
        arguments.bstrVal = SysAllocString(parameters);
        VariantInit(&directory);
        directory.vt = VT_BSTR;
        directory.bstrVal = SysAllocString(folder);
        VariantInit(&operation);
        operation.vt = VT_BSTR;
        operation.bstrVal = SysAllocString(L"open");
        VariantInit(&show);
        show.vt = VT_I4;
        show.lVal = SW_SHOWNORMAL;
        if (file == nullptr || arguments.bstrVal == nullptr || directory.bstrVal == nullptr || operation.bstrVal == nullptr)
            hr = E_OUTOFMEMORY;
        else
            hr = shell->ShellExecute(file, arguments, directory, operation, show);
        SysFreeString(file);
        VariantClear(&arguments);
        VariantClear(&directory);
        VariantClear(&operation);
    }

    Release(shell);
    Release(application);
    Release(folderView);
    Release(background);
    Release(view);
    Release(browser);
    Release(provider);
    Release(desktop);
    Release(windows);
    return hr;
}

// True when the program came from the internet (a Zone.Identifier stream, as in a portable version unpacked by
// Windows): Explorer would ask each time whether to run it.
static bool CameFromInternet(const wchar_t* program)
{
    wchar_t stream[PathCapacity];
    return Copy(stream, PathCapacity, program) && Append(stream, PathCapacity, L":Zone.Identifier") &&
           GetFileAttributesW(stream) != INVALID_FILE_ATTRIBUTES;
}

// MultiPrint.exe --lista "<list>", from its own folder.
//
// This DLL runs in the package of the menu, and the processes that a packaged process starts belong to the package
// too: Remove-AppxPackage (the option turned off in Opções, the package of a new version) would close MultiPrint
// along with it, in the middle of a print. So Explorer starts it, outside the package; started from here (another
// shell, a program from the internet), it works the same, only in the package.
static bool StartProgram(const wchar_t* list)
{
    wchar_t folder[PathCapacity];
    wchar_t program[PathCapacity];
    if (!ProgramFolder(folder, PathCapacity) || !Copy(program, PathCapacity, folder) || !Append(program, PathCapacity, L"\\MultiPrint.exe"))
    {
        SetLastError(ERROR_FILENAME_EXCED_RANGE);
        return false;
    }

    wchar_t parameters[PathCapacity + 16];
    const size_t parametersCapacity = sizeof(parameters) / sizeof(parameters[0]);
    wchar_t command[2 * PathCapacity + 32];
    const size_t capacity = sizeof(command) / sizeof(command[0]);
    if (!Copy(parameters, parametersCapacity, L"--lista \"") || !Append(parameters, parametersCapacity, list) ||
        !Append(parameters, parametersCapacity, L"\"") || !Copy(command, capacity, L"\"") || !Append(command, capacity, program) ||
        !Append(command, capacity, L"\" ") || !Append(command, capacity, parameters))
    {
        SetLastError(ERROR_FILENAME_EXCED_RANGE);
        return false;
    }

    if (CameFromInternet(program))
    {
        Log(L"Menu do Windows 11: o MultiPrint.exe veio da internet (Zone.Identifier); aberto direto, no pacote");
    }
    else
    {
        HRESULT hr = StartThroughExplorer(program, parameters, folder);
        if (SUCCEEDED(hr))
        {
            Log(L"Menu do Windows 11: MultiPrint aberto pelo Explorador, fora do pacote");
            return true;
        }
        wchar_t message[160];
        Copy(message, 160, L"Menu do Windows 11: o Explorador n\u00e3o abriu o MultiPrint (");
        AppendHex(message, 160, static_cast<unsigned long>(hr));
        Append(message, 160, L"); aberto direto, no pacote");
        Log(message);
    }

    STARTUPINFOW startup;
    ZeroMemory(&startup, sizeof(startup));
    startup.cb = sizeof(startup);
    PROCESS_INFORMATION process;
    ZeroMemory(&process, sizeof(process));
    if (!CreateProcessW(program, command, nullptr, nullptr, FALSE, 0, nullptr, folder, &startup, &process))
        return false;
    AllowSetForegroundWindow(process.dwProcessId);
    CloseHandle(process.hThread);
    CloseHandle(process.hProcess);
    return true;
}

static void ShowError()
{
    MessageBoxW(nullptr, L"N\u00e3o foi poss\u00edvel abrir o MultiPrint com os arquivos selecionados.", L"MultiPrint",
                MB_OK | MB_ICONERROR | MB_SETFOREGROUND);
}

// ------------------------------------------------------------------ COM

class MenuCommand : public IExplorerCommand
{
public:
    static HRESULT Create(REFIID iid, void** object)
    {
        void* memory = HeapAlloc(GetProcessHeap(), 0, sizeof(MenuCommand));
        if (memory == nullptr)
            return E_OUTOFMEMORY;
        MenuCommand* command = new (memory) MenuCommand();
        HRESULT hr = command->QueryInterface(iid, object);
        command->Release();
        return hr;
    }

    // IUnknown

    STDMETHODIMP QueryInterface(REFIID iid, void** object) override
    {
        if (object == nullptr)
            return E_POINTER;
        if (IsEqualIID(iid, IID_IUnknown) || IsEqualIID(iid, IID_ExplorerCommand))
        {
            *object = static_cast<IExplorerCommand*>(this);
            AddRef();
            return S_OK;
        }
        *object = nullptr;
        return E_NOINTERFACE;
    }

    STDMETHODIMP_(ULONG) AddRef() override
    {
        return static_cast<ULONG>(InterlockedIncrement(&_references));
    }

    STDMETHODIMP_(ULONG) Release() override
    {
        LONG references = InterlockedDecrement(&_references);
        if (references == 0)
        {
            this->~MenuCommand();
            HeapFree(GetProcessHeap(), 0, this);
        }
        return static_cast<ULONG>(references);
    }

    // IExplorerCommand

    STDMETHODIMP GetTitle(IShellItemArray* items, LPWSTR* name) override
    {
        bool printable, onlyFolders;
        Examine(items, &printable, &onlyFolders);
        return Duplicate(onlyFolders ? FolderTitle : FileTitle, name);
    }

    STDMETHODIMP GetIcon(IShellItemArray*, LPWSTR* icon) override
    {
        if (icon == nullptr)
            return E_POINTER;
        *icon = nullptr;
        wchar_t program[PathCapacity];
        if (!ProgramFile(program, PathCapacity) || !Append(program, PathCapacity, L",0"))
            return E_FAIL;
        return Duplicate(program, icon);
    }

    STDMETHODIMP GetToolTip(IShellItemArray*, LPWSTR* tip) override
    {
        if (tip != nullptr)
            *tip = nullptr;
        return E_NOTIMPL;
    }

    STDMETHODIMP GetCanonicalName(GUID* name) override
    {
        if (name == nullptr)
            return E_POINTER;
        *name = CLSID_MenuCommand;
        return S_OK;
    }

    STDMETHODIMP GetState(IShellItemArray* items, BOOL, EXPCMDSTATE* state) override
    {
        if (state == nullptr)
            return E_POINTER;
        bool printable, onlyFolders;
        Examine(items, &printable, &onlyFolders);
        wchar_t program[PathCapacity];
        bool installed = ProgramFile(program, PathCapacity) && GetFileAttributesW(program) != INVALID_FILE_ATTRIBUTES;
        *state = printable && installed ? ECS_ENABLED : ECS_HIDDEN;
        return S_OK;
    }

    STDMETHODIMP Invoke(IShellItemArray* items, IBindCtx*) override
    {
        if (items == nullptr)
            return E_INVALIDARG;
        AllowSetForegroundWindow(ASFW_ANY);

        Utf8Text text;
        DWORD count = 0, paths = 0;
        if (FAILED(items->GetCount(&count)))
            count = 0;
        for (DWORD i = 0; i < count; i++)
        {
            IShellItem* item = nullptr;
            if (FAILED(items->GetItemAt(i, &item)) || item == nullptr)
                continue;
            PWSTR path = nullptr;
            if (SUCCEEDED(item->GetDisplayName(SIGDN_FILESYSPATH, &path)))
            {
                if (text.Append(path) && text.Append(L"\r\n"))
                    paths++;
                CoTaskMemFree(path);
            }
            item->Release();
        }

        wchar_t message[128];
        Copy(message, 128, L"Menu do Windows 11: ");
        AppendNumber(message, 128, paths, 1);
        Append(message, 128, L" de ");
        AppendNumber(message, 128, count, 1);
        Append(message, 128, L" item(ns) com caminho");
        Log(message);
        if (paths == 0)
            return S_OK;
        if (text.Failed())
        {
            LogError(L"sem mem\u00f3ria para a lista", ERROR_NOT_ENOUGH_MEMORY);
            ShowError();
            return E_OUTOFMEMORY;
        }

        wchar_t list[PathCapacity];
        if (!WriteList(text, list, PathCapacity))
        {
            DWORD error = GetLastError();
            LogError(L"falha ao gravar a lista de arquivos", error);
            ShowError();
            return HRESULT_FROM_WIN32(error);
        }
        if (!StartProgram(list))
        {
            DWORD error = GetLastError();
            DeleteFileW(list);
            LogError(L"falha ao abrir o MultiPrint.exe", error);
            ShowError();
            return HRESULT_FROM_WIN32(error);
        }
        Log(L"Menu do Windows 11: MultiPrint aberto com a lista");
        return S_OK;
    }

    STDMETHODIMP GetFlags(EXPCMDFLAGS* flags) override
    {
        if (flags == nullptr)
            return E_POINTER;
        *flags = ECF_DEFAULT;
        return S_OK;
    }

    STDMETHODIMP EnumSubCommands(IEnumExplorerCommand** commands) override
    {
        if (commands != nullptr)
            *commands = nullptr;
        return E_NOTIMPL;
    }

private:
    MenuCommand() : _references(1) { InterlockedIncrement(&g_users); }
    ~MenuCommand() { InterlockedDecrement(&g_users); }

    LONG _references;
};

class ClassFactory : public IClassFactory
{
public:
    STDMETHODIMP QueryInterface(REFIID iid, void** object) override
    {
        if (object == nullptr)
            return E_POINTER;
        if (IsEqualIID(iid, IID_IUnknown) || IsEqualIID(iid, IID_IClassFactory))
        {
            *object = static_cast<IClassFactory*>(this);
            AddRef();
            return S_OK;
        }
        *object = nullptr;
        return E_NOINTERFACE;
    }

    // One static factory: its references only keep the DLL loaded.
    STDMETHODIMP_(ULONG) AddRef() override
    {
        InterlockedIncrement(&g_users);
        return 2;
    }

    STDMETHODIMP_(ULONG) Release() override
    {
        InterlockedDecrement(&g_users);
        return 1;
    }

    STDMETHODIMP CreateInstance(IUnknown* outer, REFIID iid, void** object) override
    {
        if (object == nullptr)
            return E_POINTER;
        *object = nullptr;
        if (outer != nullptr)
            return CLASS_E_NOAGGREGATION;
        return MenuCommand::Create(iid, object);
    }

    STDMETHODIMP LockServer(BOOL lock) override
    {
        if (lock)
            InterlockedIncrement(&g_users);
        else
            InterlockedDecrement(&g_users);
        return S_OK;
    }
};

static ClassFactory g_factory;

STDAPI DllGetClassObject(REFCLSID clsid, REFIID iid, LPVOID* object)
{
    if (object == nullptr)
        return E_POINTER;
    *object = nullptr;
    if (!IsEqualCLSID(clsid, CLSID_MenuCommand))
        return CLASS_E_CLASSNOTAVAILABLE;
    return g_factory.QueryInterface(iid, object);
}

STDAPI DllCanUnloadNow()
{
    return g_users == 0 ? S_OK : S_FALSE;
}

BOOL WINAPI DllMain(HINSTANCE instance, DWORD reason, LPVOID)
{
    if (reason == DLL_PROCESS_ATTACH)
    {
        g_module = instance;
        DisableThreadLibraryCalls(instance);
    }
    return TRUE;
}
