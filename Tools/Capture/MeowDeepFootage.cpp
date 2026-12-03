#define NOMINMAX
#include <windows.h>
#include <mfapi.h>
#include <mfidl.h>
#include <mfreadwrite.h>
#include <mferror.h>
#include <wrl/client.h>
#include <algorithm>
#include <cstdint>
#include <memory>
#include <new>

using Microsoft::WRL::ComPtr;

namespace {
constexpr unsigned Rate = 30;
struct Capture {
    ComPtr<IMFSinkWriter> writer;
    DWORD stream = 0;
    unsigned width = 0, height = 0;
    LONGLONG frames = 0;
    bool com = false, mf = false;

    ~Capture() {
        writer.Reset();
        if (mf) MFShutdown();
        if (com) CoUninitialize();
    }
};
#define CHECK_MF(call) do { HRESULT result = (call); if (FAILED(result)) return result; } while (false)

HRESULT videoType(REFGUID subtype, unsigned w, unsigned h, IMFMediaType **out) {
    ComPtr<IMFMediaType> type;
    CHECK_MF(MFCreateMediaType(&type));
    CHECK_MF(type->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Video));
    CHECK_MF(type->SetGUID(MF_MT_SUBTYPE, subtype));
    CHECK_MF(type->SetUINT32(MF_MT_INTERLACE_MODE, MFVideoInterlace_Progressive));
    CHECK_MF(MFSetAttributeSize(type.Get(), MF_MT_FRAME_SIZE, w, h));
    CHECK_MF(MFSetAttributeRatio(type.Get(), MF_MT_FRAME_RATE, Rate, 1));
    CHECK_MF(MFSetAttributeRatio(type.Get(), MF_MT_PIXEL_ASPECT_RATIO, 1, 1));
    *out = type.Detach();
    return S_OK;
}
inline uint8_t clampByte(int value) { return static_cast<uint8_t>(std::clamp(value, 0, 255)); }

// Unity ReadPixels starts at the lower left. NV12 stores the top row first.
void rgbaToNv12(Capture &c, const uint8_t *src, uint8_t *dst) {
    unsigned w = c.width, h = c.height;
    uint8_t *uv = dst + w * h;
    for (unsigned y = 0; y < h; y += 2) {
        const uint8_t *top = src + (h - 1 - y) * w * 4, *bottom = top - w * 4;
        for (unsigned x = 0; x < w; x += 2) {
            int red = 0, green = 0, blue = 0;
            for (unsigned dy = 0; dy < 2; ++dy) {
                const uint8_t *p = (dy == 0 ? top : bottom) + 4 * x;
                for (unsigned dx = 0; dx < 2; ++dx, p += 4) {
                    red += p[0]; green += p[1]; blue += p[2];
                    dst[(y + dy) * w + x + dx] = clampByte(16 + ((66 * p[0] + 129 * p[1] + 25 * p[2] + 128) >> 8));
                }
            }
            red /= 4; green /= 4; blue /= 4;
            uv[(y / 2) * w + x] = clampByte(128 + ((-38 * red - 74 * green + 112 * blue + 128) >> 8));
            uv[(y / 2) * w + x + 1] = clampByte(128 + ((112 * red - 94 * green - 18 * blue + 128) >> 8));
        }
    }
}
}

extern "C" __declspec(dllexport) HRESULT __cdecl BeginFootage(const wchar_t *path, unsigned width, unsigned height, Capture **handle) {
    if (!path || !handle || !width || !height || (width | height) % 2 || width > 1920 || height > 1080) return E_INVALIDARG;
    *handle = nullptr;
    std::unique_ptr<Capture> c(new(std::nothrow) Capture);
    if (!c) return E_OUTOFMEMORY;
    HRESULT apartment = CoInitializeEx(nullptr, COINIT_MULTITHREADED);
    if (FAILED(apartment) && apartment != RPC_E_CHANGED_MODE) return apartment;
    c->com = SUCCEEDED(apartment);
    CHECK_MF(MFStartup(MF_VERSION, MFSTARTUP_FULL));
    c->mf = true;
    c->width = width; c->height = height;
    CHECK_MF(MFCreateSinkWriterFromURL(path, nullptr, nullptr, &c->writer));
    ComPtr<IMFMediaType> video, input;
    CHECK_MF(videoType(MFVideoFormat_H264, width, height, &video));
    CHECK_MF(video->SetUINT32(MF_MT_AVG_BITRATE, std::max(1200000u, width * height * 4)));
    CHECK_MF(c->writer->AddStream(video.Get(), &c->stream));
    CHECK_MF(videoType(MFVideoFormat_NV12, width, height, &input));
    CHECK_MF(c->writer->SetInputMediaType(c->stream, input.Get(), nullptr));
    CHECK_MF(c->writer->BeginWriting());
    *handle = c.release();
    return S_OK;
}

extern "C" __declspec(dllexport) HRESULT __cdecl WriteFootage(Capture *c, const uint8_t *rgba, unsigned bytes) {
    if (!c || !rgba || bytes != c->width * c->height * 4) return E_INVALIDARG;
    DWORD size = c->width * c->height * 3 / 2;
    ComPtr<IMFMediaBuffer> buffer;
    CHECK_MF(MFCreateMemoryBuffer(size, &buffer));
    BYTE *data;
    CHECK_MF(buffer->Lock(&data, nullptr, nullptr));
    rgbaToNv12(*c, rgba, data);
    CHECK_MF(buffer->Unlock());
    CHECK_MF(buffer->SetCurrentLength(size));
    ComPtr<IMFSample> frame;
    CHECK_MF(MFCreateSample(&frame));
    CHECK_MF(frame->AddBuffer(buffer.Get()));
    const LONGLONG start = c->frames * 10000000 / Rate;
    const LONGLONG end = (c->frames + 1) * 10000000 / Rate;
    CHECK_MF(frame->SetSampleTime(start));
    CHECK_MF(frame->SetSampleDuration(end - start));
    CHECK_MF(c->writer->WriteSample(c->stream, frame.Get()));
    ++c->frames;
    return S_OK;
}

extern "C" __declspec(dllexport) HRESULT __cdecl EndFootage(Capture *capture) {
    if (!capture) return E_POINTER;
    std::unique_ptr<Capture> c(capture);
    return c->writer->Finalize();
}
