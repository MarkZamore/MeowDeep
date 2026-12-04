using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace MeowDeep
{
    // Interleaved samples passed from one writer thread to one reader thread without locks:
    // Unity's audio thread writes the mix, the speaker thread reads it.
    internal sealed class SampleRing
    {
        readonly float[] buffer;
        long written, read;

        public SampleRing(int capacity) => buffer = new float[Math.Max(1, capacity)];

        public int Capacity => buffer.Length;
        public int Count => (int)(Volatile.Read(ref written) - Volatile.Read(ref read));

        // Writer: copies what fits and drops the rest, so a stalled reader never blocks the audio thread.
        public int Write(float[] data, int count)
        {
            long head = written;
            int free = buffer.Length - (int)(head - Volatile.Read(ref read));
            int n = Math.Max(0, Math.Min(Math.Min(count, data.Length), free));
            int start = (int)(head % buffer.Length), first = Math.Min(n, buffer.Length - start);
            Array.Copy(data, 0, buffer, start, first);
            Array.Copy(data, first, buffer, 0, n - first);
            Volatile.Write(ref written, head + n);
            return n;
        }

        // Reader: copies up to count samples into native memory, such as a WASAPI buffer.
        public int Read(IntPtr target, int count)
        {
            long tail = read;
            int n = Math.Max(0, Math.Min(count, (int)(Volatile.Read(ref written) - tail)));
            int start = (int)(tail % buffer.Length), first = Math.Min(n, buffer.Length - start);
            Marshal.Copy(buffer, start, target, first);
            if (n > first) Marshal.Copy(buffer, 0, target + first * sizeof(float), n - first);
            Volatile.Write(ref read, tail + n);
            return n;
        }

        public int Read(float[] target, int count)
        {
            long tail = read;
            int n = Math.Max(0, Math.Min(Math.Min(count, target.Length), (int)(Volatile.Read(ref written) - tail)));
            int start = (int)(tail % buffer.Length), first = Math.Min(n, buffer.Length - start);
            Array.Copy(buffer, start, target, 0, first);
            Array.Copy(buffer, 0, target, first, n - first);
            Volatile.Write(ref read, tail + n);
            return n;
        }

        // Reader: forgets the oldest samples to cut latency.
        public void Skip(int count)
        {
            long tail = read;
            int n = Math.Max(0, Math.Min(count, (int)(Volatile.Read(ref written) - tail)));
            Volatile.Write(ref read, tail + n);
        }
    }
}
