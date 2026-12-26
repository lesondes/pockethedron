using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using Android.App;
using Android.Content.PM;
using Android.Util;
using Org.Libsdl.App;

namespace FezAndroid
{
    /// Runs the game, in its own process because Fez and FNA keep static state. Started by LauncherActivity.
    [Activity(Name = "com.lesondes.pockethedron.GameActivity", Label = "PocketHedron", Process = ":game", Exported = false,
        Theme = "@android:style/Theme.Black.NoTitleBar.Fullscreen",
        HardwareAccelerated = true,
        ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.Keyboard
            | ConfigChanges.KeyboardHidden | ConfigChanges.Navigation | ConfigChanges.UiMode | ConfigChanges.Density | ConfigChanges.SmallestScreenSize)]
    public class GameActivity : SDLActivity
    {
        const string Tag = "PocketHedron";

        protected override string[] GetLibraries() => new[] { "SDL3" };

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (IsFinishing) Android.OS.Process.KillProcess(Android.OS.Process.MyPid());
        }

        protected override void OnCreate(Android.OS.Bundle state)
        {
            FezShims.Touch.LoadConfig(Prefs.PathOf(this));
            RequestedOrientation = Prefs.Orientation(this);
            // Draw behind the camera cutout, so the picture really fills the screen.
            if (OperatingSystem.IsAndroidVersionAtLeast(28)) Window.Attributes.LayoutInDisplayCutoutMode = Android.Views.LayoutInDisplayCutoutMode.ShortEdges;
            tilt = new TiltSensor(this);
            base.OnCreate(state);
            Window.DecorView.SetOnApplyWindowInsetsListener(new CutoutListener());
        }

        TiltSensor tilt;
        protected override void OnResume() { base.OnResume(); tilt?.Run(FezShims.Tilt.On); }
        protected override void OnPause() { tilt?.Run(false); base.OnPause(); }

        // SDL picks an orientation from its window; the player's setting decides instead.
        public override void SetOrientationBis(int w, int h, bool resizable, string hint) => ApplyOrientation();

        bool hold;
        void ApplyOrientation() => RequestedOrientation = hold ? ScreenOrientation.Locked : Prefs.Orientation(this);

        void ShowSettings() => RunOnUiThread(() =>
        {
            var scroll = new Android.Widget.ScrollView(this); scroll.AddView(SettingsPanel.Build(this, () =>
            {
                FezShims.Touch.LoadConfig(Prefs.PathOf(this));
                ApplyOrientation(); tilt?.Run(FezShims.Tilt.On);
            }));
            var d = new Dialog(this, Android.Resource.Style.ThemeDeviceDefaultDialogNoActionBar);
            d.SetContentView(scroll); d.Show();
        });

        // Called by SDL on its own thread once the surface exists.
        protected override void Main()
        {
            try { Run(); }
            catch (Exception e) { Log.Error(Tag, e.ToString()); throw; }
        }

        void Run()
        {
            string files = FilesDir.AbsolutePath, game = Path.Combine(files, "game"), patched = Path.Combine(files, "patched"), user = Path.Combine(files, "user");
            FezShims.Glue.LogSink = m => Log.Info(Tag, m);
#if DEBUG
            // Test builds only: the launcher is open to other apps, so a release build never takes a graphics driver from outside.
            string driver = Intent?.GetStringExtra("driver");
            if (!string.IsNullOrEmpty(driver)) SDL3.SDL.SDL_SetHint("FNA3D_FORCE_DRIVER", driver);
#endif
            SDL3.SDL.SDL_SetHint("SDL_TOUCH_MOUSE_EVENTS", "0"); // the touch layer does its own menu taps
            SDL3.SDL.SDL_SetHint("SDL_ANDROID_TRAP_BACK_BUTTON", "1");
            FezShims.Touch.Enabled = FezShims.Touch.FollowScreen = true;
            FezShims.Touch.OpenSettings = ShowSettings;
            FezShims.Touch.HoldOrientation = on => RunOnUiThread(() => { hold = on; ApplyOrientation(); });
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;

            Directory.CreateDirectory(user);
            System.Environment.SetEnvironmentVariable("XDG_DATA_HOME", user);
            System.Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", Path.Combine(user, "config"));
            AppContext.SetData("APP_CONTEXT_BASE_DIRECTORY", game + "/");
            System.Environment.CurrentDirectory = game;

            AssemblyLoadContext.Default.Resolving += (c, n) =>
            {
                string p = Path.Combine(patched, n.Name + ".dll");
                return File.Exists(p) ? c.LoadFromAssemblyPath(p) : null;
            };
            var fez = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(patched, "FEZ.dll"));
            Log.Info(Tag, "Starting " + fez.FullName);
            fez.GetType("FezGame.Program", true).GetMethod("Main", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { Array.Empty<string>() });
        }
    }
}
