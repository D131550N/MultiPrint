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
// MultiPrint.Menu.exe does for the classic verb; MultiPrint.exe then runs outside the package (see StartProgram).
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
#include <shobjidl.h>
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

#ifndef PROC_THREAD_ATTRIBUTE_DESKTOP_APP_POLICY
#define PROC_THREAD_ATTRIBUTE_DESKTOP_APP_POLICY 0x00020012 // ProcThreadAttributeValue(18, FALSE, TRUE, FALSE)
#endif
#ifndef PROCESS_CREATION_DESKTOP_APP_BREAKAWAY_ENABLE_PROCESS_TREE
#define PROCESS_CREATION_DESKTOP_APP_BREAKAWAY_ENABLE_PROCESS_TREE 0x01
#endif

// An attribute list that takes the processes MultiPrint.exe starts out of the package of this command (see
// StartProgram), or null where Windows does not accept it. Freed with FreeBreakaway.
static LPPROC_THREAD_ATTRIBUTE_LIST NewBreakaway(DWORD* policy)
{
    SIZE_T size = 0;
    InitializeProcThreadAttributeList(nullptr, 1, 0, &size);
    if (size == 0)
        return nullptr;
    LPPROC_THREAD_ATTRIBUTE_LIST list = static_cast<LPPROC_THREAD_ATTRIBUTE_LIST>(HeapAlloc(GetProcessHeap(), 0, size));
    if (list == nullptr)
        return nullptr;
    if (!InitializeProcThreadAttributeList(list, 1, 0, &size))
    {
        HeapFree(GetProcessHeap(), 0, list);
        return nullptr;
    }
    *policy = PROCESS_CREATION_DESKTOP_APP_BREAKAWAY_ENABLE_PROCESS_TREE;
    if (!UpdateProcThreadAttribute(list, 0, PROC_THREAD_ATTRIBUTE_DESKTOP_APP_POLICY, policy, sizeof(*policy), nullptr, nullptr))
    {
        DeleteProcThreadAttributeList(list);
        HeapFree(GetProcessHeap(), 0, list);
        return nullptr;
    }
    return list;
}

static void FreeBreakaway(LPPROC_THREAD_ATTRIBUTE_LIST list)
{
    if (list == nullptr)
        return;
    DeleteProcThreadAttributeList(list);
    HeapFree(GetProcessHeap(), 0, list);
}

// MultiPrint.exe --lista "<list>", from its own folder.
//
// This DLL runs in the package of the menu, and Windows starts the processes of a packaged process in its package
// too: Remove-AppxPackage (the option turned off in Opções, an update) would then close MultiPrint along with it,
// in the middle of a print. PROCESS_CREATION_DESKTOP_APP_BREAKAWAY_ENABLE_PROCESS_TREE makes the processes that
// MultiPrint.exe starts leave the package; finding itself in the package, MultiPrint.exe starts itself again and
// leaves (Windows11Menu.StartOutsidePackage).
static bool StartProgram(const wchar_t* list)
{
    wchar_t folder[PathCapacity];
    wchar_t program[PathCapacity];
    if (!ProgramFolder(folder, PathCapacity) || !Copy(program, PathCapacity, folder) || !Append(program, PathCapacity, L"\\MultiPrint.exe"))
    {
        SetLastError(ERROR_FILENAME_EXCED_RANGE);
        return false;
    }

    wchar_t command[2 * PathCapacity + 32];
    const size_t capacity = sizeof(command) / sizeof(command[0]);
    if (!Copy(command, capacity, L"\"") || !Append(command, capacity, program) || !Append(command, capacity, L"\" --lista \"") ||
        !Append(command, capacity, list) || !Append(command, capacity, L"\""))
    {
        SetLastError(ERROR_FILENAME_EXCED_RANGE);
        return false;
    }

    STARTUPINFOEXW startup;
    ZeroMemory(&startup, sizeof(startup));
    startup.StartupInfo.cb = sizeof(startup);
    DWORD policy = 0;
    startup.lpAttributeList = NewBreakaway(&policy);
    if (startup.lpAttributeList == nullptr)
        LogError(L"sem a pol\u00edtica que tira do pacote os processos do MultiPrint.exe", GetLastError());
    PROCESS_INFORMATION process;
    ZeroMemory(&process, sizeof(process));
    DWORD flags = startup.lpAttributeList != nullptr ? EXTENDED_STARTUPINFO_PRESENT : 0;
    BOOL started = CreateProcessW(program, command, nullptr, nullptr, FALSE, flags, nullptr, folder, &startup.StartupInfo, &process);
    if (!started && startup.lpAttributeList != nullptr)
    {
        // Without the policy, MultiPrint still opens (in the package).
        LogError(L"CreateProcess com a pol\u00edtica de sa\u00edda do pacote", GetLastError());
        started = CreateProcessW(program, command, nullptr, nullptr, FALSE, 0, nullptr, folder, &startup.StartupInfo, &process);
    }
    DWORD error = GetLastError();
    FreeBreakaway(startup.lpAttributeList);
    if (!started)
    {
        SetLastError(error);
        return false;
    }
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
