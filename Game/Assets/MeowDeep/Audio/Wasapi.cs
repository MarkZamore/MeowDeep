using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace MeowDeep
{
    public readonly struct SpeakerDevice
    {
        public readonly string id, name;
        public SpeakerDevice(string id, string name)
        {
            this.id = id;
            this.name = name;
        }
    }

    // Windows audio endpoints through WASAPI. Unity always plays on the default output device, so another
    // chosen device receives the game's final mix through a shared-mode render stream.
    internal static class Wasapi
    {
        internal const int ClsctxAll = 23;
        const int Render = 0, DeviceActive = 1, ReadAccess = 0, WideString = 31;
        static readonly Guid EnumeratorClass = new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E");
        static readonly Guid FloatFormatId = new Guid("00000003-0000-0010-8000-00aa00389b71");
        static readonly PropertyKey FriendlyName = new PropertyKey(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 14);

        [DllImport("ole32.dll")]
        static extern int CoCreateInstance(ref Guid type, IntPtr outer, int context, ref Guid iid,
            [MarshalAs(UnmanagedType.IUnknown)] out object instance);
        [DllImport("ole32.dll")]
        static extern int PropVariantClear(ref PropVariant value);

        internal static bool Supported => Environment.OSVersion.Platform == PlatformID.Win32NT;

        internal static IMMDeviceEnumerator Enumerator()
        {
            Guid type = EnumeratorClass, iid = typeof(IMMDeviceEnumerator).GUID;
            Check(CoCreateInstance(ref type, IntPtr.Zero, ClsctxAll, ref iid, out object instance));
            return (IMMDeviceEnumerator)instance;
        }

        // Active output devices with the names Windows shows for them.
        internal static List<SpeakerDevice> Speakers()
        {
            var found = new List<SpeakerDevice>();
            if (!Supported) return found;
            IMMDeviceEnumerator enumerator = null;
            IMMDeviceCollection collection = null;
            try
            {
                enumerator = Enumerator();
                Check(enumerator.EnumAudioEndpoints(Render, DeviceActive, out collection));
                Check(collection.GetCount(out uint count));
                for (uint i = 0; i < count; i++)
                {
                    IMMDevice device = null;
                    try
                    {
                        Check(collection.Item(i, out device));
                        Check(device.GetId(out string id));
                        found.Add(new SpeakerDevice(id, Name(device) ?? id));
                    }
                    finally { Release(device); }
                }
            }
            finally
            {
                Release(collection);
                Release(enumerator);
            }
            return found;
        }

        static string Name(IMMDevice device)
        {
            IPropertyStore store = null;
            try
            {
                if (device.OpenPropertyStore(ReadAccess, out store) < 0) return null;
                var key = FriendlyName;
                if (store.GetValue(ref key, out var value) < 0) return null;
                try { return value.type == WideString && value.pointer != IntPtr.Zero ? Marshal.PtrToStringUni(value.pointer) : null; }
                finally { PropVariantClear(ref value); }
            }
            finally { Release(store); }
        }

        // WAVEFORMATEXTENSIBLE for 32-bit float samples in Unity's channel order. Free with Marshal.FreeHGlobal.
        internal static IntPtr FloatFormat(int rate, int channels)
        {
            var format = Marshal.AllocHGlobal(40);
            Marshal.WriteInt16(format, 0, unchecked((short)0xFFFE));
            Marshal.WriteInt16(format, 2, (short)channels);
            Marshal.WriteInt32(format, 4, rate);
            Marshal.WriteInt32(format, 8, rate * channels * sizeof(float));
            Marshal.WriteInt16(format, 12, (short)(channels * sizeof(float)));
            Marshal.WriteInt16(format, 14, 32);
            Marshal.WriteInt16(format, 16, 22);
            Marshal.WriteInt16(format, 18, 32);
            Marshal.WriteInt32(format, 20, ChannelMask(channels));
            Marshal.Copy(FloatFormatId.ToByteArray(), 0, format + 24, 16);
            return format;
        }

        // Unity orders speakers L, R, C, LFE, rear L, rear R, side L, side R: the WASAPI masks match.
        internal static int ChannelMask(int channels) => channels switch
        {
            1 => 0x4,
            2 => 0x3,
            4 => 0x33,
            5 => 0x37,
            6 => 0x3F,
            8 => 0x63F,
            _ => 0,
        };

        internal static void Release(object com)
        {
            if (com != null && Marshal.IsComObject(com)) Marshal.ReleaseComObject(com);
        }

        internal static void Check(int result)
        {
            if (result < 0) throw new COMException("WASAPI 0x" + result.ToString("X8"), result);
        }
    }

    // A shared-mode render stream on one output device, fed from Unity's audio thread through a ring buffer.
    // Windows converts the game's rate and channels to the device's own format.
    internal sealed class WasapiOutput : IDisposable
    {
        const long Buffer = 1000000; // 100 ms, in 100 ns units
        const uint AutoConvert = 0x80000000, ResampleWell = 0x08000000;
        const int Invalidated = unchecked((int)0x88890004);
        readonly string id;
        readonly SampleRing ring;
        readonly Thread thread;
        volatile bool stop, live, failed;
        public readonly int Rate, Channels;

        public bool Live => live;
        public bool Failed => failed;
        public string Failure { get; private set; } = "";

        public WasapiOutput(string id, int rate, int channels)
        {
            this.id = id;
            Rate = Math.Max(8000, rate);
            Channels = Math.Max(1, channels);
            ring = new SampleRing(Rate / 2 * Channels);
            thread = new Thread(Run) { IsBackground = true, Name = "MeowDeep speakers", Priority = ThreadPriority.AboveNormal };
            thread.Start();
        }

        // Audio thread: one block of the mix in Channels interleaved channels.
        public void Write(float[] data)
        {
            if (!failed && data.Length % Channels == 0) ring.Write(data, data.Length);
        }

        void Run()
        {
            IMMDeviceEnumerator enumerator = null;
            IMMDevice device = null;
            IAudioClient client = null;
            IAudioRenderClient render = null;
            var format = IntPtr.Zero;
            try
            {
                enumerator = Wasapi.Enumerator();
                Wasapi.Check(enumerator.GetDevice(id, out device));
                var clientId = typeof(IAudioClient).GUID;
                Wasapi.Check(device.Activate(ref clientId, Wasapi.ClsctxAll, IntPtr.Zero, out object activated));
                client = (IAudioClient)activated;
                format = Wasapi.FloatFormat(Rate, Channels);
                Wasapi.Check(client.Initialize(0, AutoConvert | ResampleWell, Buffer, 0, format, IntPtr.Zero));
                Wasapi.Check(client.GetBufferSize(out uint size));
                var renderId = typeof(IAudioRenderClient).GUID;
                Wasapi.Check(client.GetService(ref renderId, out object service));
                render = (IAudioRenderClient)service;
                // About 30 ms waits in the ring and at most 30 ms in the device buffer.
                int queueTarget = Rate * 30 / 1000, queueCeiling = Rate * 100 / 1000;
                int deviceCeiling = Math.Min((int)size, Rate * 30 / 1000);
                bool started = false;
                while (!stop)
                {
                    int queued = ring.Count / Channels;
                    if (queued > queueCeiling)
                    {
                        ring.Skip((queued - queueTarget) * Channels);
                        queued = queueTarget;
                    }
                    if (!started && queued < queueTarget)
                    {
                        Thread.Sleep(2);
                        continue;
                    }
                    Wasapi.Check(client.GetCurrentPadding(out uint padding));
                    int frames = Math.Min(queued, deviceCeiling - (int)padding);
                    if (frames > 0)
                    {
                        Wasapi.Check(render.GetBuffer((uint)frames, out IntPtr samples));
                        int copied = ring.Read(samples, frames * Channels) / Channels;
                        Wasapi.Check(render.ReleaseBuffer((uint)copied, 0));
                    }
                    if (!started)
                    {
                        Wasapi.Check(client.Start());
                        started = live = true;
                    }
                    Thread.Sleep(3);
                }
                client.Stop();
            }
            catch (Exception e)
            {
                Failure = e is COMException com && com.ErrorCode == Invalidated ? "Динамики отключены" : "Динамики недоступны (" + e.Message + ")";
                failed = true;
            }
            finally
            {
                live = false;
                if (format != IntPtr.Zero) Marshal.FreeHGlobal(format);
                Wasapi.Release(render);
                Wasapi.Release(client);
                Wasapi.Release(device);
                Wasapi.Release(enumerator);
            }
        }

        public void Dispose()
        {
            stop = true;
            if (thread.IsAlive) thread.Join(500);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PropertyKey
    {
        public Guid format;
        public int id;
        public PropertyKey(Guid format, int id)
        {
            this.format = format;
            this.id = id;
        }
    }

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    struct PropVariant
    {
        [FieldOffset(0)] public ushort type;
        [FieldOffset(8)] public IntPtr pointer;
    }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
        [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr client);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr client);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int Item(uint index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
        [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore properties);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out int state);
    }

    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
        [PreserveSig] int SetValue(ref PropertyKey key, ref PropVariant value);
        [PreserveSig] int Commit();
    }

    [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioClient
    {
        [PreserveSig] int Initialize(int shareMode, uint streamFlags, long bufferDuration, long periodicity, IntPtr format, IntPtr session);
        [PreserveSig] int GetBufferSize(out uint frames);
        [PreserveSig] int GetStreamLatency(out long latency);
        [PreserveSig] int GetCurrentPadding(out uint frames);
        [PreserveSig] int IsFormatSupported(int shareMode, IntPtr format, out IntPtr closest);
        [PreserveSig] int GetMixFormat(out IntPtr format);
        [PreserveSig] int GetDevicePeriod(out long defaultPeriod, out long minimumPeriod);
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
        [PreserveSig] int Reset();
        [PreserveSig] int SetEventHandle(IntPtr handle);
        [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
    }

    [ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioRenderClient
    {
        [PreserveSig] int GetBuffer(uint frames, out IntPtr data);
        [PreserveSig] int ReleaseBuffer(uint frames, uint flags);
    }
}
