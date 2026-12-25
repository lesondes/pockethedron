using System;
using System.Threading;
using T = FezShims.Touch;

/// Plays a scripted set of finger gestures: "tap x y", "drag x1 y1 x2 y2 ms", "hold x y ms", "wait ms", "say text". Separated by ';'.
static class TouchTest
{
    public static void Run(string script)
    {
        ulong id = 1; T.ForceActive = true;
        foreach (string line in script.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var p = line.Split(' '); float F(int i) => float.Parse(p[i]);
            ulong me = id++;
            Console.WriteLine("GESTURE " + line);
            switch (p[0])
            {
                case "until": // until <mode> [seconds after that]
                    for (int i = 0; i < 400 && T.State != p[1]; i++) Thread.Sleep(50);
                    if (T.State != p[1]) { Console.WriteLine("TIMEOUT, state is " + T.State); Environment.Exit(5); }
                    if (p.Length > 2) Thread.Sleep((int)(F(2) * 1000)); break;
                case "start": // tap through logos and title
                    for (int i = 0; i < 25 && T.State != "Menu"; i++) { T.Inject(0, me + 1000u + (ulong)i, 0.5f, 0.3f); Thread.Sleep(60); T.Inject(2, me + 1000u + (ulong)i, 0.5f, 0.3f); Thread.Sleep(900); }
                    Thread.Sleep(2000); break;
                case "set": { string c = System.IO.Path.GetTempFileName(); System.IO.File.WriteAllText(c, p[1].Replace(',', '\n')); T.LoadConfig(c); System.IO.File.Delete(c); }; break;
                case "turn": T.TestSize = new Microsoft.Xna.Framework.Point((int)F(1), (int)F(2)); break;
                case "tilt": FezShims.Tilt.SetEye(F(1), F(2)); Thread.Sleep(400); break;
                case "canrotate": Sweep.CanRotate(); break;
                case "level": Sweep.Jump(p[1]); break;
                case "wait": Thread.Sleep((int)F(1)); break;
                case "tap": T.Inject(0, me, F(1), F(2)); Thread.Sleep(60); T.Inject(2, me, F(1), F(2)); break;
                case "hold": T.Inject(0, me, F(1), F(2)); Thread.Sleep((int)F(3)); T.Inject(2, me, F(1), F(2)); break;
                case "shot": FezShims.Touch.Shot = p[1]; Thread.Sleep(400); break;
                case "drag":
                    T.Inject(0, me, F(1), F(2)); int n = Math.Max(5, (int)F(5) / 16);
                    for (int i = 1; i <= n; i++) { Thread.Sleep(16); T.Inject(1, me, F(1) + (F(3) - F(1)) * i / n, F(2) + (F(4) - F(2)) * i / n); }
                    T.Inject(2, me, F(3), F(4)); break;
            }
        }
        Console.WriteLine("TOUCH DONE");
        Environment.Exit(0);
    }
}
