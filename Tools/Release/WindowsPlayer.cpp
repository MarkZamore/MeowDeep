#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <shellapi.h>
#include <filesystem>
#include <stdexcept>
#include <string>
#include <vector>

namespace fs = std::filesystem;

static fs::path ExecutableFolder()
{
    std::vector<wchar_t> name(512);
    while (name.size() <= 32768)
    {
        const DWORD length = GetModuleFileNameW(nullptr, name.data(), static_cast<DWORD>(name.size()));
        if (length == 0) break;
        if (length < name.size()) return fs::path(std::wstring(name.data(), length)).parent_path();
        name.resize(name.size() * 2);
    }
    throw std::runtime_error("Executable path");
}

static void CheckWritable(const fs::path& directory)
{
    fs::create_directories(directory);
    const fs::path probe = directory / (L".write-" + std::to_wstring(GetCurrentProcessId()) + L".tmp");
    HANDLE file = CreateFileW(probe.c_str(), GENERIC_WRITE | DELETE, 0, nullptr, CREATE_NEW,
        FILE_ATTRIBUTE_TEMPORARY | FILE_FLAG_DELETE_ON_CLOSE, nullptr);
    if (file == INVALID_HANDLE_VALUE) throw std::runtime_error("Write access");
    CloseHandle(file);
}

// Quote each individual argument using the escaping rules of CommandLineToArgvW.
static std::wstring Quote(const std::wstring& value)
{
    std::wstring result = L"\"";
    size_t slashes = 0;
    for (wchar_t ch : value)
    {
        if (ch == L'\\') { ++slashes; continue; }
        if (ch == L'"') result.append(slashes * 2 + 1, L'\\');
        else result.append(slashes, L'\\');
        result.push_back(ch);
        slashes = 0;
    }
    result.append(2 * slashes, L'\\');
    result.push_back(L'"');
    return result;
}

static std::wstring PlayerArguments(const fs::path& log, const fs::path& crashes)
{
    int count = 0;
    wchar_t** argv = CommandLineToArgvW(GetCommandLineW(), &count);
    if (argv == nullptr) throw std::runtime_error("Command line");
    std::wstring line = L"-logFile " + Quote(log.wstring()) + L" -crash-report-folder " + Quote(crashes.wstring());
    for (int i = 1; i < count; ++i)
    {
        if (!_wcsicmp(argv[i], L"-logFile") || !_wcsicmp(argv[i], L"-crash-report-folder"))
        { if (i + 1 < count) ++i; continue; }
        if (!_wcsicmp(argv[i], L"-nolog")) continue;
        line.push_back(L' ');
        line.append(Quote(argv[i]));
    }
    LocalFree(argv);
    return line;
}

int WINAPI wWinMain(HINSTANCE instance, HINSTANCE, PWSTR, int show)
{
    fs::path root;
    std::wstring arguments;
    try
    {
        root = ExecutableFolder();
        fs::path user = root / L"UserData";
        for (const auto* folder : {L"Logs", L"Crashes", L"Temp", L"runs", L"test-runs", L"footage"})
            CheckWritable(user / folder);
        const auto temp = user / L"Temp";
        if (!SetEnvironmentVariableW(L"TEMP", temp.c_str()) || !SetEnvironmentVariableW(L"TMP", temp.c_str()) ||
            !SetCurrentDirectoryW(root.c_str())) throw std::runtime_error("Local environment");
        auto log = user / L"Logs" / (L"Player-" + std::to_wstring(GetCurrentProcessId()) + L".log");
        arguments = PlayerArguments(log, user / L"Crashes");
    }
    catch (const std::exception&)
    {
        MessageBoxW(nullptr, L"Для сохранений и журналов нужна доступная для записи папка. "
            L"Распакуйте MeowDeep в свой каталог и повторите запуск.", L"MeowDeep", MB_OK | MB_ICONERROR);
        return ERROR_ACCESS_DENIED;
    }
    const fs::path runtime = root / L"UnityPlayer.dll";
    HMODULE unity = LoadLibraryExW(runtime.c_str(), nullptr,
        LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR | LOAD_LIBRARY_SEARCH_DEFAULT_DIRS);
    using UnityEntry = int (*)(HINSTANCE, HINSTANCE, PWSTR, int);
    auto run = unity ? reinterpret_cast<UnityEntry>(GetProcAddress(unity, "UnityMain")) : nullptr;
    if (!run)
    {
        MessageBoxW(nullptr, L"В папке игры отсутствует подходящая UnityPlayer.dll. "
            L"Распакуйте все файлы выпуска.", L"MeowDeep", MB_OK | MB_ICONERROR);
        if (unity) FreeLibrary(unity);
        return ERROR_MOD_NOT_FOUND;
    }
    return run(instance, nullptr, arguments.data(), show);
}
