#define NOMINMAX
#include <windows.h>
#include <d3d11.h>
#include <dxgi.h>
#include <dwmapi.h>
#include <windows.graphics.capture.interop.h>
#include <windows.graphics.directx.direct3d11.interop.h>
#include <shlobj.h>
#include <propkey.h>
#include <propvarutil.h>
#include <UIAutomation.h>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Foundation.Collections.h>
#include <winrt/Windows.Globalization.h>
#include <winrt/Windows.Graphics.Capture.h>
#include <winrt/Windows.Graphics.DirectX.Direct3D11.h>
#include <winrt/Windows.Graphics.Imaging.h>
#include <winrt/Windows.Media.Ocr.h>
#include <winrt/Windows.Security.Cryptography.h>
#include <algorithm>
#include <chrono>
#include <cstdint>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <set>
#include <thread>
#include <vector>

using namespace winrt;
using namespace winrt::Windows::Graphics;
using namespace winrt::Windows::Graphics::Capture;
using namespace winrt::Windows::Graphics::DirectX;
using namespace winrt::Windows::Graphics::DirectX::Direct3D11;
using namespace winrt::Windows::Graphics::Imaging;
using namespace winrt::Windows::Media::Ocr;
using winrt::Windows::Security::Cryptography::CryptographicBuffer;
namespace fs = std::filesystem;

struct Frame {
    int width, height;
    std::vector<uint8_t> bgra;
    Frame(int w, int h) : width(w), height(h), bgra(static_cast<size_t>(w) * h * 4) {}
};

void saveBmp(const fs::path& filename, const Frame& image) {
    BITMAPFILEHEADER file{};
    file.bfType = 0x4d42; file.bfOffBits = sizeof(file) + sizeof(BITMAPINFOHEADER);
    file.bfSize = file.bfOffBits + static_cast<DWORD>(image.bgra.size());
    BITMAPINFOHEADER format{};
    format.biSize = sizeof(format); format.biWidth = image.width; format.biHeight = -image.height;
    format.biPlanes = 1; format.biBitCount = 32; format.biCompression = BI_RGB;
    std::ofstream out(filename, std::ios::binary);
    out.write(reinterpret_cast<const char*>(&file), sizeof(file));
    out.write(reinterpret_cast<const char*>(&format), sizeof(format));
    out.write(reinterpret_cast<const char*>(image.bgra.data()), image.bgra.size());
    if (!out) throw std::runtime_error("Could not save evidence image.");
}

