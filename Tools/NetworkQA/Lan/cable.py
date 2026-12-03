"""A short local calibration tone for a matching VB-CABLE capture endpoint."""
import array
import ctypes
from ctypes import wintypes
import math
from contextlib import contextmanager


class DeviceCaps(ctypes.Structure):
    _fields_ = [("manufacturer",wintypes.WORD),("product",wintypes.WORD),("version",wintypes.DWORD),
                ("name",wintypes.WCHAR*32),("formats",wintypes.DWORD),("channels",wintypes.WORD),
                ("reserved",wintypes.WORD),("support",wintypes.DWORD)]


class PcmFormat(ctypes.Structure):
    _pack_=1
    _fields_=[("format",wintypes.WORD),("channels",wintypes.WORD),("rate",wintypes.DWORD),
              ("bytesPerSecond",wintypes.DWORD),("block",wintypes.WORD),("bits",wintypes.WORD),
              ("extra",wintypes.WORD)]


class WaveHeader(ctypes.Structure):
    _fields_=[("data",ctypes.c_void_p),("length",wintypes.DWORD),("recorded",wintypes.DWORD),
              ("user",ctypes.c_size_t),("flags",wintypes.DWORD),("loops",wintypes.DWORD),
              ("next",ctypes.c_void_p),("reserved",ctypes.c_size_t)]


def find_output(capture):
    # Never play a verification signal to the Windows default or a physical speaker.
    if not capture.casefold().startswith("cable output (vb-audio"):
        return None
    api=ctypes.WinDLL("winmm")
    for index in range(api.waveOutGetNumDevs()):
        caps=DeviceCaps()
        if api.waveOutGetDevCapsW(index,ctypes.byref(caps),ctypes.sizeof(caps))==0 and caps.name.casefold().startswith("cable input (vb-audio"):
            return index
    return None


@contextmanager
def calibration_tone(index):
    api=ctypes.WinDLL("winmm")
    out=wintypes.HANDLE()
    rate=44100
    fmt=PcmFormat(1,1,rate,rate*2,2,16,0)
    def check(code):
        if code: raise OSError("waveOut error "+str(code))
    check(api.waveOutOpen(ctypes.byref(out),index,ctypes.byref(fmt),0,0,0))
    prepared=False
    try:
        signal=array.array("h",(round(4800*math.sin(2*math.pi*379*i/rate)) for i in range(rate*2)))
        buffer=(ctypes.c_char*(len(signal)*2)).from_buffer(signal)
        header=WaveHeader(ctypes.addressof(buffer),len(buffer),0,0,0,0,None,0)
        check(api.waveOutPrepareHeader(out,ctypes.byref(header),ctypes.sizeof(header)))
        prepared=True
        check(api.waveOutWrite(out,ctypes.byref(header),ctypes.sizeof(header)))
        yield
    finally:
        api.waveOutReset(out)
        if prepared: api.waveOutUnprepareHeader(out,ctypes.byref(header),ctypes.sizeof(header))
        api.waveOutClose(out)
