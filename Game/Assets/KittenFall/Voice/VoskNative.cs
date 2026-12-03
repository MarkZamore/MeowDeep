using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

namespace MeowDeep
{
    // Calls into libvosk.dll (Vosk 0.3.45, Apache 2.0). Tools/Dependencies/InstallVosk.py installs the library
    // with its MinGW runtime and the small Russian, English and Kazakh models.
    internal static class VoskNative
    {
        const string Library = "libvosk";
        static readonly string[] Runtime = { "libwinpthread-1.dll", "libgcc_s_seh-1.dll", "libstdc++-6.dll", "libvosk.dll" };
        static bool loaded;

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void vosk_set_log_level(int level);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi, BestFitMapping = false, ThrowOnUnmappableChar = true)]
        internal static extern IntPtr vosk_model_new(string path);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void vosk_model_free(IntPtr model);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int vosk_model_find_word(IntPtr model, byte[] word);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr vosk_recognizer_new_grm(IntPtr model, float sampleRate, byte[] grammar);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void vosk_recognizer_set_words(IntPtr recognizer, int words);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int vosk_recognizer_accept_waveform_s(IntPtr recognizer, short[] data, int length);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr vosk_recognizer_result(IntPtr recognizer);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr vosk_recognizer_partial_result(IntPtr recognizer);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr vosk_recognizer_final_result(IntPtr recognizer);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void vosk_recognizer_reset(IntPtr recognizer);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void vosk_recognizer_free(IntPtr recognizer);

        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr LoadLibraryW(string path);
        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern int GetShortPathNameW(string longPath, StringBuilder shortPath, int length);

        internal static string PluginDirectory => Application.isEditor
            ? Path.Combine(Application.dataPath, "Vosk", "Plugins", "x86_64")
            : Path.Combine(Application.dataPath, "Plugins", "x86_64");

        internal static string ModelDirectory(string language) =>
            Path.Combine(Application.streamingAssetsPath, "Vosk", VoiceLexicon.Resolve(language));

        // Loads the MinGW runtime next to libvosk first: Windows does not search the plugin folder for it.
        internal static bool Load(out string reason)
        {
            reason = "";
            if (loaded) return true;
            if (Application.platform != RuntimePlatform.WindowsPlayer && Application.platform != RuntimePlatform.WindowsEditor)
            {
                reason = "Распознавание речи собрано только для Windows.";
                return false;
            }
            string folder = PluginDirectory;
            foreach (var name in Runtime)
            {
                string path = Path.Combine(folder, name);
                if (!File.Exists(path))
                {
                    reason = "Не найдена " + name + ". Выполните python Tools/Dependencies/InstallVosk.py.";
                    return false;
                }
                if (LoadLibraryW(path) == IntPtr.Zero)
                {
                    reason = "Не загрузилась " + name + " (код " + Marshal.GetLastWin32Error() + ").";
                    return false;
                }
            }
            try { vosk_set_log_level(-1); }
            catch (Exception e) when (e is DllNotFoundException || e is EntryPointNotFoundException)
            {
                reason = "libvosk недоступна: " + e.Message;
                return false;
            }
            loaded = true;
            return true;
        }

        // Kaldi opens model files with narrow paths. An 8.3 name keeps folders with Cyrillic names readable.
        internal static string NarrowPath(string path)
        {
            bool ascii = true;
            foreach (char c in path) if (c > 127) { ascii = false; break; }
            if (ascii) return path;
            var buffer = new StringBuilder(1024);
            int length = GetShortPathNameW(path, buffer, buffer.Capacity);
            return length > 0 && length < buffer.Capacity ? buffer.ToString() : path;
        }

        internal static byte[] Utf8(string text)
        {
            var bytes = Encoding.UTF8.GetBytes(text ?? "");
            Array.Resize(ref bytes, bytes.Length + 1);
            return bytes;
        }

        internal static string Text(IntPtr pointer)
        {
            if (pointer == IntPtr.Zero) return "";
            int length = 0;
            while (Marshal.ReadByte(pointer, length) != 0) length++;
            var bytes = new byte[length];
            Marshal.Copy(pointer, bytes, 0, length);
            return Encoding.UTF8.GetString(bytes);
        }
    }
}
