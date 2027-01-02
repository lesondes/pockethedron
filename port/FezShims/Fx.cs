using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace FezShims
{
    /// Picture filters: colour grade, bloom, light shafts, retro palette, CRT and film grain, plus the day and night look.
    /// Every one is off by default, and with all of them off nothing here runs, so the game draws exactly as before.
    ///
    /// When a filter is on, FezPatcher's redirected calls make the game draw into a texture the size of the screen
    /// (the "scene") wherever it would have drawn to the screen. Present then runs the filters from the scene onto the
    /// screen, before the touch controls are drawn on top. The shaders are in Fx/*.psasm, built by tools/fx/build_fx.py.
    public static class Fx
    {
        // Player settings (touch.cfg keys fxgrade, fxbloom, fxshafts, fxpalette, fxcrt, fxgrain, fxnight, fxspeed). 0 is off.
        public static int Grade, Bloom, Shafts, Palette, Crt, Grain, Night; public static int Speed = 100;
        static bool On => !broken && (Grade > 0 || Bloom > 0 || Shafts > 0 || Palette > 0 || Crt > 0 || Grain > 0 || Night > 0);

        public static void Set(string key, int v)
        {
            switch (key)
            {
                case "fxgrade": Grade = Math.Clamp(v, 0, Grades.Length); break;
                case "fxbloom": Bloom = Math.Clamp(v, 0, 2); break;
                case "fxshafts": Shafts = Math.Clamp(v, 0, 2); break;
                case "fxpalette": Palette = Math.Clamp(v, 0, Palettes.Length); break;
                case "fxcrt": Crt = Math.Clamp(v, 0, 2); break;
                case "fxgrain": Grain = Math.Clamp(v, 0, 3); break;
                case "fxnight": Night = Math.Clamp(v, 0, 2); break;
                case "fxspeed": Speed = v is 50 or 200 ? v : 100; break;
            }
        }

        #region Looks

        // Colour grades: gain and lift per channel, then saturation and contrast.
        record struct Look(Vector3 Gain, Vector3 Lift, float Saturation, float Contrast);
        static readonly Look Neutral = new(Vector3.One, Vector3.Zero, 1, 1);
        static readonly Look[] Grades =
        {
            new(new(1.08f, 1.00f, 0.88f), new(0.02f, 0.01f, 0.00f), 1.10f, 1.05f), // 1 warm: late afternoon light
            new(new(0.90f, 0.98f, 1.10f), new(0.00f, 0.01f, 0.03f), 0.90f, 1.05f), // 2 cool: moonlit
            new(new(1.00f, 1.00f, 1.00f), new(0.00f, 0.00f, 0.00f), 1.35f, 1.12f), // 3 vivid
            new(new(0.95f, 0.93f, 0.85f), new(0.06f, 0.05f, 0.04f), 0.70f, 0.90f), // 4 faded: an old photo
            new(new(1.05f, 0.85f, 1.12f), new(0.05f, 0.00f, 0.07f), 1.20f, 1.10f), // 5 retro wave: purple and teal
        };

        // Palettes, darkest colour first. Brightness picks the colour, with ordered dithering between steps.
        static readonly Color[][] Palettes =
        {
            new Color[] { new(15, 56, 15), new(48, 98, 48), new(139, 172, 15), new(155, 188, 15) },                 // 1 Game Boy greens
            new Color[] { new(0, 0, 0), new(255, 85, 255), new(85, 255, 255), new(255, 255, 255) },                  // 2 CGA: black, magenta, cyan, white
            new Color[] { new(24, 12, 48), new(88, 24, 96), new(176, 48, 96), new(240, 112, 64), new(248, 184, 96), new(255, 240, 200) }, // 3 sunset
            new Color[] { new(20, 20, 24), new(92, 92, 100), new(168, 168, 176), new(240, 240, 232) },              // 4 grey
        };

        #endregion

        #region Redirected game calls (see FezPatcher)

        static GraphicsDevice device; static RenderTarget2D scene, spare; static bool broken;

        /// The target the game gets in place of the screen: the scene while a filter is on, otherwise the screen itself.
        static RenderTarget2D Stand(GraphicsDevice gd)
        {
            if (!On) return null;
            var pp = gd.PresentationParameters;
            if (scene == null || scene.Width != pp.BackBufferWidth || scene.Height != pp.BackBufferHeight || device != gd)
            {
                gd.SetRenderTargets(null); // FNA refuses to dispose a target that is still bound
                scene?.Dispose(); spare?.Dispose(); device = gd;
                scene = new RenderTarget2D(gd, pp.BackBufferWidth, pp.BackBufferHeight, false, SurfaceFormat.Color, pp.DepthStencilFormat, 0, RenderTargetUsage.PreserveContents);
                spare = new RenderTarget2D(gd, pp.BackBufferWidth, pp.BackBufferHeight, false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
                Glue.LogSink($"[Fx] scene target {scene.Width}x{scene.Height}");
            }
            return scene;
        }

        public static void SetRenderTarget(GraphicsDevice gd, RenderTarget2D target) => gd.SetRenderTarget(target ?? Stand(gd));
        public static void SetRenderTargetCube(GraphicsDevice gd, RenderTargetCube target, CubeMapFace face)
        {
            if (target == null) gd.SetRenderTarget(Stand(gd)); else gd.SetRenderTarget(target, face);
        }
        public static void SetRenderTargets(GraphicsDevice gd, RenderTargetBinding[] targets)
        {
            if (targets == null || targets.Length == 0) gd.SetRenderTarget(Stand(gd)); else gd.SetRenderTargets(targets);
        }
        /// The scene counts as the screen, so the game's "am I drawing to a texture?" checks answer as before.
        public static RenderTargetBinding[] GetRenderTargets(GraphicsDevice gd)
        {
            var now = gd.GetRenderTargets();
            return now.Length == 1 && scene != null && now[0].RenderTarget == scene ? Array.Empty<RenderTargetBinding>() : now;
        }
        public static void GetBackBufferData<T>(GraphicsDevice gd, T[] data) where T : struct
        {
            if (On && scene != null) scene.GetData(data); else gd.GetBackBufferData(data);
        }
        public static void GetBackBufferData<T>(GraphicsDevice gd, T[] data, int start, int count) where T : struct
        {
            if (On && scene != null) scene.GetData(data, start, count); else gd.GetBackBufferData(data, start, count);
        }
        public static void GetBackBufferData<T>(GraphicsDevice gd, Rectangle? rect, T[] data, int start, int count) where T : struct
        {
            if (On && scene != null) scene.GetData(0, rect, data, start, count); else gd.GetBackBufferData(rect, data, start, count);
        }

        /// Called at the start of the patched Fez.Draw.
        public static void BeforeDraw(Game g)
        {
            if (On) g.GraphicsDevice.SetRenderTarget(Stand(g.GraphicsDevice));
            else if (scene != null) { g.GraphicsDevice.SetRenderTargets(null); scene.Dispose(); spare.Dispose(); scene = spare = null; }
        }

        #endregion

        #region Drawing

        static SpriteBatch sb; static Effect grade, palette, crt, grain, bright, blur, shafts, glow;
        static Texture2D[] paletteTex; static Texture2D bayer, noise, mask, black;
        static readonly RenderTarget2D[] quarter = new RenderTarget2D[3]; // bloom and light shafts work at a quarter of the size
        static readonly Random random = new(6);

        static Effect Load(GraphicsDevice gd, string name)
        {
            using var s = typeof(Fx).Assembly.GetManifestResourceStream("FezShims.Fx." + name + ".fxb") ?? throw new FileNotFoundException(name + ".fxb");
            using var m = new MemoryStream(); s.CopyTo(m);
            return new Effect(gd, m.ToArray());
        }

        static void Prepare(GraphicsDevice gd)
        {
            if (sb != null) return;
            sb = new SpriteBatch(gd);
            grade = Load(gd, "grade"); palette = Load(gd, "palette"); crt = Load(gd, "crt"); grain = Load(gd, "grain");
            bright = Load(gd, "bright"); blur = Load(gd, "blur"); shafts = Load(gd, "shafts"); glow = Load(gd, "glow");
            black = new Texture2D(gd, 1, 1); black.SetData(new[] { Color.Black });
            paletteTex = Palettes.Select(p => { var t = new Texture2D(gd, p.Length, 1); t.SetData(p); return t; }).ToArray();
            // 4x4 Bayer matrix, values centred in their step so the average dither is zero.
            int[] b = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };
            bayer = new Texture2D(gd, 4, 4); bayer.SetData(b.Select(v => { byte x = (byte)((v + 0.5f) * 16); return new Color(x, x, x); }).ToArray());
            var n = new Color[128 * 128]; for (int i = 0; i < n.Length; i++) { byte x = (byte)random.Next(256); n[i] = new Color(x, x, x); }
            noise = new Texture2D(gd, 128, 128); noise.SetData(n);
            mask = new Texture2D(gd, 3, 1); mask.SetData(new[] { new Color(255, 90, 90), new Color(90, 255, 90), new Color(90, 90, 255) });
            Glue.LogSink("[Fx] filters ready");
        }

        /// Called by Touch.AfterDraw, before the touch controls: runs the filters from the scene onto the screen.
        public static void Present(Game g)
        {
            DayAndNight(g); // the cycle speed works with every filter off too
            if (!On || scene == null) return;
            var gd = g.GraphicsDevice;
            try { Prepare(gd); }
            catch (Exception e) { broken = true; Glue.LogSink("[Fx] filters off, an effect failed to load: " + e.Message); gd.SetRenderTargets(null); return; }

            var vp = gd.Viewport; var bs = gd.BlendState; var ds = gd.DepthStencilState; var rs = gd.RasterizerState; var ss = gd.SamplerStates[0]; var sc = gd.ScissorRectangle;
            var passes = new System.Collections.Generic.List<Action<Texture2D>>();
            var tone = Grade > 0 ? Grades[Grade - 1] : Neutral;
            if (Grade > 0 || Night > 0) passes.Add(src => GradePass(src, Tint(tone)));
            if (Bloom > 0 || Shafts > 0) passes.Add(GlowPass);
            if (Palette > 0) passes.Add(PalettePass);
            if (Crt > 0) passes.Add(CrtPass);
            if (Grain > 0) passes.Add(GrainPass);

            Texture2D from = scene; RenderTarget2D to = spare;
            for (int i = 0; i < passes.Count; i++)
            {
                bool last = i == passes.Count - 1;
                gd.SetRenderTargets(last ? null : new[] { new RenderTargetBinding(to) });
                passes[i](from);
                if (!last) { from = to; to = to == spare ? scene : spare; }
            }
            gd.Viewport = vp; gd.ScissorRectangle = sc; gd.BlendState = bs; gd.DepthStencilState = ds; gd.RasterizerState = rs; gd.SamplerStates[0] = ss;
        }

        static void Draw(Texture2D src, Effect e, SamplerState s0, int w = 0, int h = 0)
        {
            var gd = sb.GraphicsDevice; w = w > 0 ? w : src.Width; h = h > 0 ? h : src.Height;
            gd.Viewport = new Viewport(0, 0, w, h);
            sb.Begin(SpriteSortMode.Deferred, BlendState.Opaque, s0, DepthStencilState.None, RasterizerState.CullNone, e);
            sb.Draw(src, new Rectangle(0, 0, w, h), Color.White);
            sb.End();
        }
        static void Into(RenderTarget2D t) => sb.GraphicsDevice.SetRenderTargets(new RenderTargetBinding(t));

        /// Bloom and light shafts share one pass: keep the bright parts at a quarter size, blur them (bloom) and
        /// smear them down from above the picture (shafts), then add both back onto the picture.
        static void GlowPass(Texture2D src)
        {
            var gd = sb.GraphicsDevice; var back = gd.GetRenderTargets(); // where the finished picture goes
            int qw = Math.Max(1, src.Width / 4), qh = Math.Max(1, src.Height / 4);
            for (int i = 0; i < quarter.Length; i++)
                if (quarter[i] == null || quarter[i].Width != qw || quarter[i].Height != qh)
                { quarter[i]?.Dispose(); quarter[i] = new RenderTarget2D(gd, qw, qh, false, SurfaceFormat.Color, DepthFormat.None); }
            var (lit, a, b) = (quarter[0], quarter[1], quarter[2]);

            Into(lit);
            bright.Parameters["Texel"].SetValue(new Vector4(1f / src.Width, 1f / src.Height, -1f / src.Width, -1f / src.Height));
            bright.Parameters["Threshold"].SetValue(new Vector4(0.62f, 1 / (1 - 0.62f), 0, 0));
            Draw(src, bright, SamplerState.LinearClamp, qw, qh);

            Texture2D bloomTex = black, shaftTex = black;
            if (Bloom > 0)
            {
                blur.Parameters["Weights"].SetValue(new Vector4(0.2270f, 0.3162f, 0.0703f, 0));
                Into(a); blur.Parameters["Dir"].SetValue(new Vector4(1.3846f / qw, 0, 3.2308f / qw, 0)); Draw(lit, blur, SamplerState.LinearClamp);
                Into(b); blur.Parameters["Dir"].SetValue(new Vector4(0, 1.3846f / qh, 0, 3.2308f / qh)); Draw(a, blur, SamplerState.LinearClamp);
                bloomTex = b;
            }
            if (Shafts > 0)
            {
                // The light sits just above the middle of the game picture, so the shafts fall from the sky.
                shafts.Parameters["Light"].SetValue(new Vector4(0.5f, Touch.Bars / 2f / src.Height - 0.15f, 0, 0));
                var first = Bloom > 0 ? a : b; var second = Bloom > 0 ? quarter[0] : a;
                Into(first); shafts.Parameters["Shaft"].SetValue(new Vector4(0.9f, 0.93f, 1 / 8f, 0)); Draw(lit, shafts, SamplerState.LinearClamp);
                Into(second); shafts.Parameters["Shaft"].SetValue(new Vector4(0.9f / 12, 0.93f, 1 / 8f, 0)); Draw(first, shafts, SamplerState.LinearClamp);
                shaftTex = second;
            }

            gd.SetRenderTargets(back.Length == 0 ? null : back);
            glow.Parameters["Amount"].SetValue(new Vector4(Bloom == 2 ? 0.7f : 0.35f, 0, 0, 0));
            glow.Parameters["Tint"].SetValue(new Vector4(ShaftColour() * (Shafts == 2 ? 0.7f : 0.35f), 0));
            gd.Textures[1] = bloomTex; gd.SamplerStates[1] = SamplerState.LinearClamp;
            gd.Textures[2] = shaftTex; gd.SamplerStates[2] = SamplerState.LinearClamp;
            Draw(src, glow, SamplerState.PointClamp);
            gd.Textures[1] = gd.Textures[2] = null;
        }

        /// Warm white by day, orange at dawn and dusk, a faint blue at night.
        static Vector3 ShaftColour()
        {
            var day = new Vector3(1f, 0.96f, 0.85f);
            var c = Vector3.Lerp(day, new Vector3(1.3f, 0.9f, 0.5f), dawnDusk);
            return Vector3.Lerp(c, new Vector3(0.2f, 0.25f, 0.4f), night);
        }

        /// One art pixel of the game on this screen, about the size FEZ draws at 720p.
        static int Cell(Texture2D t) => Math.Max(1, (int)Math.Round(Math.Min(t.Width, t.Height - Touch.Bars) / 720f));

        static void GradePass(Texture2D src, Look l)
        {
            grade.Parameters["Gain"].SetValue(new Vector4(l.Gain, 1));
            grade.Parameters["Lift"].SetValue(new Vector4(l.Lift, 0));
            grade.Parameters["Mix"].SetValue(new Vector4(l.Saturation, l.Contrast, 0, 0));
            Draw(src, grade, SamplerState.PointClamp);
        }

        static void PalettePass(Texture2D src)
        {
            var gd = sb.GraphicsDevice; var pal = paletteTex[Palette - 1]; int cell = Cell(src);
            palette.Parameters["Screen"].SetValue(new Vector4(src.Width / (4f * cell), src.Height / (4f * cell), 0, 0));
            palette.Parameters["Levels"].SetValue(new Vector4(pal.Width, 1f / pal.Width, 1, pal.Width - 0.01f));
            gd.Textures[1] = pal; gd.SamplerStates[1] = SamplerState.PointClamp;
            gd.Textures[2] = bayer; gd.SamplerStates[2] = SamplerState.PointWrap;
            Draw(src, palette, SamplerState.PointClamp);
            gd.Textures[1] = gd.Textures[2] = null;
        }

        static void CrtPass(Texture2D src)
        {
            var gd = sb.GraphicsDevice; bool strong = Crt == 2;
            // The curve, lines and mask follow the game picture, which sits between black bars in boxed portrait.
            float top = Touch.Bars / 2f / src.Height, height = 1 - Touch.Bars / (float)src.Height;
            float areaH = src.Height - Touch.Bars, period = Math.Max(3, (float)Math.Round(areaH / 240)); // about 240 lines, like an old TV
            crt.Parameters["Curve"].SetValue(strong ? new Vector4(0.12f, 0.9f, 0.5f, 0.35f) : new Vector4(0.06f, 0.5f, 0.25f, 0.15f));
            crt.Parameters["Lines"].SetValue(new Vector4(areaH / period, src.Width / 3f, strong ? 1.3f : 1.15f, 0));
            crt.Parameters["Area"].SetValue(new Vector4(0, top, 1, height));
            crt.Parameters["AreaInv"].SetValue(new Vector4(1, 1 / height, 0, 0));
            gd.Textures[1] = mask; gd.SamplerStates[1] = SamplerState.PointWrap;
            Draw(src, crt, SamplerState.LinearClamp);
            gd.Textures[1] = null;
        }

        static void GrainPass(Texture2D src)
        {
            var gd = sb.GraphicsDevice; int cell = Cell(src);
            grain.Parameters["Grain"].SetValue(new Vector4(src.Width / (128f * cell), src.Height / (128f * cell), (float)random.NextDouble(), (float)random.NextDouble()));
            grain.Parameters["Amount"].SetValue(new Vector4(Grain switch { 1 => 0.06f, 2 => 0.10f, _ => 0.16f }, 0, 0, 0));
            gd.Textures[1] = noise; gd.SamplerStates[1] = SamplerState.PointWrap;
            Draw(src, grain, SamplerState.PointClamp);
            gd.Textures[1] = null;
        }

        #endregion

        #region Day and night

        // FEZ's clock, found by reflection (the shim cannot reference the game). If a member is missing, the
        // day and night look falls back to no tint and the log says what was not found.
        static object clock; static PropertyInfo dayFraction, currentTime, timeFactor; static bool looked;
        static float night, dawnDusk; static float? baseFactor, written;

        static void FindClock(Game g)
        {
            if (looked) return;
            var engine = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "FezEngine");
            var type = engine?.GetType("FezEngine.Services.ITimeManager");
            clock = type == null ? null : g.Services.GetService(type);
            if (clock == null) return; // services appear once the game has started; look again next frame
            looked = true;
            var t = clock.GetType();
            dayFraction = t.GetProperty("DayFraction"); currentTime = t.GetProperty("CurrentTime"); timeFactor = t.GetProperty("TimeFactor");
            Glue.LogSink($"[Fx] clock {t.FullName}: DayFraction {dayFraction != null}, CurrentTime {currentTime != null}, TimeFactor {timeFactor != null}");
        }

        /// 0 is midnight, 0.5 is noon.
        static float? Fraction()
        {
            if (dayFraction?.GetValue(clock) is float f) return f - MathF.Floor(f);
            if (currentTime?.GetValue(clock) is DateTime d) return (float)(d.TimeOfDay.TotalHours / 24);
            return null;
        }

        static void DayAndNight(Game g)
        {
            night = dawnDusk = 0;
            if (Night == 0 && Shafts == 0 && Speed == 100 && written == null) return;
            FindClock(g); if (clock == null) return;
            if ((Night > 0 || Shafts > 0) && Fraction() is float f)
            {
                night = Math.Clamp(MathF.Cos(f * MathF.Tau) * 1.6f, 0, 1);                  // full around midnight, gone by 6 AM and 6 PM
                float Bump(float at) => Math.Clamp(1 - MathF.Abs(f - at) / 0.06f, 0, 1);  // about 3 hours wide
                dawnDusk = Math.Max(Bump(0.25f), Bump(0.79f));
            }
            // Cycle speed: scale FEZ's own time factor, but only while it has the value it had when we first saw it,
            // so any level that sets its own time speed keeps it.
            if (timeFactor?.GetValue(clock) is float now)
            {
                baseFactor ??= now;
                float want = Speed == 100 ? baseFactor.Value : baseFactor.Value * Speed / 100f;
                if ((now == baseFactor || now == written) && now != want) { timeFactor.SetValue(clock, want); written = Speed == 100 ? null : want; }
            }
        }

        static Look Tint(Look l)
        {
            if (Night == 0) return l;
            float k = Night == 2 ? 1f : 0.55f, n = night * k, d = dawnDusk * k;
            var gain = l.Gain * Vector3.Lerp(Vector3.One, new Vector3(0.72f, 0.78f, 1.0f), n) * Vector3.Lerp(Vector3.One, new Vector3(1.10f, 0.96f, 0.84f), d);
            var lift = l.Lift + new Vector3(0, 0.005f, 0.02f) * n;
            return new Look(gain, lift, l.Saturation * (1 - 0.25f * n), l.Contrast);
        }

        #endregion
    }
}
