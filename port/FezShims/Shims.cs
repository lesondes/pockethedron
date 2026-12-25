using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

// Types here replace things Fez 1.12 expects from its bundled 2016 FNA or from .NET Framework.
// FezPatcher repoints the game's references to them.

namespace SDL2
{
    /// The few SDL2 calls Fez makes itself. Current FNA runs on SDL3, so SDL2 is not there.
    public static class SDL
    {
        // "Linux" makes Fez put saves and settings under XDG_DATA_HOME / XDG_CONFIG_HOME, which the host sets.
        public static string SDL_GetPlatform() => "Linux";
        public static int SDL_WINDOWPOS_CENTERED_DISPLAY(int x) => 0x2FFF0000 | x;
        public static int SDL_GetWindowDisplayIndex(IntPtr window) => 0;
        public static void SDL_SetWindowPosition(IntPtr window, int x, int y) { }
    }
}

namespace System.Windows.Forms
{
    public enum DialogResult { None }
    /// Base for Fez's Windows-only error dialog, which FezPatcher empties.
    public class Form : IDisposable
    {
        public DialogResult ShowDialog() => DialogResult.None;
        public void Dispose() => Dispose(true);
        protected virtual void Dispose(bool disposing) { }
    }
}

namespace System.Drawing { public class Bitmap { } }

namespace FezShims
{
    public static class Glue
    {
        public static Action<string> LogSink = Console.WriteLine;
        public static void Log(string component, int severity, string message) => LogSink($"[{component}] {severity} {message}");

        public static bool SteamInit() => false; // Fez then runs its own "no Steam" path
        public static void AbortThread(Thread t) { } // not supported on modern .NET

        public static bool DisplayModeEquals(DisplayMode a, DisplayMode b) =>
            ReferenceEquals(a, b) || (a is not null && b is not null && a.Width == b.Width && a.Height == b.Height && a.Format == b.Format);
        public static bool DisplayModeNotEquals(DisplayMode a, DisplayMode b) => !DisplayModeEquals(a, b);

        /// Replaces SettingsManager.InitializeCapabilities, which reflects into FNA's removed IGLDevice.
        public static void InitCapabilities(Type settingsManager)
        {
            const BindingFlags F = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            settingsManager.GetProperty("SupportsHardwareInstancing", F).SetValue(null, true);
            settingsManager.GetProperty("MaxMultiSampleCount", F).SetValue(null, 0);
            object settings = settingsManager.GetField("Settings", F).GetValue(null);
            settings.GetType().GetProperty("MultiSampleCount").SetValue(settings, 0);
            settings.GetType().GetProperty("HighDPI").SetValue(settings, false);
            var dm = (GraphicsDeviceManager)settingsManager.GetField("DeviceManager", F).GetValue(null);
            var setup = settingsManager.GetMethod("SetupViewport", F).CreateDelegate<Action<GraphicsDevice>>();
            dm.DeviceReset += (_, _) => setup(dm.GraphicsDevice);
        }

        // Music streams are listed before their sound exists, and opened on the loading thread while the main thread fades
        // volume and filter over that same list. These two make a fade skip what is not ready instead of ending the game.
        static Action syncVolume; static Action<MethodInfo, object[]> syncFilter;
        public static void SyncStreams(Type stream, MethodInfo filter, object[] gain)
        {
            const BindingFlags F = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            syncVolume ??= stream.GetMethod("SyncAllVolumeCore", F).CreateDelegate<Action>();
            syncFilter ??= stream.GetMethod("SyncAllFilterCore", F).CreateDelegate<Action<MethodInfo, object[]>>();
            for (int i = 0; i < 4; i++)
                try { if (filter == null) syncVolume(); else syncFilter(filter, gain); return; }
                catch (InvalidOperationException) { } // the list changed under us: go again (a fade also repeats every frame)
        }
        public static object InvokeIfReady(MethodBase m, object target, object[] args)
        {
            if (target == null) return null;
            try { return m.Invoke(target, args); } catch (TargetInvocationException) { return null; } // closed meanwhile
        }

        public static unsafe IntPtr Memcpy(byte* dst, byte* src, IntPtr n)
        {
            Buffer.MemoryCopy(src, dst, (long)n, (long)n);
            return (IntPtr)dst;
        }
    }
}

