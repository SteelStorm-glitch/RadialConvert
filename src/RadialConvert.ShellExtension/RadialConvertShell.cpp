#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <shobjidl_core.h>
#include <shlwapi.h>
#include <strsafe.h>
#include <string>
#include <vector>
#include <atomic>

#pragma comment(lib, "shlwapi.lib")
#pragma comment(lib, "ole32.lib")
#pragma comment(lib, "user32.lib")

// {B7E4A1D2-9C3F-4E5A-8B1D-6F2E9A4C3D10}
static const CLSID CLSID_RadialConvertCommand =
{ 0xb7e4a1d2, 0x9c3f, 0x4e5a, { 0x8b, 0x1d, 0x6f, 0x2e, 0x9a, 0x4c, 0x3d, 0x10 } };

static HMODULE g_hModule = nullptr;
static std::atomic<long> g_refCount{ 0 };

static std::wstring GetModuleDirectory()
{
    wchar_t path[MAX_PATH]{};
    DWORD len = GetModuleFileNameW(g_hModule, path, MAX_PATH);
    if (len == 0 || len >= MAX_PATH)
        return L"";
    PathRemoveFileSpecW(path);
    return std::wstring(path);
}

static std::string WideToUtf8(const std::wstring& w)
{
    if (w.empty()) return "";
    int sizeNeeded = WideCharToMultiByte(CP_UTF8, 0, w.c_str(), static_cast<int>(w.size()), nullptr, 0, nullptr, nullptr);
    if (sizeNeeded <= 0) return "";
    std::string out(sizeNeeded, '\0');
    WideCharToMultiByte(CP_UTF8, 0, w.c_str(), static_cast<int>(w.size()), &out[0], sizeNeeded, nullptr, nullptr);
    return out;
}

static std::string EscapeJsonString(const std::string& input)
{
    std::string out;
    out.reserve(input.size() + 16);
    for (unsigned char c : input)
    {
        switch (c)
        {
        case '\"': out += "\\\""; break;
        case '\\': out += "\\\\"; break;
        case '\b': out += "\\b"; break;
        case '\f': out += "\\f"; break;
        case '\n': out += "\\n"; break;
        case '\r': out += "\\r"; break;
        case '\t': out += "\\t"; break;
        default:
            if (c < 0x20)
            {
                char buf[8];
                StringCchPrintfA(buf, _countof(buf), "\\u%04x", c);
                out += buf;
            }
            else
            {
                out.push_back(static_cast<char>(c));
            }
            break;
        }
    }
    return out;
}

static bool SendToOverlayPipe(int cursorX, int cursorY, const std::vector<std::wstring>& files)
{
    std::string json = "{\"cursorX\":" + std::to_string(cursorX) +
                       ",\"cursorY\":" + std::to_string(cursorY) +
                       ",\"files\":[";
    for (size_t i = 0; i < files.size(); ++i)
    {
        if (i > 0) json += ",";
        json += "\"" + EscapeJsonString(WideToUtf8(files[i])) + "\"";
    }
    json += "]}\n";

    const wchar_t* pipeName = L"\\\\.\\pipe\\RadialConvert_IPC_v1";
    HANDLE hPipe = CreateFileW(pipeName, GENERIC_WRITE, 0, nullptr, OPEN_EXISTING, 0, nullptr);

    if (hPipe == INVALID_HANDLE_VALUE)
    {
        std::wstring overlayExe = GetModuleDirectory() + L"\\RadialConvert.Overlay.exe";
        std::wstring cmdLine = L"\"" + overlayExe + L"\" --tray";

        STARTUPINFOW si{};
        si.cb = sizeof(si);
        PROCESS_INFORMATION pi{};
        std::vector<wchar_t> cmdBuf(cmdLine.begin(), cmdLine.end());
        cmdBuf.push_back(L'\0');

        if (CreateProcessW(overlayExe.c_str(), cmdBuf.data(), nullptr, nullptr, FALSE, 0, nullptr, nullptr, &si, &pi))
        {
            CloseHandle(pi.hThread);
            CloseHandle(pi.hProcess);

            for (int attempt = 0; attempt < 60; ++attempt)
            {
                Sleep(50);
                hPipe = CreateFileW(pipeName, GENERIC_WRITE, 0, nullptr, OPEN_EXISTING, 0, nullptr);
                if (hPipe != INVALID_HANDLE_VALUE)
                    break;
            }
        }
    }

    if (hPipe == INVALID_HANDLE_VALUE)
        return false;

    DWORD written = 0;
    BOOL ok = WriteFile(hPipe, json.data(), static_cast<DWORD>(json.size()), &written, nullptr);
    FlushFileBuffers(hPipe);
    CloseHandle(hPipe);
    return ok == TRUE;
}

