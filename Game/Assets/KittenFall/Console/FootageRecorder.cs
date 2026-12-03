using System;
using System.Collections;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;

namespace MeowDeep
{
    public sealed class FootageRecorder : MonoBehaviour
    {
        const string Library = "MeowDeepFootage";
        [DllImport(Library, CharSet = CharSet.Unicode, ExactSpelling = true, CallingConvention = CallingConvention.Cdecl)]
        static extern int BeginFootage(string path, uint width, uint height, out IntPtr writer);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        static extern int WriteFootage(IntPtr writer, [In] byte[] rgba, uint length);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        static extern int EndFootage(IntPtr writer);

        IntPtr writer;
        string temporary, output;
        int frames;
        RenderTexture full, scaled;
        Texture2D pixels;
        byte[] rgba;
        double due;
        Coroutine capture;
        readonly WaitForEndOfFrame endOfFrame = new WaitForEndOfFrame();

        public bool Recording => writer != IntPtr.Zero;
        public string Status => Recording ? $"Идёт запись. Кадров {frames}, {pixels.width}x{pixels.height}, 30 FPS." : "Запись остановлена.";

        public string StartTake(string name)
        {
            if (Recording) return Status;
            if (!CameraRoute.ValidName(name)) return CameraRoute.NameHelp;
            if (Application.platform != RuntimePlatform.WindowsPlayer && Application.platform != RuntimePlatform.WindowsEditor)
                return "Запись доступна в Windows.";
            try
            {
                string folder = Path.Combine(GameSettings.UserData, "footage", "videos");
                Directory.CreateDirectory(folder);
                output = Path.Combine(folder, "take-" + name + ".mp4");
                if (File.Exists(output)) return "Запись с таким именем уже существует.";
                temporary = Path.Combine(folder, "." + Guid.NewGuid().ToString("N") + ".mp4");
                float scale = Mathf.Min(1, Mathf.Min(1920f / Screen.width, 1080f / Screen.height));
                int w = Mathf.Max(2, (Mathf.FloorToInt(Screen.width * scale) / 2) * 2);
                int h = Mathf.Max(2, (Mathf.FloorToInt(Screen.height * scale) / 2) * 2);
                Check(BeginFootage(temporary, (uint)w, (uint)h, out writer));
                scaled = Target(w, h);
                pixels = new Texture2D(w, h, TextureFormat.RGBA32, false);
                rgba = new byte[w * h * 4];
                frames = 0;
                due = Time.realtimeSinceStartupAsDouble;
                capture = StartCoroutine(Sample());
                return "Запись началась. Закройте консоль.";
            }
            catch (Exception e)
            {
                Close(false);
                return "Не удалось начать запись: " + e.Message;
            }
        }

        static RenderTexture Target(int w, int h)
        {
            var target = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32);
            if (!target.Create()) { Destroy(target); throw new IOException("Недоступна поверхность захвата."); }
            return target;
        }

        IEnumerator Sample()
        {
            while (Recording)
            {
                yield return endOfFrame;
                if (!Recording || DirectorConsole.IsOpen || DirectorConsole.ConsumedFrame || GameScreen.OverlayOpen ||
                    ScreenCinema.BlocksInput || Time.realtimeSinceStartupAsDouble < due) continue;
                double now = Time.realtimeSinceStartupAsDouble;
                due = Math.Max(due + 1.0 / 30.0, now);
                var previous = RenderTexture.active;
                string error = null;
                try
                {
                    if (!full || full.width != Screen.width || full.height != Screen.height)
                    {
                        Release(ref full);
                        full = Target(Screen.width, Screen.height);
                    }
                    ScreenCapture.CaptureScreenshotIntoRenderTexture(full);
                    Graphics.Blit(full, scaled);
                    RenderTexture.active = scaled;
                    pixels.ReadPixels(new Rect(0, 0, scaled.width, scaled.height), 0, 0, false);
                    pixels.GetRawTextureData<byte>().CopyTo(rgba);
                    Check(WriteFootage(writer, rgba, (uint)rgba.Length));
                    ++frames;
                }
                catch (Exception e) { error = e.Message; }
                finally { RenderTexture.active = previous; }
                if (error != null)
                {
                    capture = null;
                    Close(false);
                    DirectorConsole.Print("Ошибка записи: " + error);
                    yield break;
                }
            }
        }

        static void Check(int code)
        {
            if (code < 0) Marshal.ThrowExceptionForHR(code);
        }

        static void Release(ref RenderTexture texture)
        {
            if (texture) { texture.Release(); Destroy(texture); }
            texture = null;
        }

        public string Finish() => Recording ? Close(true) : Status;

        string Close(bool publish)
        {
            if (capture != null) StopCoroutine(capture);
            capture = null;
            try
            {
                if (writer != IntPtr.Zero)
                {
                    var closing = writer;
                    writer = IntPtr.Zero;
                    Check(EndFootage(closing));
                }
                if (!publish || frames == 0) return "Нет записанных кадров.";
                File.Move(temporary, output);
                return "Запись сохранена: " + output;
            }
            catch (Exception e) { return "Не удалось сохранить запись: " + e.Message; }
            finally
            {
                Release(ref full);
                Release(ref scaled);
                if (pixels) Destroy(pixels);
                pixels = null;
                rgba = null;
                if (!string.IsNullOrEmpty(temporary) && File.Exists(temporary))
                {
                    try { File.Delete(temporary); }
                    catch (IOException e) { Debug.LogWarning(e.Message); }
                }
                temporary = null;
            }
        }

        void OnDisable() { if (Recording) DirectorConsole.Print(Finish()); }
    }
}
