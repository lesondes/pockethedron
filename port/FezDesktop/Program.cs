using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;

// FezDesktop <gameDir> <patchedDir> <userDir> [--patch-only] [--fx grade=1,bloom=1,shafts=1,palette=0,crt=1,grain=1,night=1,speed=100] [fez args]
static class Host
{
    [STAThread]
    static int Main(string[] a)
    {
        string game = Path.GetFullPath(a[0]), patched = Path.GetFullPath(a[1]), user = Path.GetFullPath(a[2]);
        Patcher.Patch(game, typeof(FezShims.Glue).Assembly.Location, patched, Console.WriteLine);
        if (a.Contains("--patch-only")) return 0;
        int fx = Array.IndexOf(a, "--fx");
        if (fx > 0)
        {
            foreach (var kv in a[fx + 1].Split(',').Select(x => x.Split('=')))
                if (kv.Length == 2 && int.TryParse(kv[1], out int v)) FezShims.Fx.Set("fx" + kv[0], v);
            a = a.Where((_, i) => i != fx && i != fx + 1).ToArray();
        }

        Directory.CreateDirectory(user);
        Environment.SetEnvironmentVariable("XDG_DATA_HOME", user);
        Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", Path.Combine(user, "config"));
        AppContext.SetData("APP_CONTEXT_BASE_DIRECTORY", game + Path.DirectorySeparatorChar);
        Environment.CurrentDirectory = game;
        AssemblyLoadContext.Default.Resolving += (c, n) => { string p = Path.Combine(patched, n.Name + ".dll"); return File.Exists(p) ? c.LoadFromAssemblyPath(p) : null; };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Console.WriteLine("UNHANDLED " + e.ExceptionObject);
        // Windowed 1280x720 for PC tests.
        var sm = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(patched, "FezEngine.dll")).GetType("FezEngine.Tools.SettingsManager", true);
        sm.GetMethod("InitializeSettings").Invoke(null, null);
        object st = sm.GetField("Settings").GetValue(null);
        void Set(string n, object v) { var p = st.GetType().GetProperty(n); p.SetValue(st, p.PropertyType.IsEnum ? Enum.Parse(p.PropertyType, (string)v) : v); }
        Set("ScreenMode", "Windowed"); bool tall = a.Contains("--portrait"); int big = a.Contains("--big") ? 2 : 1; Set("Width", big * (tall ? 720 : 1560)); Set("Height", big * (tall ? 1560 : 720)); Set("PauseOnLostFocus", false);
        sm.GetMethod("Save").Invoke(null, null);
        var fez = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(patched, "FEZ.dll"));
        int sw = Array.IndexOf(a, "--sweep"); // --sweep part parts start : load and rotate every level
        if (sw > 0)
        {
            fez.GetType("FezGame.Fez").GetField("SkipIntro").SetValue(null, true);
            int part = int.Parse(a[sw + 1]), parts = int.Parse(a[sw + 2]), start = int.Parse(a[sw + 3]);
            var t = new System.Threading.Thread(() => Sweep.Run(fez, sm.Assembly, part, parts, start)) { IsBackground = true };
            t.Start();
            a = a.Take(3).ToArray();
        }
        int tt = Array.IndexOf(a, "--touch");
        if (tt > 0)
        {
            FezShims.Touch.Enabled = true; string script = a[tt + 1]; a = a.Take(3).ToArray();
            new System.Threading.Thread(() => TouchTest.Run(script)) { IsBackground = true }.Start();
        }
        fez.GetType("FezGame.Program", true).GetMethod("Main", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { a.Skip(3).ToArray() });
        if (tt > 0) Environment.Exit(6);
        if (sw > 0) Environment.Exit(3); // game loop ended before the sweep did
        return 0;
    }
}