class RadialConvertCommand final : public IExplorerCommand
{
public:
    RadialConvertCommand() { g_refCount.fetch_add(1, std::memory_order_relaxed); }
    ~RadialConvertCommand() { g_refCount.fetch_sub(1, std::memory_order_relaxed); }

    // IUnknown
    IFACEMETHODIMP QueryInterface(REFIID riid, void** ppv) override
    {
        if (!ppv) return E_POINTER;
        if (riid == IID_IUnknown || riid == IID_IExplorerCommand)
        {
            *ppv = static_cast<IExplorerCommand*>(this);
            AddRef();
            return S_OK;
        }
        *ppv = nullptr;
        return E_NOINTERFACE;
    }

    IFACEMETHODIMP_(ULONG) AddRef() override
    {
        return static_cast<ULONG>(m_refCount.fetch_add(1, std::memory_order_relaxed) + 1);
    }

    IFACEMETHODIMP_(ULONG) Release() override
    {
        ULONG count = static_cast<ULONG>(m_refCount.fetch_sub(1, std::memory_order_acq_rel) - 1);
        if (count == 0)
            delete this;
        return count;
    }

    // IExplorerCommand
    IFACEMETHODIMP GetTitle(IShellItemArray* /*psiItemArray*/, LPWSTR* ppszName) override
    {
        return SHStrDupW(L"Конвертировать...", ppszName);
    }

    IFACEMETHODIMP GetIcon(IShellItemArray* /*psiItemArray*/, LPWSTR* ppszIcon) override
    {
        std::wstring iconPath = GetModuleDirectory() + L"\\RadialConvert.Overlay.exe,0";
        return SHStrDupW(iconPath.c_str(), ppszIcon);
    }

    IFACEMETHODIMP GetToolTip(IShellItemArray* /*psiItemArray*/, LPWSTR* ppszInfotip) override
    {
        return SHStrDupW(L"Открыть круговое меню конвертации RadialConvert", ppszInfotip);
    }

    IFACEMETHODIMP GetCanonicalName(GUID* pguidCommandName) override
    {
        if (!pguidCommandName) return E_POINTER;
        *pguidCommandName = CLSID_RadialConvertCommand;
        return S_OK;
    }

    IFACEMETHODIMP GetState(IShellItemArray* psiItemArray, BOOL /*fOkToBeSlow*/, EXPCMDSTATE* pCmdState) override
    {
        if (!pCmdState) return E_POINTER;
        DWORD count = 0;
        if (psiItemArray && SUCCEEDED(psiItemArray->GetCount(&count)) && count > 0)
            *pCmdState = ECS_ENABLED;
        else
            *pCmdState = ECS_HIDDEN;
        return S_OK;
    }

    IFACEMETHODIMP Invoke(IShellItemArray* psiItemArray, IBindCtx* /*pbc*/) override
    {
        POINT pt{};
        if (!GetPhysicalCursorPos(&pt))
        {
            GetCursorPos(&pt);
        }

        std::vector<std::wstring> files;
        if (psiItemArray)
        {
            DWORD count = 0;
            if (SUCCEEDED(psiItemArray->GetCount(&count)))
            {
                for (DWORD i = 0; i < count; ++i)
                {
                    IShellItem* item = nullptr;
                    if (SUCCEEDED(psiItemArray->GetItemAt(i, &item)) && item)
                    {
                        PWSTR filePath = nullptr;
                        if (SUCCEEDED(item->GetDisplayName(SIGDN_FILESYSPATH, &filePath)) && filePath)
                        {
                            files.emplace_back(filePath);
                            CoTaskMemFree(filePath);
                        }
                        item->Release();
                    }
                }
            }
        }

        if (!files.empty())
        {
            SendToOverlayPipe(pt.x, pt.y, files);
        }

        return S_OK;
    }

