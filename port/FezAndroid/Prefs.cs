using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Views;
using Android.Widget;

namespace FezAndroid
{
    /// Settings live in a small text file, so the game's own process can read them again at any time.
    static class Prefs
    {
        public static string PathOf(Context c) => System.IO.Path.Combine(c.FilesDir.AbsolutePath, "touch.cfg");
        static readonly Dictionary<string, int> defaults = new() { ["opacity"] = 40, ["landscape"] = 100, ["portrait"] = 100, ["stick"] = 0, ["orient"] = 0, ["tapgo"] = 1, ["invert"] = 0, ["tall"] = 0, ["tilt"] = 2,
            ["fxgrade"] = 0, ["fxbloom"] = 0, ["fxshafts"] = 0, ["fxpalette"] = 0, ["fxcrt"] = 0, ["fxgrain"] = 0, ["fxnight"] = 0, ["fxspeed"] = 100 }; // picture filters: all off by default

        static Dictionary<string, int> Load(Context c)
        {
            var d = new Dictionary<string, int>(defaults);
            if (File.Exists(PathOf(c)))
                foreach (var kv in File.ReadAllLines(PathOf(c)).Select(l => l.Split('=')))
                    if (kv.Length == 2 && int.TryParse(kv[1], out int v))
                        d[kv[0]] = kv[0] is "landscape" or "portrait" && v is >= 0 and <= 2 ? 80 + 20 * v : v; // older builds: small, medium, large
            return d;
        }
        public static int Get(Context c, string key) => Load(c)[key];
        public static void Set(Context c, string key, int value)
        {
            var d = Load(c); d[key] = value;
            File.WriteAllLines(PathOf(c) + ".tmp", d.Select(x => x.Key + "=" + x.Value));
            File.Move(PathOf(c) + ".tmp", PathOf(c), true);
        }
        public static ScreenOrientation Orientation(Context c) => Get(c, "orient") switch
        {
            1 => ScreenOrientation.SensorLandscape, 2 => ScreenOrientation.Portrait, _ => ScreenOrientation.FullSensor
        };
    }

    /// Pixel-ish look shared by the launcher and the in-game settings.
    static class Ui
    {
        public static readonly Color Night = Color.Rgb(34, 24, 58), Sky = Color.Rgb(10, 7, 20), Cream = Color.Rgb(238, 230, 190), Gold = Color.Rgb(255, 215, 80);
        public static int Dp(Context c, float v) => (int)(v * c.Resources.DisplayMetrics.Density);

        public static TextView Text(Context c, string s, float size, Color col)
        {
            var t = new TextView(c) { Text = s, Typeface = Typeface.Create(Typeface.Monospace, TypefaceStyle.Bold) };
            t.SetTextColor(col); t.TextSize = size; return t;
        }
        public static void Paint(TextView b, bool on)
        {
            var d = new GradientDrawable(); d.SetColor(on ? Gold : Night); d.SetStroke(Dp(b.Context, 2), Cream);
            b.Background = d; b.SetTextColor(on ? Night : Cream);
        }
        public static TextView Button(Context c, string s, Action click, bool main = false)
        {
            var b = Text(c, s, main ? 22 : 15, Cream); b.Gravity = GravityFlags.Center; b.Clickable = b.Focusable = true;
            b.SetPadding(Dp(c, 10), Dp(c, main ? 16 : 12), Dp(c, 10), Dp(c, main ? 16 : 12));
            Paint(b, main); b.Click += (_, _) => click(); return b;
        }
    }

    static class SettingsPanel
    {
        public static View Build(Context c, Action changed)
        {
            var root = new LinearLayout(c) { Orientation = Orientation.Vertical };
            root.SetBackgroundColor(Ui.Sky); int p = Ui.Dp(c, 16); root.SetPadding(p, p, p, p);
            void Row(string title, string key, params (string name, int value)[] options)
            {
                var label = Ui.Text(c, title, 14, Ui.Cream); label.SetPadding(0, Ui.Dp(c, 10), 0, Ui.Dp(c, 4)); root.AddView(label);
                LinearLayout row = null; var all = new List<(TextView b, int v)>();
                void Refresh() { int now = Prefs.Get(c, key); foreach (var (b, v) in all) Ui.Paint(b, v == now); }
                int perLine = options.Length > 5 ? (options.Length + 1) / 2 : options.Length;
                foreach (var (name, value) in options)
                {
                    if (all.Count % perLine == 0)
                        root.AddView(row = new LinearLayout(c), new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { TopMargin = all.Count > 0 ? Ui.Dp(c, 4) : 0 });
                    var b = Ui.Button(c, name, () => { Prefs.Set(c, key, value); Refresh(); changed?.Invoke(); });
                    all.Add((b, value));
                    row.AddView(b, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1) { RightMargin = Ui.Dp(c, 4) });
                }
                Refresh();
            }
            Row("TOUCH CONTROL OPACITY (LOWER = MORE SEE-THROUGH)", "opacity", ("5%", 5), ("10%", 10), ("20%", 20), ("30%", 30), ("40%", 40), ("60%", 60), ("80%", 80), ("100%", 100));
            Row("LANDSCAPE CONTROL", "stick", ("D-PAD", 0), ("STICK", 1));
            Row("TOUCH CONTROL SIZE, LANDSCAPE", "landscape", ("50%", 50), ("65%", 65), ("80%", 80), ("100%", 100), ("120%", 120));
            Row("TOUCH CONTROL SIZE, PORTRAIT", "portrait", ("50%", 50), ("65%", 65), ("80%", 80), ("100%", 100), ("120%", 120));
            Row("SCREEN", "orient", ("AUTO", 0), ("LANDSCAPE", 1), ("PORTRAIT", 2));
            Row("PORTRAIT PICTURE", "tall", ("16:9 BOX", 0), ("FULL SCREEN", 1));
            if (TiltSensor.Exists(c)) Row("TILT 3D", "tilt", ("OFF", 0), ("LOW", 1), ("MEDIUM", 2), ("HIGH", 3));
            Row("TAP TO GO", "tapgo", ("ON", 1), ("OFF", 0));
            Row("SWIPE TO ROTATE", "invert", ("NORMAL", 0), ("REVERSED", 1));
            // Picture filters (FezShims/Fx.cs). Off leaves the game's own look untouched.
            Row("PICTURE COLOUR", "fxgrade", ("OFF", 0), ("WARM", 1), ("COOL", 2), ("VIVID", 3), ("FADED", 4), ("RETRO WAVE", 5));
            Row("BLOOM", "fxbloom", ("OFF", 0), ("LOW", 1), ("HIGH", 2));
            Row("LIGHT SHAFTS", "fxshafts", ("OFF", 0), ("SOFT", 1), ("STRONG", 2));
            Row("RETRO PALETTE", "fxpalette", ("OFF", 0), ("POCKET GREEN", 1), ("CGA", 2), ("SUNSET", 3), ("GREY", 4));
            Row("CRT SCREEN", "fxcrt", ("OFF", 0), ("SOFT", 1), ("STRONG", 2));
            Row("FILM GRAIN", "fxgrain", ("OFF", 0), ("LOW", 1), ("MEDIUM", 2), ("HIGH", 3));
            Row("DAY AND NIGHT LOOK", "fxnight", ("OFF", 0), ("GENTLE", 1), ("DEEP", 2));
            Row("DAY CYCLE SPEED", "fxspeed", ("HALF", 50), ("NORMAL", 100), ("DOUBLE", 200));
            return root;
        }
    }
}
