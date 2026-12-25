using Android.App;
using Android.Content;
using Android.Hardware;
using Android.Runtime;
using Android.Views;

namespace FezAndroid
{
    /// Feeds the phone's gyroscope to the tilt 3D effect, turned to match how the screen is held.
    sealed class TiltSensor : Java.Lang.Object, ISensorEventListener
    {
        readonly Activity host; readonly SensorManager manager; readonly Sensor gyro; long last; bool on;
        public TiltSensor(Activity a) { host = a; manager = (SensorManager)a.GetSystemService(Context.SensorService); gyro = manager?.GetDefaultSensor(SensorType.Gyroscope); }
        public static bool Exists(Context c) => ((SensorManager)c.GetSystemService(Context.SensorService))?.GetDefaultSensor(SensorType.Gyroscope) != null;

        public void Run(bool want)
        {
            if (gyro == null || want == on) return;
            on = want; last = 0; FezShims.Tilt.Reset();
            if (want) manager.RegisterListener(this, gyro, SensorDelay.Game); else manager.UnregisterListener(this);
        }

        public void OnAccuracyChanged(Sensor s, [GeneratedEnum] SensorStatus a) { }
        public void OnSensorChanged(SensorEvent e)
        {
            float x = e.Values[0], y = e.Values[1], dt = last == 0 ? 0 : (e.Timestamp - last) / 1e9f; last = e.Timestamp;
#pragma warning disable CA1422 // the replacement needs Android 11
            var r = host.WindowManager.DefaultDisplay.Rotation;
#pragma warning restore CA1422
            var (right, up) = r switch { SurfaceOrientation.Rotation90 => (-y, x), SurfaceOrientation.Rotation180 => (-x, -y), SurfaceOrientation.Rotation270 => (y, -x), _ => (x, y) };
            FezShims.Tilt.Gyro(right, up, dt);
        }
    }

    /// Tells the touch layer how much of each edge the camera hole takes.
    sealed class CutoutListener : Java.Lang.Object, View.IOnApplyWindowInsetsListener
    {
        public WindowInsets OnApplyWindowInsets(View v, WindowInsets insets)
        {
            if (System.OperatingSystem.IsAndroidVersionAtLeast(28))
            {
                var c = insets.DisplayCutout;
                FezShims.Touch.SafeArea = c == null ? default : new Microsoft.Xna.Framework.Vector4(c.SafeInsetLeft, c.SafeInsetTop, c.SafeInsetRight, c.SafeInsetBottom);
            }
            return v.OnApplyWindowInsets(insets);
        }
    }
}