Frame windowFrame(HWND window) {
    com_ptr<ID3D11Device> graphics;
    com_ptr<ID3D11DeviceContext> ctx;
    check_hresult(D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_HARDWARE, nullptr, D3D11_CREATE_DEVICE_BGRA_SUPPORT,
        nullptr, 0, D3D11_SDK_VERSION, graphics.put(), nullptr, ctx.put()));
    auto dxgi = graphics.as<IDXGIDevice>();
    com_ptr<::IInspectable> surfaceDevice;
    check_hresult(CreateDirect3D11DeviceFromDXGIDevice(dxgi.get(), surfaceDevice.put()));
    auto interop = get_activation_factory<GraphicsCaptureItem, IGraphicsCaptureItemInterop>();
    GraphicsCaptureItem item{nullptr};
    check_hresult(interop->CreateForWindow(window, guid_of<GraphicsCaptureItem>(), put_abi(item)));
    const auto size = item.Size();
    if (size.Width < 32 || size.Height < 32) throw std::runtime_error("Player window is minimized.");
    auto pool = Direct3D11CaptureFramePool::CreateFreeThreaded(surfaceDevice.as<IDirect3DDevice>(),
        DirectXPixelFormat::B8G8R8A8UIntNormalized, 2, size);
    auto session = pool.CreateCaptureSession(item);
    session.IsCursorCaptureEnabled(false);
    session.StartCapture();
    Direct3D11CaptureFrame frame{nullptr};
    for (int attempt = 0; !frame && attempt < 200; ++attempt) {
        frame = pool.TryGetNextFrame();
        if (!frame) std::this_thread::sleep_for(std::chrono::milliseconds(20));
    }
    if (!frame) throw std::runtime_error("Windows Graphics Capture timed out.");
    auto bridge = frame.Surface().as<::Windows::Graphics::DirectX::Direct3D11::IDirect3DDxgiInterfaceAccess>();
    com_ptr<ID3D11Texture2D> gpu;
    check_hresult(bridge->GetInterface(__uuidof(ID3D11Texture2D), gpu.put_void()));
    D3D11_TEXTURE2D_DESC desc{};
    gpu->GetDesc(&desc);
    desc.Usage = D3D11_USAGE_STAGING; desc.BindFlags = 0; desc.MiscFlags = 0;
    desc.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
    com_ptr<ID3D11Texture2D> cpu;
    check_hresult(graphics->CreateTexture2D(&desc, nullptr, cpu.put()));
    ctx->CopyResource(cpu.get(), gpu.get());
    D3D11_MAPPED_SUBRESOURCE data{};
    check_hresult(ctx->Map(cpu.get(), 0, D3D11_MAP_READ, 0, &data));
    RECT border{}, client{};
    if (FAILED(DwmGetWindowAttribute(window, DWMWA_EXTENDED_FRAME_BOUNDS, &border, sizeof(border))))
        GetWindowRect(window, &border);
    GetClientRect(window, &client);
    POINT origin{0,0}; ClientToScreen(window, &origin);
    const int left = std::clamp<int>(origin.x - border.left, 0, size.Width - 1);
    const int top = std::clamp<int>(origin.y - border.top, 0, size.Height - 1);
    const int w = std::min<int>(client.right, size.Width - left);
    const int h = std::min<int>(client.bottom, size.Height - top);
    Frame image(w,h);
    auto *raw = static_cast<const uint8_t*>(data.pData);
    for (int row = 0; row < h; ++row)
        memcpy(image.bgra.data() + row * w * 4, raw + (top + row) * data.RowPitch + left * 4, w * 4);
    ctx->Unmap(cpu.get(),0);
    session.Close(); frame.Close(); pool.Close();
    return image;
}

void recognize(const Frame& frame, const fs::path& out) {
    auto buffer = CryptographicBuffer::CreateFromByteArray(frame.bgra);
    auto bitmap = SoftwareBitmap::CreateCopyFromBuffer(buffer, BitmapPixelFormat::Bgra8,
        frame.width, frame.height, BitmapAlphaMode::Ignore);
    std::ofstream words(out);
    std::set<std::wstring> tried;
    for (auto language : OcrEngine::AvailableRecognizerLanguages()) {
        auto tag = std::wstring(language.LanguageTag());
        if (tag.substr(0,2) != L"ru" && tag.substr(0,2) != L"en") continue;
        if (!tried.insert(tag.substr(0,2)).second) continue;
        auto engine = OcrEngine::TryCreateFromLanguage(language);
        if (!engine) continue;
        for (auto line : engine.RecognizeAsync(bitmap).get().Lines()) {
            float left = static_cast<float>(frame.width), top = static_cast<float>(frame.height), right = 0, bottom = 0;
            for (auto word : line.Words()) {
                auto box = word.BoundingRect();
                left = std::min(left, box.X); top = std::min(top, box.Y);
                right = std::max(right, box.X + box.Width); bottom = std::max(bottom, box.Y + box.Height);
            }
            words << to_string(language.LanguageTag()) << '\t' << (left + right)/2 << '\t' << (top + bottom)/2
                << '\t' << to_string(line.Text()) << '\n';
        }
    }
}