/// Old FNA's libvorbisfile binding, reimplemented over the stb_vorbis that FAudio exports.
public static class Vorbisfile
{
    public enum SeekWhence { SEEK_SET, SEEK_CUR, SEEK_END }
    public delegate IntPtr read_func(IntPtr ptr, IntPtr size, IntPtr nmemb, IntPtr datasource);
    public delegate int seek_func(IntPtr datasource, long offset, SeekWhence whence);
    public delegate int close_func(IntPtr datasource);
    public delegate long tell_func(IntPtr datasource);
    public struct vorbis_info
    {
        public int version; public int channels; public long rate, bitrate_upper, bitrate_nominal, bitrate_lower, bitrate_window; public IntPtr codec_setup;
    }
    public struct ov_callbacks { public read_func read_func; public seek_func seek_func; public close_func close_func; public tell_func tell_func; }

    sealed class File { public IntPtr Stb, Data; public int Channels; public float[] Temp; }
    static readonly Dictionary<IntPtr, File> files = new();
    static File Get(IntPtr vf) { lock (files) return files.TryGetValue(vf, out var f) ? f : null; }

    static int Add(IntPtr stb, IntPtr data, int error, out IntPtr vf)
    {
        vf = stb;
        if (stb == IntPtr.Zero) { if (data != IntPtr.Zero) Marshal.FreeHGlobal(data); throw new InvalidOperationException("stb_vorbis open failed: " + error); }
        lock (files) files[stb] = new File { Stb = stb, Data = data, Channels = FAudio.stb_vorbis_get_info(stb).channels };
        return 0;
    }

    public static int ov_fopen(string path, out IntPtr vf) =>
        Add(FAudio.stb_vorbis_open_filename(path, out int err, IntPtr.Zero), IntPtr.Zero, err, out vf);

    public static int ov_open_callbacks(IntPtr source, out IntPtr vf, IntPtr initial, IntPtr ibytes, ov_callbacks cb)
    {
        cb.seek_func(source, 0, SeekWhence.SEEK_END);
        int len = (int)cb.tell_func(source);
        cb.seek_func(source, 0, SeekWhence.SEEK_SET);
        IntPtr data = Marshal.AllocHGlobal(len);
        int got = 0;
        while (got < len)
        {
            int n = (int)cb.read_func(data + got, (IntPtr)1, (IntPtr)(len - got), source);
            if (n <= 0) break;
            got += n;
        }
        return Add(FAudio.stb_vorbis_open_memory(data, got, out int err, IntPtr.Zero), data, err, out vf);
    }

    public static vorbis_info ov_info(IntPtr vf, int link)
    {
        var i = FAudio.stb_vorbis_get_info(vf);
        return new vorbis_info { channels = i.channels, rate = i.sample_rate };
    }

    public static unsafe long ov_read(IntPtr vf, IntPtr buffer, int length, int bigendian, int word, int sgned, out int section)
    {
        section = 0;
        File f = Get(vf);
        if (f == null) return 0;
        int floats = length / 2 / f.Channels * f.Channels;
        if (f.Temp == null || f.Temp.Length < floats) f.Temp = new float[floats];
        int samples = FAudio.stb_vorbis_get_samples_float_interleaved(vf, f.Channels, f.Temp, floats) * f.Channels;
        short* o = (short*)buffer;
        for (int i = 0; i < samples; i++) o[i] = (short)(Math.Clamp(f.Temp[i], -1f, 1f) * 32767f);
        return samples * 2L;
    }

    public static int ov_time_seek(IntPtr vf, double s)
    {
        if (s <= 0) return FAudio.stb_vorbis_seek_start(vf) != 0 ? 0 : -1;
        return FAudio.stb_vorbis_seek(vf, (uint)(s * FAudio.stb_vorbis_get_info(vf).sample_rate)) != 0 ? 0 : -1;
    }

    public static int ov_clear(ref IntPtr vf)
    {
        File f;
        lock (files) if (!files.Remove(vf, out f)) { vf = IntPtr.Zero; return 0; }
        FAudio.stb_vorbis_close(f.Stb);
        if (f.Data != IntPtr.Zero) Marshal.FreeHGlobal(f.Data);
        vf = IntPtr.Zero;
        return 0;
    }
}
