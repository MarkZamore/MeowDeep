#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <string>
#include "IUnityInterface.h"

static char detail[1024] = "Plugin was not loaded before graphics startup";
static HMODULE sdk;
static bool initialized;
extern "C" __declspec(dllexport) const char* MeowDeepSteamStatus() { return detail; }

extern "C" void UNITY_INTERFACE_EXPORT UNITY_INTERFACE_API UnityPluginLoad(IUnityInterfaces*)
{
    SetEnvironmentVariableW(L"SteamAppId", L"480");
    SetEnvironmentVariableW(L"SteamGameId", L"480");
    SetEnvironmentVariableW(L"SteamNoOverlayUIDrawing", nullptr);
    HMODULE self = nullptr;
    GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
        reinterpret_cast<LPCWSTR>(&UnityPluginLoad), &self);
    wchar_t path[32768] = {};
    DWORD length = GetModuleFileNameW(self, path, 32768);
    std::wstring dir(path, length);
    auto filename = dir.substr(0, dir.find_last_of(L"\\/") + 1) + L"steam_api64.dll";
    sdk = LoadLibraryExW(filename.c_str(), nullptr, LOAD_WITH_ALTERED_SEARCH_PATH);
    if (!sdk) { strcpy_s(detail, "steam_api64.dll could not be loaded"); return; }
    using Init = int (__cdecl *)(char*);
    auto initialize = reinterpret_cast<Init>(GetProcAddress(sdk, "SteamAPI_InitFlat"));
    if (!initialize) { strcpy_s(detail, "SteamAPI_InitFlat is unavailable"); return; }
    detail[0] = 0;
    initialized = initialize(detail) == 0;
    if (initialized) detail[0] = 0;
    else if (!detail[0]) strcpy_s(detail, "Steam client did not initialize");
}

extern "C" void UNITY_INTERFACE_EXPORT UNITY_INTERFACE_API UnityPluginUnload()
{
    if (initialized && sdk)
    {
        using Shutdown = void (__cdecl *)();
        auto shutdown = reinterpret_cast<Shutdown>(GetProcAddress(sdk, "SteamAPI_Shutdown"));
        if (shutdown) shutdown();
    }
    if (sdk) FreeLibrary(sdk);
    initialized = false;
    sdk = nullptr;
}