void iconImage(HICON icon, const fs::path& file) {
    if (!icon) return;
    Frame frame(64,64);
    BITMAPINFO info{};
    info.bmiHeader.biSize = sizeof(BITMAPINFOHEADER); info.bmiHeader.biWidth = frame.width;
    info.bmiHeader.biHeight = -frame.height; info.bmiHeader.biPlanes = 1; info.bmiHeader.biBitCount = 32;
    HDC dc = CreateCompatibleDC(nullptr);
    void* bits{};
    HBITMAP bitmap = CreateDIBSection(dc,&info,DIB_RGB_COLORS,&bits,nullptr,0);
    if (!bitmap) { DeleteDC(dc); throw std::runtime_error("CreateDIBSection failed."); }
    auto original = SelectObject(dc,bitmap);
    memset(bits, 0, frame.bgra.size());
    if (DrawIconEx(dc,0,0,icon,64,64,0,nullptr,DI_NORMAL)) {
        GdiFlush(); memcpy(frame.bgra.data(), bits, frame.bgra.size()); saveBmp(file,frame);
    }
    SelectObject(dc,original); DeleteObject(bitmap); DeleteDC(dc);
}


bool shellButtonIcon(const fs::path& out) {
    // Inspect only the taskbar button of the tested product. No desktop-wide image is acquired.
    HWND tray = FindWindowW(L"Shell_TrayWnd", nullptr);
    if (!tray) return false;
    com_ptr<IUIAutomation> automation;
    if (FAILED(CoCreateInstance(CLSID_CUIAutomation, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(automation.put())))) return false;
    com_ptr<IUIAutomationElement> taskbar;
    if (FAILED(automation->ElementFromHandle(tray, taskbar.put()))) return false;
    VARIANT button{}; button.vt = VT_I4; button.lVal = UIA_ButtonControlTypeId;
    com_ptr<IUIAutomationCondition> condition;
    if (FAILED(automation->CreatePropertyCondition(UIA_ControlTypePropertyId, button, condition.put()))) return false;
    com_ptr<IUIAutomationElementArray> matches;
    if (FAILED(taskbar->FindAll(TreeScope_Descendants, condition.get(), matches.put()))) return false;
    int count = 0; matches->get_Length(&count);
    for (int i = 0; i < count; ++i) {
        com_ptr<IUIAutomationElement> entry;
        if (FAILED(matches->GetElement(i, entry.put()))) continue;
        BSTR name{};
        if (FAILED(entry->get_CurrentName(&name)) || !name) continue;
        const bool game = std::wstring(name).rfind(L"MeowDeep",0) == 0;
        SysFreeString(name);
        if (!game) continue;
        RECT box{}; entry->get_CurrentBoundingRectangle(&box);
        int width = box.right - box.left, height = box.bottom - box.top;
        if (width < 16 || height < 16) continue;
        int side = std::min<int>(std::min(width,height), MulDiv(32,GetDpiForWindow(tray),96));
        POINT center{box.left + std::min(width, height) / 2, box.top + height / 2};
        if (GetAncestor(WindowFromPoint(center), GA_ROOT) != tray) continue;
        Frame result(side,side);
        BITMAPINFO info{}; info.bmiHeader.biSize=sizeof(BITMAPINFOHEADER);
        info.bmiHeader.biWidth=side; info.bmiHeader.biHeight=-side; info.bmiHeader.biPlanes=1; info.bmiHeader.biBitCount=32;
        HDC desktop = GetDC(nullptr), target=CreateCompatibleDC(desktop);
        void *pixels{};
        HBITMAP bitmap=CreateDIBSection(target,&info,DIB_RGB_COLORS,&pixels,nullptr,0);
        bool saved=false;
        if (bitmap) {
            auto original=SelectObject(target,bitmap);
            if (BitBlt(target,0,0,side,side,desktop,center.x-side/2,center.y-side/2,SRCCOPY)) {
                GdiFlush(); memcpy(result.bgra.data(),pixels,result.bgra.size());
                saveBmp(out/L"taskbar-icon.bmp",result); saved=true;
            }
            SelectObject(target,original); DeleteObject(bitmap);
        }
        DeleteDC(target); ReleaseDC(nullptr,desktop);
        return saved;
    }
    return false;
}

