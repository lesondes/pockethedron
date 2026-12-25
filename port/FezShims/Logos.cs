using System;
using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace FezShims
{
    /// Fez shapes its startup logos once, for the screen it starts on. A phone can turn after that, which stretched them.
    /// These calls, added by the patcher, shape them again for the picture as it is now.
    public static class Logos
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static float w, h, scale; static bool failed; // scale: pixels for each pixel of Fez's 1280x720 design

        static object Get(object o, string name)
        {
            for (var t = o?.GetType(); t != null; t = t.BaseType)
                if (t.GetField(name, Any | BindingFlags.DeclaredOnly) is { } f) return f.GetValue(o);
                else if (t.GetProperty(name, Any | BindingFlags.DeclaredOnly) is { } p) return p.GetValue(o);
            return null;
        }
        static void Set(object o, string name, object value) => o.GetType().GetProperty(name, Any).SetValue(o, value);
        /// 'units' is the height of the picture in the mesh's own units.
        static void Shape(object mesh, float units)
        {
            if (Get(mesh, "Effect") is { } fx) Set(fx, "ForcedProjectionMatrix", Matrix.CreateOrthographic(units * w / h, units, 0.1f, 100f));
        }

        /// Start of Intro.Draw.
        public static void BeforeIntro(DrawableGameComponent intro)
        {
            var vp = intro.GraphicsDevice.Viewport; w = vp.Width; h = vp.Height;
            scale = Math.Min(h / 720f, w / 900f);
            if (failed) return;
            try
            {
                Shape(Get(intro, "TrixelPlanes"), 2 * h / (720 * scale));
                Shape(Get(intro, "TrialMesh"), 5);
                Shape(Get(intro, "SaveIndicatorMesh"), 14);
                if (Get(Get(intro, "PolytronLogo"), "LogoMesh") is { } p)
                {
                    Set(p, "Position", new Vector3(-0.1975f * 1280 * scale / w, -0.25f * 720 * scale / h, 0));
                    Set(p, "Scale", new Vector3(500 * scale / w, 500 * scale / h, 1));
                }
            }
            catch (Exception e) { failed = true; Glue.LogSink("[Logos] off: " + e); }
        }

        /// Fez picks normal or double size pictures when it loads them, so the picture's own width says which this is.
        static void Draw(SpriteBatch sb, Texture2D t, float x, float y, float k, Color c)
        {
            sb.End(); sb.Begin(SpriteSortMode.Deferred, BlendState.NonPremultiplied, SamplerState.LinearClamp, null, RasterizerState.CullCounterClockwise);
            sb.Draw(t, new Vector2((float)Math.Round(x - t.Width * k / 2), (float)Math.Round(y)), null, c, 0, Vector2.Zero, k, SpriteEffects.None, 0);
        }
        static float Fit(Texture2D t) => scale * 512 / t.Width; // 512 wide, or 1024 for large screens

        // These replace SpriteBatch.Draw(texture, position, color) for the three pictures.
        public static void PolytronText(SpriteBatch sb, Texture2D t, Vector2 own, Color c) => Draw(sb, t, w / 2, h / 2 + 120 * scale, Fit(t), c);
        public static void TrixelEngineText(SpriteBatch sb, Texture2D t, Vector2 own, Color c)
        {
            float k = Fit(t); Draw(sb, t, w / 2, h / 2 - 160 * scale - t.Height * k / 2, k, c);
        }
        public static void TrapdoorLogo(SpriteBatch sb, Texture2D t, Vector2 own, Color c)
        {
            float k = Math.Min(1, 0.8f * w / t.Width); Draw(sb, t, w / 2, h / 2 - t.Height * k / 2, k, c);
        }
    }
}
