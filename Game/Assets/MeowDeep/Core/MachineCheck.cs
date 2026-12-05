using UnityEngine;

namespace MeowDeep
{
    // What the first-run setup reads about the computer and the settings it suggests from it.
    public static class MachineCheck
    {
        // Discrete cards with this much memory draw the floor mist without losing frames.
        public const int MistMemoryMb = 2000;
        // The binaural filter of every positional sound runs on the mixer thread: four threads leave room for it.
        public const int SpatialThreads = 4;

        public static string Graphics => Clean(SystemInfo.graphicsDeviceName);
        public static int GraphicsMemoryMb => SystemInfo.graphicsMemorySize;
        public static string Processor => Clean(SystemInfo.processorType);
        public static int Threads => SystemInfo.processorCount;
        public static int MemoryMb => SystemInfo.systemMemorySize;

        public static bool SuggestMist => SuggestMistFor(SystemInfo.graphicsDeviceName, SystemInfo.graphicsMemorySize);
        public static bool SuggestSpatialSound => SuggestSpatialFor(SystemInfo.processorCount);

        // Integrated graphics share the system memory and its bandwidth, so a full-screen effect costs them most.
        public static bool IntegratedGraphics(string device, int memoryMb)
        {
            string name = (device ?? "").ToLowerInvariant();
            if (name.Length == 0 || name.Contains("basic render") || name.Contains("llvmpipe") || name.Contains("swiftshader"))
                return true;
            if (name.Contains("intel") && !name.Contains("arc")) return true;
            bool radeonApu = name.Contains("radeon") && !name.Contains("rx") && !name.Contains("pro") &&
                (name.Contains("vega") || name.EndsWith("graphics") || name.Contains("(tm) graphics"));
            return radeonApu || memoryMb > 0 && memoryMb < 1024;
        }

        public static bool SuggestMistFor(string device, int memoryMb) =>
            !IntegratedGraphics(device, memoryMb) && memoryMb >= MistMemoryMb;

        public static bool SuggestSpatialFor(int threads) => threads >= SpatialThreads;

        public static string Gigabytes(int megabytes) =>
            megabytes <= 0 ? "?" : (megabytes / 1024f).ToString(megabytes < 10240 ? "0.#" : "0",
                System.Globalization.CultureInfo.GetCultureInfo("ru-RU")) + " ГБ";

        static string Clean(string text)
        {
            text = (text ?? "").Replace("(R)", "").Replace("(TM)", "").Replace("(tm)", "").Trim();
            while (text.Contains("  ")) text = text.Replace("  ", " ");
            return text.Length == 0 ? "не определено" : text;
        }
    }
}
