using System;
using System.Threading;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using Android.Widget;
using Uri = Android.Net.Uri;

namespace FezAndroid
{
    [Activity(Name = "com.lesondes.pockethedron.LauncherActivity", Label = "PocketHedron", MainLauncher = true, Exported = true, Theme = "@android:style/Theme.DeviceDefault.NoActionBar",
        ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden | ConfigChanges.Navigation | ConfigChanges.SmallestScreenSize)]
    public class LauncherActivity : Activity
    {
        const int Folder = 1, Zip = 2, SavesOut = 3, SavesIn = 4;
        LinearLayout root; bool busy;

        protected override void OnCreate(Bundle state) { base.OnCreate(state); Show(null); }

        void Show(string message)
        {
            root = new LinearLayout(this) { Orientation = Orientation.Vertical }; int p = Ui.Dp(this, 20); root.SetPadding(p, p, p, p);
            root.SetGravity(GravityFlags.CenterHorizontal);
            void Add(View v, int top = 10) => root.AddView(v, new LinearLayout.LayoutParams(Math.Min(Ui.Dp(this, 480), Resources.DisplayMetrics.WidthPixels - 2 * p), ViewGroup.LayoutParams.WrapContent) { TopMargin = Ui.Dp(this, top) });
            void Note(string s, Android.Graphics.Color col, float size = 14) { var t = Ui.Text(this, s, size, col); t.Gravity = GravityFlags.Center; Add(t); }

            Note("POCKETHEDRON", Ui.Gold, 30); Note("Heavy is the fez.", Ui.Cream, 14);
            Note("v" + PackageManager.GetPackageInfo(PackageName, 0).VersionName + "  unofficial player for your own copy of FEZ", Ui.Cream, 12);
            if (message != null) Note(message, Ui.Gold);
            bool ready = Installer.HasGame(this);
            if (ready) Add(Ui.Button(this, "PLAY", Play, true), 18);
            else Note("Copy your FEZ folder from Steam to this phone, as a folder or a zip, then choose it here.", Ui.Cream);
            Add(Ui.Button(this, ready ? "IMPORT FEZ AGAIN (FOLDER)" : "CHOOSE FEZ FOLDER", () => Pick(Folder)), 18);
            Add(Ui.Button(this, ready ? "IMPORT FEZ AGAIN (ZIP)" : "CHOOSE FEZ ZIP", () => Pick(Zip)));
            if (ready)
            {
                Add(Ui.Button(this, "COPY SAVES TO A FOLDER", () => Pick(SavesOut)));
                Add(Ui.Button(this, "LOAD SAVES FROM A FOLDER", () => Pick(SavesIn)));
            }
            Add(SettingsPanel.Build(this, null), 18);
            var scroll = new ScrollView(this); scroll.SetBackgroundColor(Ui.Sky); scroll.SetFitsSystemWindows(true); scroll.AddView(root); SetContentView(scroll);
        }

        void Pick(int what)
        {
            if (busy) return;
            var i = new Intent(what == Zip ? Intent.ActionOpenDocument : Intent.ActionOpenDocumentTree);
            if (what == Zip) { i.AddCategory(Intent.CategoryOpenable); i.SetType("*/*"); }
            StartActivityForResult(i, what);
        }

        protected override void OnActivityResult(int request, Result result, Intent data)
        {
            base.OnActivityResult(request, result, data);
            Uri uri = data?.Data; if (result != Result.Ok || uri == null) return;
            Work(x =>
            {
                switch (request)
                {
                    case Folder: x.ImportFolder(uri); x.Patch(); return "FEZ is ready.";
                    case Zip: x.ImportZip(uri); x.Patch(); return "FEZ is ready.";
                    case SavesOut: return $"Copied {x.ExportSaves(uri)} save(s).";
                    default: return $"Loaded {x.ImportSaves(uri)} save(s). The old ones were backed up.";
                }
            }, null);
        }

        void Play()
        {
            if (busy) return;
            if (Installer.IsPatched(this)) StartGame();
            else Work(x => { x.Patch(); return null; }, StartGame);
        }
        void StartGame() => StartActivity(new Intent(this, typeof(GameActivity)).PutExtra("driver", Intent?.GetStringExtra("driver") ?? ""));

        void Work(Func<Installer, string> job, Action then)
        {
            busy = true; Window.AddFlags(WindowManagerFlags.KeepScreenOn);
            var box = new LinearLayout(this) { Orientation = Orientation.Vertical }; box.SetGravity(GravityFlags.Center); box.SetBackgroundColor(Ui.Sky);
            var text = Ui.Text(this, "Working...", 18, Ui.Cream); text.Gravity = GravityFlags.Center;
            var bar = new ProgressBar(this, null, Android.Resource.Attribute.ProgressBarStyleHorizontal) { Max = 1000, Indeterminate = true };
            box.AddView(text); box.AddView(bar, new LinearLayout.LayoutParams(Ui.Dp(this, 280), ViewGroup.LayoutParams.WrapContent) { TopMargin = Ui.Dp(this, 16) }); SetContentView(box);
            int shown = -2;
            var x = new Installer(this, (s, f) =>
            {
                int v = f < 0 ? -1 : (int)(f * 1000); if (v == shown && v >= 0) return; shown = v;
                RunOnUiThread(() => { text.Text = s; bar.Indeterminate = v < 0; if (v >= 0) bar.Progress = v; });
            });
            new Thread(() =>
            {
                string msg; bool ok = false;
                try { msg = job(x); ok = true; }
                catch (InstallException e) { msg = e.Message; }
                catch (Exception e) { Android.Util.Log.Error("PocketHedron", e.ToString()); msg = "That did not work: " + e.Message; }
                RunOnUiThread(() => { busy = false; Window.ClearFlags(WindowManagerFlags.KeepScreenOn); Show(msg); if (ok) then?.Invoke(); });
            }).Start();
        }
    }
}