    IFACEMETHODIMP GetFlags(EXPCMDFLAGS* pFlags) override
    {
        if (!pFlags) return E_POINTER;
        *pFlags = ECF_DEFAULT;
        return S_OK;
    }

    IFACEMETHODIMP EnumSubCommands(IEnumExplorerCommand** ppEnum) override
    {
        if (ppEnum) *ppEnum = nullptr;
        return E_NOTIMPL;
    }

private:
    std::atomic<long> m_refCount{ 1 };
};

class RadialConvertClassFactory final : public IClassFactory
{
public:
    RadialConvertClassFactory() { g_refCount.fetch_add(1, std::memory_order_relaxed); }
    ~RadialConvertClassFactory() { g_refCount.fetch_sub(1, std::memory_order_relaxed); }

    IFACEMETHODIMP QueryInterface(REFIID riid, void** ppv) override
    {
        if (!ppv) return E_POINTER;
        if (riid == IID_IUnknown || riid == IID_IClassFactory)
        {
            *ppv = static_cast<IClassFactory*>(this);
            AddRef();
            return S_OK;
        }
        *ppv = nullptr;
        return E_NOINTERFACE;
    }

    IFACEMETHODIMP_(ULONG) AddRef() override
    {
        return static_cast<ULONG>(m_refCount.fetch_add(1, std::memory_order_relaxed) + 1);
    }

    IFACEMETHODIMP_(ULONG) Release() override
    {
        ULONG count = static_cast<ULONG>(m_refCount.fetch_sub(1, std::memory_order_acq_rel) - 1);
        if (count == 0)
            delete this;
        return count;
    }

    IFACEMETHODIMP CreateInstance(IUnknown* pUnkOuter, REFIID riid, void** ppv) override
    {
        if (!ppv) return E_POINTER;
        *ppv = nullptr;
        if (pUnkOuter) return CLASS_E_NOAGGREGATION;

        auto* cmd = new (std::nothrow) RadialConvertCommand();
        if (!cmd) return E_OUTOFMEMORY;
        HRESULT hr = cmd->QueryInterface(riid, ppv);
        cmd->Release();
        return hr;
    }

    IFACEMETHODIMP LockServer(BOOL fLock) override
    {
        if (fLock)
            g_refCount.fetch_add(1, std::memory_order_relaxed);
        else
            g_refCount.fetch_sub(1, std::memory_order_relaxed);
        return S_OK;
    }

private:
    std::atomic<long> m_refCount{ 1 };
};

BOOL APIENTRY DllMain(HMODULE hModule, DWORD reason, LPVOID /*lpReserved*/)
{
    if (reason == DLL_PROCESS_ATTACH)
    {
        g_hModule = hModule;
        DisableThreadLibraryCalls(hModule);
    }
    return TRUE;
}

STDAPI DllGetClassObject(REFCLSID rclsid, REFIID riid, LPVOID* ppv)
{
    if (!ppv) return E_POINTER;
    *ppv = nullptr;
    if (rclsid != CLSID_RadialConvertCommand)
        return CLASS_E_CLASSNOTAVAILABLE;

    auto* factory = new (std::nothrow) RadialConvertClassFactory();
    if (!factory) return E_OUTOFMEMORY;
    HRESULT hr = factory->QueryInterface(riid, ppv);
    factory->Release();
    return hr;
}

STDAPI DllCanUnloadNow()
{
    return g_refCount.load(std::memory_order_acquire) == 0 ? S_OK : S_FALSE;
}
