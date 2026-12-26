using System;
using System.IO;
using System.Linq;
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
            Back(null);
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
            Add(Ui.Button(this, "OPEN SOURCE LICENCES", ShowLicences), 18);
            var scroll = new ScrollView(this); scroll.SetBackgroundColor(Ui.Sky); scroll.SetFitsSystemWindows(true); scroll.AddView(root); SetContentView(scroll);
        }

        /// The licence texts of the open source parts inside the APK (assets/licenses, see licenses/README.md).
        /// MIT and Ms-PL ask for their notices in every copy, so the app carries them and shows them here.
        void ShowLicences()
        {
            if (busy) return;
            var list = new LinearLayout(this) { Orientation = Orientation.Vertical }; int p = Ui.Dp(this, 20); list.SetPadding(p, p, p, p);
            void Add(View v, int top) => list.AddView(v, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { TopMargin = Ui.Dp(this, top) });
            Add(Ui.Button(this, "BACK", () => Show(null)), 0);
            Add(Ui.Text(this, "OPEN SOURCE LICENCES", 20, Ui.Gold), 18);
            Add(Ui.Text(this, "PocketHedron is built on the open source software below. Several of their licences ask that these notices come with every copy of the app, so each one is shown here in full.", 13, Ui.Cream), 10);
            var names = (Assets.List("licenses") ?? Array.Empty<string>()).OrderBy(n => n.StartsWith("PocketHedron") ? 0 : 1).ThenBy(n => n, StringComparer.OrdinalIgnoreCase);
            foreach (string name in names)
            {
                Add(Ui.Text(this, Path.GetFileNameWithoutExtension(name), 15, Ui.Gold), 22);
                using var r = new StreamReader(Assets.Open("licenses/" + name));
                var body = new TextView(this) { Text = r.ReadToEnd(), Typeface = Android.Graphics.Typeface.Monospace, TextSize = 11 };
                body.SetTextColor(Ui.Cream); body.SetTextIsSelectable(true); Add(body, 6);
            }
            Add(Ui.Button(this, "BACK", () => Show(null)), 22);
            var scroll = new ScrollView(this); scroll.SetBackgroundColor(Ui.Sky); scroll.SetFitsSystemWindows(true); scroll.AddView(list); SetContentView(scroll);
            Back(() => Show(null));
        }

        // The phone's back gesture leaves the licence page instead of closing the app.
        Action back; BackCallback backCallback;
        void Back(Action action)
        {
            back = action;
            if (!OperatingSystem.IsAndroidVersionAtLeast(33)) return;
            if (action != null && backCallback == null) OnBackInvokedDispatcher.RegisterOnBackInvokedCallback(0, backCallback = new BackCallback(() => back?.Invoke()));
            else if (action == null && backCallback != null) { OnBackInvokedDispatcher.UnregisterOnBackInvokedCallback(backCallback); backCallback = null; }
        }
#pragma warning disable CA1422, CS0672 // phones that don't use the callback above call this instead
        public override void OnBackPressed() { if (back != null) back(); else base.OnBackPressed(); }
#pragma warning restore CA1422, CS0672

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

    sealed class BackCallback : Java.Lang.Object, Android.Window.IOnBackInvokedCallback
    {
        readonly Action action;
        public BackCallback(Action a) { action = a; }
        public void OnBackInvoked() => action();
    }
}
