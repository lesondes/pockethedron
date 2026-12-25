using System;
using System.Collections;
using System.Reflection;
using Microsoft.Xna.Framework;

namespace FezShims
{
    /// Tilt 3D: the screen acts like a window. The level stays put and the sky behind it slides as the phone tilts,
    /// the furthest layers most. FezPatcher calls AfterLayers from the game's sky drawing.
    public static class Tilt
    {
        /// 0 off, 1 low, 2 medium, 3 high.
        public static int Level = 2;
        public static bool On => Level > 0;

        const float Limit = 0.35f;   // radians of tilt that give the full shift
        const float Recentre = 4f;   // seconds; however the phone is held slowly becomes the middle
        static readonly float[] reach = { 0f, 1f, 2f, 3.5f }; // full shift of the furthest layer, in blocks

        static readonly object gate = new();
        static Vector2 eye, shown;

        /// Turn rate in radians per second around the screen's own right and up axes, over dt seconds.
        public static void Gyro(float aroundRight, float aroundUp, float dt)
        {
            if (!(dt > 0f && dt < 0.25f)) return; // first reading, or a gap
            lock (gate)
            {
                // The eye moves the opposite way in the phone's own frame.
                eye = (eye + new Vector2(-aroundUp, aroundRight) * dt) * (float)Math.Exp(-dt / Recentre);
                if (eye.Length() > Limit) eye *= Limit / eye.Length();
            }
        }
        public static void Reset() { lock (gate) eye = Vector2.Zero; }

        /// Test hook: where the eye is, -1 to 1 each way.
        public static void SetEye(float x, float y) { lock (gate) eye = new Vector2(x, y) * Limit; }

        static long last;
        static Vector2 Smooth()
        {
            long now = System.Diagnostics.Stopwatch.GetTimestamp();
            float dt = Math.Min(0.1f, (now - last) / (float)System.Diagnostics.Stopwatch.Frequency); last = now;
            Vector2 to; lock (gate) to = On ? eye / Limit : Vector2.Zero;
            return shown = Vector2.Lerp(shown, to, 1f - (float)Math.Exp(-dt / 0.05f));
        }

        #region Moving the layers (by reflection, the shim cannot reference Fez)

        static object owner; static FieldInfo layersField, cloudsField, starsField;
        static Func<object, Vector3> meshPos, meshScale; static Action<object, Vector3> setMeshPos, setGroupPos;
        static Func<object, object> groupsOf; static Func<object, bool?> inFront;
        static Vector3 starsBase, starsSet; static bool broken;

        static Func<object, R> Getter<T, R>(MethodInfo m) { var d = m.CreateDelegate<Func<T, R>>(); return o => d((T)o); }
        static Action<object, Vector3> Setter<T>(MethodInfo m) { var d = m.CreateDelegate<Action<T, Vector3>>(); return (o, v) => d((T)o, v); }
        static object Make(string name, Type[] types, MethodInfo m) => typeof(Tilt).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic).MakeGenericMethod(types).Invoke(null, new object[] { m });

        static void Bind(object sky)
        {
            const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            Type t = sky.GetType(), mesh = t.Assembly.GetType("FezEngine.Structure.Mesh", true), group = t.Assembly.GetType("FezEngine.Structure.Group", true);
            layersField = t.GetField("BgLayers", F); cloudsField = t.GetField("cloudMeshes", F); starsField = t.GetField("stars", F);
            meshPos = (Func<object, Vector3>)Make(nameof(Getter), new[] { mesh, typeof(Vector3) }, mesh.GetProperty("Position").GetGetMethod());
            meshScale = (Func<object, Vector3>)Make(nameof(Getter), new[] { mesh, typeof(Vector3) }, mesh.GetProperty("Scale").GetGetMethod());
            setMeshPos = (Action<object, Vector3>)Make(nameof(Setter), new[] { mesh }, mesh.GetProperty("Position").GetSetMethod());
            setGroupPos = (Action<object, Vector3>)Make(nameof(Setter), new[] { group }, group.GetProperty("Position").GetSetMethod());
            var groups = mesh.GetField("Groups", F); var groupsProp = mesh.GetProperty("Groups", F);
            groupsOf = groups != null ? groups.GetValue : groupsProp.GetValue;
            var top = group.GetProperty("AlwaysOnTop"); inFront = o => top.GetValue(o) as bool?;
            owner = sky;
        }

        /// Called each frame once the game has placed its sky, before it is drawn.
        public static void AfterLayers(object sky)
        {
            if (broken) return;
            try
            {
                Vector2 s = Smooth();
                if (Level == 0 && s.LengthSquared() < 1e-6f) s = shown = Vector2.Zero;
                if (owner != sky) Bind(sky);
                if (!Touch.CameraAxes(out var right, out var up)) return;
                Vector3 full = (right * s.X + up * s.Y) * reach[On ? Level : 1];

                object stars = starsField.GetValue(sky);
                if (stars != null)
                {
                    // The game only places the stars while they show, so remember its own position.
                    Vector3 now = meshPos(stars); if (now != starsSet) starsBase = now;
                    setMeshPos(stars, starsSet = starsBase + full);
                }

                object layers = layersField.GetValue(sky);
                if (layers != null && groupsOf(layers) is IList list && list.Count >= 4)
                {
                    int depth = Math.Max(1, list.Count / 4 - 1); Vector3 scale = meshScale(layers); // four sides per layer, furthest first
                    if (scale.X != 0 && scale.Y != 0 && scale.Z != 0)
                        for (int i = 0; i < list.Count; i++)
                        {
                            float k = inFront(list[i]) == true ? -0.3f : MathHelper.Lerp(0.85f, 0.35f, i / 4 / (float)depth);
                            setGroupPos(list[i], full * k / scale);
                        }
                }

                if (cloudsField.GetValue(sky) is IList clouds)
                    for (int i = 0; i < clouds.Count; i++) setMeshPos(clouds[i], full * (0.7f - 0.4f * i / Math.Max(1, clouds.Count)));
            }
            catch (Exception e) { broken = true; Glue.LogSink("[Tilt] switched off: " + e); }
        }

        #endregion
    }
}