void icons(HWND hwnd, const wchar_t *exe, const fs::path& out) {
    SHFILEINFOW file{};
    if (SHGetFileInfoW(exe,0,&file,sizeof(file),SHGFI_ICON|SHGFI_LARGEICON)) {
        iconImage(file.hIcon, out/L"icon-file.bmp"); DestroyIcon(file.hIcon);
    }
    std::ofstream report(out/L"window-icons.txt");
    report << "TaskbarButtonPixels=" << (shellButtonIcon(out)?"captured":"unavailable") << '\n';
    const std::pair<int,const wchar_t*> kinds[]={{ICON_BIG,L"icon-large.bmp"},{ICON_SMALL,L"icon-small.bmp"},{ICON_SMALL2,L"icon-small2.bmp"}};
    for (auto entry : kinds) {
        DWORD_PTR result{};
        SendMessageTimeoutW(hwnd,WM_GETICON,entry.first,96,SMTO_ABORTIFHUNG,1000,&result);
        auto icon=reinterpret_cast<HICON>(result);
        report << "WM_GETICON(" << entry.first << ")=" << (icon?"present":"absent") << '\n';
        iconImage(icon,out/entry.second);
    }
    auto cls = reinterpret_cast<HICON>(GetClassLongPtrW(hwnd,GCLP_HICON));
    auto clsSmall = reinterpret_cast<HICON>(GetClassLongPtrW(hwnd,GCLP_HICONSM));
    iconImage(cls,out/L"icon-class.bmp"); iconImage(clsSmall,out/L"icon-class-small.bmp");
    report << "ClassIcon=" << (cls?"present":"absent") << "\nClassIconSmall=" << (clsSmall?"present":"absent") << '\n';
    com_ptr<IPropertyStore> store;
    if (SUCCEEDED(SHGetPropertyStoreForWindow(hwnd, IID_PPV_ARGS(store.put())))) {
        const std::pair<const PROPERTYKEY*, const char*> keys[] = {
            {&PKEY_AppUserModel_ID,"TaskbarAppId"}, {&PKEY_AppUserModel_RelaunchIconResource,"TaskbarRelaunchIcon"}};
        for (auto k : keys) {
            PROPVARIANT v{};
            store->GetValue(*k.first, &v);
            if (v.vt == VT_LPWSTR && v.pwszVal) report << k.second << "=" << to_string(hstring(v.pwszVal)) << '\n';
            else report << k.second << "=default\n";
            PropVariantClear(&v);
        }
    }
}

int wmain(int argc, wchar_t **argv) {
    try {
        if (argc < 6) throw std::invalid_argument("WindowProbe <HWND> <PID> <directory> <name> <capture|icons> [exe]");
        SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
        init_apartment(apartment_type::multi_threaded);
        HWND hwnd = reinterpret_cast<HWND>(std::stoull(argv[1]));
        DWORD pid{}; GetWindowThreadProcessId(hwnd, &pid);
        if (!IsWindow(hwnd) || pid != std::stoul(argv[2])) throw std::runtime_error("Player HWND ownership changed.");
        fs::path out(argv[3]); auto name=std::wstring(argv[4]);
        if (std::wstring(argv[5]) == L"icons" && argc == 7) { icons(hwnd,argv[6],out); return 0; }
        auto image=windowFrame(hwnd);
        saveBmp(out / (name + L".bmp"), image);
        try { recognize(image,out / (name + L".tsv")); }
        catch (hresult_error const& e) { std::cerr << "OCR: " << to_string(e.message()) << '\n'; }
        return 0;
    }
    catch (hresult_error const& e) { std::cerr << to_string(e.message()) << '\n'; }
    catch (const std::exception& e) { std::cerr << e.what() << '\n'; }
    return 1;
}
