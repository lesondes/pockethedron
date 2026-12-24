using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;

/// Regression test: drives Fez's own level loader through every level and rotates the view in each.
static class Sweep
{
    static object Prop(object o, string name, object value = null)
    {
        var p = o.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (value == null) return p.GetValue(o);
        p.SetValue(o, value); return null;
    }

    /// Loads one level the way a door does.
    public static void Jump(string name)
    {
        var game = FezShims.Touch.Game; var fez = game.GetType().Assembly;
        object gs = game.Services.GetService(fez.GetType("FezGame.Services.IGameStateManager")), lm = game.Services.GetService(fez.GetType("FezGame.Services.IGameLevelManager"));
        Prop(gs, "Loading", true); Thread.Sleep(60);
        lm.GetType().GetMethod("ChangeLevel", new[] { typeof(string) }).Invoke(lm, new object[] { name });
        Prop(gs, "ScheduleLoadEnd", true); Thread.Sleep(1200);
    }

    public static void CanRotate()
    {
        var game = FezShims.Touch.Game;
        object player = game.Services.GetService(game.GetType().Assembly.GetType("FezGame.Services.IPlayerManager"));
        Prop(player, "CanRotate", true); Prop(player, "HideFez", false);
        object save = Prop(game.Services.GetService(game.GetType().Assembly.GetType("FezGame.Services.IGameStateManager")), "SaveData");
        save.GetType().GetField("CanOpenMap").SetValue(save, true);
    }

    public static void Run(Assembly fez, Assembly engine, int part, int parts, int start)
    {
        try
        {
            Type T(string n) => fez.GetType(n) ?? engine.GetType(n, true);
            var get = T("FezEngine.Tools.ServiceHelper").GetMethods().Single(m => m.Name == "Get" && !m.IsGenericMethod);
            object Svc(string n) => get.Invoke(null, new object[] { T(n) });
            Thread.Sleep(9000);
            object gs = Svc("FezGame.Services.IGameStateManager"), lm = Svc("FezGame.Services.IGameLevelManager"), cam = Svc("FezGame.Services.IGameCameraManager");
            var change = lm.GetType().GetMethod("ChangeLevel", new[] { typeof(string) });
            var vp = T("FezEngine.Viewpoint");
            var rotate = cam.GetType().GetMethod("ChangeViewpoint", new[] { vp, typeof(float) });
            var schedule = T("FezEngine.Tools.DrawActionScheduler").GetMethod("Schedule");
            var names = ((IEnumerable<string>)T("FezEngine.Tools.MemoryContentManager").GetProperty("AssetNames").GetValue(null))
                .Where(x => x.StartsWith("levels\\")).Select(x => x.Substring(7).ToUpperInvariant()).OrderBy(x => x, StringComparer.Ordinal).ToList();
            Console.WriteLine($"SWEEP levels={names.Count}");
            for (int i = start; i < names.Count; i++)
            {
                if (i % parts != part) continue;
                Console.WriteLine($"SWEEP {i} {names[i]}");
                Prop(gs, "Loading", true); Thread.Sleep(60);
                try { change.Invoke(lm, new object[] { names[i] }); }
                catch (TargetInvocationException e) { Console.WriteLine($"LOADFAIL {names[i]} {e.InnerException}"); }
                Prop(gs, "ScheduleLoadEnd", true); Thread.Sleep(350);
                foreach (string v in new[] { "Right", "Back", "Left", "Front" })
                {
                    object view = Enum.Parse(vp, v);
                    schedule.Invoke(null, new object[] { (Action)(() => rotate.Invoke(cam, new[] { view, 0.4f })) });
                    Thread.Sleep(170);
                }
                Console.WriteLine($"OK {i} {names[i]}");
            }
            Console.WriteLine("SWEEP DONE");
            Environment.Exit(0);
        }
        catch (Exception e) { Console.WriteLine("SWEEPERR " + e); Environment.Exit(4); }
    }
}
