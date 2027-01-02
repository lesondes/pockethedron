using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using SDL3;

namespace FezShims
{
    /// On-screen controls. Fingers become a virtual controller for player one (plus mouse taps in menus),
    /// which FezPatcher feeds to the game in place of FNA's GamePad and Mouse.
    public static class Touch
    {
        // Set by the host before the game starts.
        public static bool Enabled;
        /// Phone only: keep the back buffer the same size as the screen when it rotates.
        public static bool FollowScreen;
        /// Shows the host's settings panel (a button in the menus).
        public static Action OpenSettings;
        /// Asks the host to stop (true) or resume (false) following the phone's rotation.
        public static Action<bool> HoldOrientation;

        // Player settings, see LoadConfig.
        static float opacity = 0.4f; static float sizeLandscape = 1, sizePortrait = 1; static bool invertSwipe, tapToGo = true, fullPortrait;
        static volatile bool relayout; // a setting changed the shape of the picture

        /// Reads "name=value" lines. Safe to call again while the game runs.
        public static void LoadConfig(string path)
        {
            if (!System.IO.File.Exists(path)) return;
            foreach (string line in System.IO.File.ReadAllLines(path))
            {
                var kv = line.Split('='); if (kv.Length != 2 || !int.TryParse(kv[1], out int v)) continue;
                switch (kv[0])
                {
                    case "opacity": opacity = Math.Clamp(v, 5, 100) / 100f; break;
                    case "landscape": sizeLandscape = Percent(v); break;
                    case "portrait": sizePortrait = Percent(v); break;
                    case "stick": useStick = v != 0; break;
                    case "invert": invertSwipe = v != 0; break;
                    case "tapgo": tapToGo = v != 0; break;
                    case "tall": if (fullPortrait != (v != 0)) { fullPortrait = v != 0; relayout = true; } break;
                    case "tilt": Tilt.Level = Math.Clamp(v, 0, 3); break;
                    default: Fx.Set(kv[0], v); break; // fx... keys, picture filters
                }
            }
        }

        /// 50 to 120 percent. Up to v0.8 the setting was 0, 1 or 2 for small, medium and large.
        static float Percent(int v) => v switch { 0 => 0.8f, 1 => 1f, 2 => 1.2f, _ => Math.Clamp(v, 50, 120) / 100f };

        enum Zone { None, Stick, Button, Free }
        enum Mode { Game, Menu, Title, Map, Look }
        sealed class Finger { public Zone Zone; public Btn Button; public Vector2 Start, Now; public int Age; public float Travel; public bool Used; }
        sealed class Btn
        {
            public Buttons Code; public Action Press; public string[] Icon; public Color Tint = Color.White;
            public Func<bool> Visible; public Func<Vector2> At; public float R;
            public int Held; public bool Down;
        }
        struct Raw { public int Type; public ulong Id; public Vector2 P; } // 0 down, 1 move, 2 up, 3 back key

        static readonly object gate = new();
        static readonly List<Raw> queue = new(), batch = new();
        static readonly Dictionary<ulong, Finger> fingers = new();
        static readonly Queue<Buttons> pulses = new();
        static int pulseFrame;
        static int tapFrame = -1; static Vector2 tapAt; static Point mouse;
        static bool padActive = true, watching;
        static Mode mode = Mode.Title; static bool hidden, canLook;

        // Layout. Landscape fills the screen. Portrait is either boxed (a 16:9 picture with the controls under it)
        // or full (the picture fills the screen and the controls float over the lower part).
        static float w = 1280, h = 720; static bool portrait; static int bars; // bars: height of both black bars together
        static bool Tall => portrait && bars == 0;
        /// Height of both black bars together in boxed portrait, 0 otherwise. The picture filters keep to the game picture.
        internal static int Bars => bars;
        /// Pixels the camera hole takes from each edge: left, top, right, bottom. Set by the host.
        public static Vector4 SafeArea;
        static float Side => portrait ? 0 : Math.Max(SafeArea.X, SafeArea.Z); // same on both sides, so turning the phone round changes nothing
        static float U => Math.Min(w, h) / 100f * (bars > 0 ? Math.Min(1, (h - Deck) / (0.78f * w)) : 1) * (portrait ? Math.Min(1.08f, 0.95f * sizePortrait) : sizeLandscape); // any larger and the controls would touch
        static float G => Math.Min(w, h) / 100f; // for swipes and taps: the size setting must not change how far a finger has to move
        static float Deck => bars > 0 ? h - bars / 2 : h - 0.86f * w; // top of the portrait control area
        static Vector2 PadCentre => portrait ? new(w * 0.015f + 22f * U, Deck + (h - Deck) * 0.52f) : new(Side + 28 * U, h - 28 * U);
        /// The D-pad is what Fez shows in its hints, so landscape uses it too unless the player picks the stick.
        static bool useStick; static bool Pad => portrait || !useStick;
        static float TriggerY => Math.Min(h * 0.36f, h - 58 * U);

        static void Measure(int bw, int bh)
        {
            w = bw; h = bh; portrait = Enabled && bh > bw * 1.2f;
            bars = portrait && !fullPortrait ? (bh - bw * 9 / 16) & ~1 : 0;
        }

        /// Called from the patched SettingsManager, which centres the picture between bars of this total height.
        public static int BeginViewport(GraphicsDevice gd)
        {
            Measure(gd.PresentationParameters.BackBufferWidth, gd.PresentationParameters.BackBufferHeight);
            return bars;
        }
        static float viewScale = 1;
        /// 720 game pixels across in full portrait gives the same pixel size as landscape on a 1440 wide phone.
        public static float ViewScale(float own) => viewScale = Tall ? Math.Max(1, w / 720f) : own;
        /// The cube and key counters: same margin as on a 720p screen, and clear of the camera hole.
        public static float HudX(float own) => Enabled ? own * viewScale + (portrait ? 0 : SafeArea.X) : own;
        public static float HudY(float own) => Enabled ? own * viewScale + (Tall ? SafeArea.Y : 0) : own;
        /// Width that fits the FEZ title logo on a tall screen.
        public static float LogoSize(float own) => Tall ? own * 1.5f * h / w : own;
        public static Point CursorPoint(Point p) => Enabled && !padActive ? new Point(-9999, -9999) : p;
        public static void BeforeApply(object settings)
        {
            if (!FollowScreen || settings == null) return;
            void Set(string n, object v) { var p = settings.GetType().GetProperty(n); p.SetValue(settings, p.PropertyType.IsEnum ? Enum.Parse(p.PropertyType, (string)v) : v); }
            Set("UseCurrentMode", true); Set("ScreenMode", "Fullscreen"); Set("ScaleMode", "FullAspect");
        }

        static Vector2 stickOrigin; static Vector2 stick, look; static float pinch;

        static string[] I(string s) => s.Split('/');
        static readonly Btn[] buttons = MakeButtons();
        static Btn[] MakeButtons()
        {
            bool play() => mode is Mode.Game or Mode.Map or Mode.Look;
            bool notMap() => mode is Mode.Game or Mode.Look; // the map has no use for X and Y
            // Face buttons sit in the usual Xbox diamond, so they match the prompts Fez shows.
            Vector2 face(float dx, float dy) => portrait ? new(w - PadCentre.X + dx * U, PadCentre.Y + dy * U) : new(w - Side - 29 * U + dx * U, h - 28 * U + dy * U);
            // Small buttons: a corner row in landscape, the middle of the deck in portrait.
            Vector2 small(float landX, float portX, bool bottom) => portrait ? new(w / 2 + portX * U, bottom ? h - 10 * U : Deck + 9 * U) : new(landX < 0 ? w - Side + landX * U : Side + landX * U, 11 * U);
            return new[]
            {
                new Btn { Code = Buttons.A, Icon = I("..#../.#.#./#...#/#####/#...#"), Tint = new Color(150, 230, 90), R = 7.8f, Visible = play, At = () => face(0, 14) },
                new Btn { Code = Buttons.B, Icon = I("####./#...#/####./#...#/####."), Tint = new Color(255, 100, 90), R = 7.8f, Visible = () => play() || mode == Mode.Menu, At = () => face(14, 0) },
                new Btn { Code = Buttons.X, Icon = I("#...#/.#.#./..#../.#.#./#...#"), Tint = new Color(100, 170, 255), R = 7.8f, Visible = notMap, At = () => face(-14, 0) },
                new Btn { Code = Buttons.Y, Icon = I("#...#/.#.#./..#../..#../..#.."), Tint = new Color(255, 215, 80), R = 7.8f, Visible = notMap, At = () => face(0, -14) },
                new Btn { Code = Buttons.Start, Icon = I(".#.#./.#.#./.#.#./.#.#./.#.#."), R = 5.5f, Visible = play, At = () => small(-11, 8, true) },
                new Btn { Code = Buttons.Back, Icon = I("#####/#...#/#.#.#/#...#/#####"), R = 5.5f, Visible = play, At = () => small(-25, -8, true) },
                new Btn { Code = Buttons.LeftStick, Icon = I("...../.###./#.#.#/.###./....."), R = 5.5f, Visible = () => canLook, At = () => small(-39, 0, false) },
                new Btn { Code = Buttons.LeftTrigger, Icon = I("..#../.##../#####/.##../..#.."), R = 6.5f, Visible = play, At = () => portrait ? new(PadCentre.X, Deck + 9 * U) : new(Side + 11 * U, TriggerY) },
                new Btn { Code = Buttons.RightTrigger, Icon = I("..#../..##./#####/..##./..#.."), R = 6.5f, Visible = play, At = () => portrait ? new(w - PadCentre.X, Deck + 9 * U) : new(w - Side - 11 * U, TriggerY) },
                new Btn { Code = Buttons.LeftShoulder, Icon = I("...../...../#####/...../....."), R = 5.5f, Visible = () => mode == Mode.Map, At = () => small(11, -7, false) },
                new Btn { Code = Buttons.RightShoulder, Icon = I("..#../..#../#####/..#../..#.."), R = 5.5f, Visible = () => mode == Mode.Map, At = () => small(25, 7, false) },
                new Btn { Press = () => OpenSettings?.Invoke(), Icon = I("#.#.#/.###./##.##/.###./#.#.#"), R = 5.5f, Visible = () => mode == Mode.Menu && OpenSettings != null, At = () => new(w - Side - 11 * U, portrait ? 20 * U : 11 * U) },
            };
        }

        #region Finger events

        static unsafe readonly SDL.SDL_EventFilter watch = OnEvent;

        [AttributeUsage(AttributeTargets.Method)] sealed class MonoPInvokeCallbackAttribute : Attribute { public MonoPInvokeCallbackAttribute(Type t) { } }

        // May run on Android's UI thread. Events rather than polling, so a tap shorter than a frame still counts.
        [MonoPInvokeCallback(typeof(SDL.SDL_EventFilter))]
        static unsafe bool OnEvent(IntPtr user, SDL.SDL_Event* e)
        {
            switch ((SDL.SDL_EventType)e->type)
            {
                case SDL.SDL_EventType.SDL_EVENT_FINGER_DOWN: Inject(0, e->tfinger.fingerID, e->tfinger.x, e->tfinger.y); break;
                case SDL.SDL_EventType.SDL_EVENT_FINGER_MOTION: Inject(1, e->tfinger.fingerID, e->tfinger.x, e->tfinger.y); break;
                case SDL.SDL_EventType.SDL_EVENT_FINGER_UP:
                case SDL.SDL_EventType.SDL_EVENT_FINGER_CANCELED: Inject(2, e->tfinger.fingerID, e->tfinger.x, e->tfinger.y); break;
                case SDL.SDL_EventType.SDL_EVENT_KEY_DOWN when e->key.scancode == SDL.SDL_Scancode.SDL_SCANCODE_AC_BACK && !e->key.repeat: Inject(3, 0, 0, 0); break;
            }
            return true;
        }

        /// Adds one finger event, coordinates 0..1. Also used by the PC test.
        public static void Inject(int type, ulong id, float x, float y) { lock (gate) queue.Add(new Raw { Type = type, Id = id, P = new Vector2(x, y) }); }

        #endregion

        #region What the game sees

        public static GamePadState GetState(PlayerIndex p) => GetState(p, GamePadDeadZone.IndependentAxes, false);
        public static GamePadState GetState(PlayerIndex p, GamePadDeadZone dz) => GetState(p, dz, true);

        static GamePadState GetState(PlayerIndex p, GamePadDeadZone dz, bool advance)
        {
            var real = GamePad.GetState(p, dz);
            if (!Enabled || p != PlayerIndex.One) return real;
            if (advance) Update(real);

            Buttons b = 0;
            foreach (var x in buttons) if (x.Held > 0) b |= x.Code;
            if (pulses.Count > 0 && pulseFrame < 3) b |= pulses.Peek();
            if (jumpHold > 0) b |= Buttons.A;
            float lt = (b & Buttons.LeftTrigger) != 0 ? 1 : 0, rt = (b & Buttons.RightTrigger) != 0 ? 1 : 0;
            Vector2 ls = stick, rs = look;
            if (real.IsConnected)
            {
                foreach (var x in all) if (real.IsButtonDown(x)) b |= x;
                lt = Math.Max(lt, real.Triggers.Left); rt = Math.Max(rt, real.Triggers.Right);
                if (ls == Vector2.Zero) ls = real.ThumbSticks.Left;
                if (rs == Vector2.Zero) rs = real.ThumbSticks.Right;
            }
            return new GamePadState(ls, rs, lt, rt, all.Where(x => (b & x) != 0).ToArray());
        }
        static readonly Buttons[] all = { Buttons.A, Buttons.B, Buttons.X, Buttons.Y, Buttons.Start, Buttons.Back, Buttons.LeftShoulder, Buttons.RightShoulder,
            Buttons.LeftStick, Buttons.RightStick, Buttons.DPadUp, Buttons.DPadDown, Buttons.DPadLeft, Buttons.DPadRight };

        /// Fez picks button pictures from this id. It only knows the PS4 pad, so newer Sony pads report as that one.
        public static string GetGuid(PlayerIndex p)
        {
            string g = GamePad.GetGUIDEXT(p);
            if (!Enabled) return g;
            if (!padActive || string.IsNullOrEmpty(g)) return "xinput";
            return g is "4c05e60c" or "4c05f20d" or "4c05cc09" ? "4c05c405" : g;
        }

        public static MouseState GetMouse()
        {
            if (!Enabled) return Mouse.GetState();
            bool down = tapFrame is 2 or 3;
            return new MouseState(mouse.X, mouse.Y, 0, down ? ButtonState.Pressed : ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
        }

        #endregion

        static void Pulse(Buttons b) { if (pulses.Count < 4) pulses.Enqueue(b); }
        static bool Any(GamePadState s) => s.IsConnected && (all.Any(x => s.IsButtonDown(x)) || s.Triggers.Left > 0.3f || s.Triggers.Right > 0.3f
            || s.ThumbSticks.Left.Length() > 0.4f || s.ThumbSticks.Right.Length() > 0.4f);

        static void SetSource(bool pad)
        {
            if (padActive == pad) return;
            padActive = pad;
            try { engine?.GetType("FezEngine.Structure.Input.GamepadState").GetMethod("UpdateLayout", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null); }
            catch (Exception e) { Glue.LogSink("[Touch] layout: " + e.Message); }
        }

        static void Update(GamePadState real)
        {
            if (!watching) { watching = true; SDL.SDL_AddEventWatch(watch, IntPtr.Zero); }
            ReadGame();
            foreach (var b in buttons) b.Down = false;
            if (pulses.Count > 0 && ++pulseFrame >= 5) { pulses.Dequeue(); pulseFrame = 0; }
            if (tapFrame >= 0 && ++tapFrame > 5) tapFrame = -1;
            if (tapFrame == 1) mouse = new Point((int)tapAt.X, (int)tapAt.Y);

            batch.Clear();
            lock (gate) { batch.AddRange(queue); queue.Clear(); }
            foreach (var r in batch)
            {
                if (r.Type == 3) { Pulse(mode is Mode.Menu or Mode.Map ? Buttons.B : Buttons.Start); continue; }
                Vector2 p = new(r.P.X * w, r.P.Y * h);
                if (r.Type == 0) { SetSource(false); fingers[r.Id] = Press(p); }
                else if (fingers.TryGetValue(r.Id, out var f))
                {
                    f.Now = p;
                    if (f.Zone == Zone.Free) Drag(f);
                    if (r.Type == 2) { Release(f); fingers.Remove(r.Id); }
                }
            }
            if (fingers.Count == 0 && Any(real)) SetSource(true);

            stick = look = Vector2.Zero;
            foreach (var f in fingers.Values)
            {
                f.Age++; f.Travel = Math.Max(f.Travel, Vector2.Distance(f.Start, f.Now));
                if (f.Zone == Zone.Button) f.Button.Down = true;
                if (f.Zone == Zone.Stick) stick = Stick(f);
            }
            // A quick tap still lasts two updates, so Fez sees press then release.
            foreach (var b in buttons) b.Held = b.Down ? 2 : Math.Max(0, b.Held - 1);

            Walk();

            var free = fingers.Values.Where(f => f.Zone == Zone.Free).ToArray();
            if (mode == Mode.Map && free.Length == 2)
            {
                float d = Vector2.Distance(free[0].Now, free[1].Now);
                if (pinch == 0) pinch = d;
                else if (Math.Abs(d - pinch) > 10 * G) { Pulse(d > pinch ? Buttons.RightShoulder : Buttons.LeftShoulder); pinch = d; }
                free[0].Used = free[1].Used = true;
            }
            else
            {
                pinch = 0;
                // Two fingers look around; in first person one finger does.
                if ((mode == Mode.Look && free.Length > 0) || (mode == Mode.Game && free.Length == 2))
                {
                    Vector2 d = Vector2.Zero;
                    foreach (var f in free) { d += f.Now - f.Start; f.Used = true; }
                    d /= free.Length * 18 * G;
                    if (d.Length() > 1) d.Normalize();
                    look = new Vector2(d.X, -d.Y);
                }
            }
        }

        static Finger Press(Vector2 p)
        {
            var f = new Finger { Start = p, Now = p, Zone = Zone.Free };
            var hit = buttons.Where(b => b.Visible() && Vector2.Distance(b.At(), p) < b.R * 1.25f * U).OrderBy(b => Vector2.Distance(b.At(), p)).FirstOrDefault();
            if (hit != null) { f.Zone = Zone.Button; f.Button = hit; hit.Down = true; hit.Held = 2; hit.Press?.Invoke(); }
            else if (mode is Mode.Menu or Mode.Title) { }
            else if (Pad)
            {
                Vector2 d = p - PadCentre;
                if (Math.Max(Math.Abs(d.X), Math.Abs(d.Y)) < 25 * U) { f.Zone = Zone.Stick; stickOrigin = PadCentre; }
            }
            else if (mode is Mode.Game or Mode.Map or Mode.Look && p.X < w * 0.4f && !fingers.Values.Any(x => x.Zone == Zone.Stick)) { f.Zone = Zone.Stick; stickOrigin = p; }
            return f;
        }

        /// Swipes. The world follows the finger: swipe left and the view turns to the right-hand side.
        static void Drag(Finger f)
        {
            if (f.Used || mode is Mode.Look or Mode.Title) return;
            if (mode != Mode.Menu && fingers.Values.Count(x => x.Zone == Zone.Free) > 1) return;
            Vector2 d = f.Now - f.Start;
            bool side = Math.Abs(d.X) > Math.Abs(d.Y);
            if (Math.Max(Math.Abs(d.X), Math.Abs(d.Y)) < 7 * G) return;
            if (mode == Mode.Menu)
            {
                Pulse(side ? (d.X > 0 ? Buttons.DPadRight : Buttons.DPadLeft) : (d.Y > 0 ? Buttons.DPadDown : Buttons.DPadUp));
                f.Start = f.Now; f.Age = 1000; // keep dragging to keep moving, and never count as a tap
            }
            else if (side) { Pulse((d.X < 0) != invertSwipe ? Buttons.RightTrigger : Buttons.LeftTrigger); f.Used = true; }
        }

        static void Release(Finger f)
        {
            bool tap = !f.Used && f.Age <= 20 && Vector2.Distance(f.Start, f.Now) < 3 * G && f.Travel < 3 * G;
            // The stick side also takes taps, as long as the finger did not steer.
            if (!tap || f.Zone == Zone.Button || (f.Zone == Zone.Stick && Pad)) return;
            if (mode == Mode.Title) Pulse(Buttons.A);
            else if (mode is Mode.Menu or Mode.Map) { if (tapFrame < 0) { tapAt = f.Now; tapFrame = 0; } }
            else if (mode == Mode.Game)
            {
                if (bubble != null && !bubble()) Pulse(Buttons.B); // somebody is talking: next line
                else if (tapToGo) SetGoal(f.Now);
            }
        }

        #region Tap to go

        static Vector3? goal; static int goalAge, stuck, jumps, jumpHold, arrived; static float best;
        static Func<Vector3> playerPos; static Func<bool> grounded, canControl, bubble; static Func<Matrix> camView, camProj;
        static PropertyInfo action; static object player;

        static Viewport View => new(0, bars / 2, (int)w, (int)h - bars);
        /// Which way the screen's right and up point in the level.
        internal static bool CameraAxes(out Vector3 right, out Vector3 up)
        {
            right = up = Vector3.Zero; if (camView == null) return false;
            Matrix v = camView(); right = new(v.M11, v.M21, v.M31); up = new(v.M12, v.M22, v.M32); return true;
        }

        static void SetGoal(Vector2 p)
        {
            if (playerPos == null || !canControl() || p.Y < bars / 2 || p.Y > h - bars / 2) return; // the bars are not part of the level
            float depth = View.Project(playerPos(), camProj(), camView(), Matrix.Identity).Z;
            goal = View.Unproject(new Vector3(p, depth), camProj(), camView(), Matrix.Identity);
            goalAge = stuck = jumps = arrived = 0; best = float.MaxValue;
        }

        /// Walks to the tapped spot. Hops when something is in the way, climbs, and on arrival talks or goes through a door.
        /// It does not plan a route, so gaps and longer climbs are still up to the player.
        static void Walk()
        {
            if (jumpHold > 0) jumpHold--;
            if (goal == null) return;
            if (mode != Mode.Game || stick != Vector2.Zero || pulses.Any(x => x is Buttons.LeftTrigger or Buttons.RightTrigger) || buttons.Any(x => x.Held > 0)
                || !canControl() || (bubble != null && !bubble()) || ++goalAge > 480) { goal = null; jumpHold = 0; return; }

            Vector3 to = goal.Value - playerPos(); Matrix v = camView();
            float dx = Vector3.Dot(to, new Vector3(v.M11, v.M21, v.M31)), dy = to.Y;
            string act = action.GetValue(player).ToString();
            if (act.Contains("Climbing"))
            {
                if (Math.Abs(dy) > 0.4f) stick = new Vector2(0, Math.Sign(dy));
                else if (Math.Abs(dx) > 0.4f) stick = new Vector2(Math.Sign(dx), 0);
                else goal = null;
                return;
            }
            if (act.StartsWith("Grab") && act.Contains("Ledge")) { stick = new Vector2(0, dy > -0.5f ? 1 : -1); stuck = 0; return; }

            bool ground = grounded();
            if (arrived == 0 && Math.Abs(dx) > 0.35f)
            {
                stick = new Vector2(Math.Sign(dx), 0);
                if (Math.Abs(dx) < best - 0.02f) { if (best - Math.Abs(dx) > 0.5f) jumps = 0; best = Math.Abs(dx); stuck = 0; }
                else if (ground && ++stuck > 15) { if (++jumps > 3) goal = null; else { jumpHold = 20; stuck = 0; } }
                return;
            }
            if (!ground) return;
            arrived++;
            if (dy < -0.3f) goal = null;                                     // tapped the floor: done
            else if (arrived == 1) Pulse(Buttons.B);                         // talk or read
            else if (arrived is > 12 and < 17) stick = new Vector2(0, 1);     // door or ladder
            else if (arrived == 30) { if (dy > 1.2f) jumpHold = 20; else goal = null; }
            else if (arrived > 60) goal = null;
        }

        #endregion

        /// Eight directions with wide up/down/left/right, because doors need a clean "up".
        static Vector2 Stick(Finger f)
        {
            float r = 13 * U;
            Vector2 d = f.Now - stickOrigin;
            if (!Pad && d.Length() > r) { stickOrigin = f.Now - Vector2.Normalize(d) * r; d = f.Now - stickOrigin; }
            if (d.Length() < r * 0.28f) return Vector2.Zero;
            float ax = Math.Abs(d.X), ay = Math.Abs(d.Y);
            const float tan30 = 0.577f;
            if (ay < ax * tan30) return new Vector2(Math.Sign(d.X), 0);
            if (ax < ay * tan30) return new Vector2(0, -Math.Sign(d.Y));
            return new Vector2(Math.Sign(d.X), -Math.Sign(d.Y)) * 0.7071f;
        }

        #region Game state (by reflection, the shim cannot reference Fez)

        static Assembly fez, engine; static Game game; static Type stateType;
        static readonly Dictionary<string, Func<bool>> flags = new();
        static FieldInfo mainMenu, pauseMenu; static PropertyInfo intro, saveData; static MemberInfo fpView; static object state;

        static bool Flag(string n)
        {
            if (state == null) return false;
            if (!flags.TryGetValue(n, out var g))
                flags[n] = g = stateType.GetProperty(n)?.GetGetMethod() is { } m ? (Func<bool>)m.CreateDelegate(typeof(Func<bool>), state) : () => false;
            return g();
        }

        static void ReadGame()
        {
            if (game == null) return;
            if (state == null)
            {
                state = game.Services.GetService(fez.GetType("FezGame.Services.IGameStateManager"));
                if (state == null) return;
                stateType = state.GetType();
                saveData = stateType.GetProperty("SaveData");
                fpView = saveData.PropertyType.GetMember("HasFPView").FirstOrDefault();
                mainMenu = fez.GetType("FezGame.Components.MainMenu").GetField("Instance");
                pauseMenu = fez.GetType("FezGame.Components.PauseMenu").GetField("Instance");
                intro = fez.GetType("FezGame.Components.Intro").GetProperty("Instance");
            }
            if (player == null && (player = game.Services.GetService(fez.GetType("FezGame.Services.IPlayerManager"))) != null)
            {
                Func<T> Get<T>(object o, string n) => (Func<T>)o.GetType().GetProperty(n).GetGetMethod().CreateDelegate(typeof(Func<T>), o);
                object cam = game.Services.GetService(fez.GetType("FezGame.Services.IGameCameraManager")), sp = game.Services.GetService(fez.GetType("FezGame.Components.ISpeechBubbleManager"));
                action = player.GetType().GetProperty("Action");
                grounded = Get<bool>(player, "Grounded"); canControl = Get<bool>(player, "CanControl"); camView = Get<Matrix>(cam, "View"); camProj = Get<Matrix>(cam, "Projection");
                if (sp != null) bubble = Get<bool>(sp, "Hidden");
                playerPos = Get<Vector3>(player, "Position");
            }
            var was = mode;
            if (mainMenu.GetValue(null) != null || pauseMenu.GetValue(null) != null) mode = Mode.Menu;
            else if (intro.GetValue(null) != null) mode = Mode.Title;
            else if (Flag("InMap")) mode = Mode.Map;
            else if (Flag("InFpsMode")) mode = Mode.Look;
            else mode = Mode.Game;
            if (mode != was) { foreach (var f in fingers.Values) f.Used = true; Glue.LogSink("[Touch] mode " + mode); }
            hidden = mode == Mode.Title || (mode != Mode.Menu && (Flag("Loading") || Flag("InCutscene")));
            object sd = saveData.GetValue(state);
            canLook = mode is Mode.Game or Mode.Look && sd != null && (fpView is FieldInfo ff ? (bool)ff.GetValue(sd) : fpView is PropertyInfo pp && (bool)pp.GetValue(sd));
        }

        #endregion

        #region Drawing

        static SpriteBatch sb; static Texture2D dot;
        static readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        static int frames, slow; static double last, worst, since;

        /// Called by the patched Fez.Draw after everything else.
        public static void AfterDraw(Game g)
        {
            if (game == null) { game = g; fez = g.GetType().Assembly; engine = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "FezEngine"); }
            double t = clock.Elapsed.TotalMilliseconds, dt = t - last; last = t;
            frames++; worst = Math.Max(worst, dt); if (dt > 25) slow++;
            if (t - since > 10000) { Glue.LogSink($"[Perf] {frames * 1000 / (t - since):F1} fps, worst {worst:F0} ms, over 25 ms: {slow}, mode {mode}"); since = t; frames = slow = 0; worst = 0; }

            Fx.Present(g); // picture filters, under the touch controls
            Overlay(g);
            if (ForceActive) typeof(Game).GetProperty("IsActive").SetValue(g, true);
            if (Shot != null)
            {
                var q = g.GraphicsDevice.PresentationParameters; var px = new Color[q.BackBufferWidth * q.BackBufferHeight];
                g.GraphicsDevice.GetBackBufferData(px);
                using var tx = new Texture2D(g.GraphicsDevice, q.BackBufferWidth, q.BackBufferHeight); tx.SetData(px);
                using var file = System.IO.File.Create(Shot); tx.SaveAsPng(file, tx.Width, tx.Height); Shot = null;
            }
        }
        /// Test hook: write the next frame to this file.
        public static volatile string Shot;
        public static bool ForceActive; public static Point? TestSize;
        public static string State => mode + (Flag("Loading") ? " loading" : "");
        public static Game Game => game;

        /// Menus size themselves when they open. Fez can redo the frame (Rescale) and the page with its tap areas (RenderToTexture).
        static void RescaleMenu()
        {
            object menu = mainMenu?.GetValue(null) ?? pauseMenu?.GetValue(null);
            for (var t = menu?.GetType(); t != null; t = t.BaseType)
                foreach (string name in new[] { "Rescale", "RenderToTexture" })
                    t.GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)?.Invoke(menu, null);
        }

        static bool held;
        /// The map and the inventory can't change shape while open, so the host holds the screen's orientation for them.
        static void HoldScreen()
        {
            bool now = Flag("InMap") || Flag("InMenuCube");
            if (now != held) { held = now; HoldOrientation?.Invoke(now); }
        }

        static void Overlay(Game g)
        {
            var gd = g.GraphicsDevice; var pp = gd.PresentationParameters;
            if ((FollowScreen || TestSize != null || relayout) && frames % 5 == 0 && !Flag("Loading"))
            {
                var m = TestSize ?? (!FollowScreen ? new Point(pp.BackBufferWidth, pp.BackBufferHeight) : new Point(GraphicsAdapter.DefaultAdapter.CurrentDisplayMode.Width, GraphicsAdapter.DefaultAdapter.CurrentDisplayMode.Height));
                if (relayout || m.X != pp.BackBufferWidth || m.Y != pp.BackBufferHeight)
                {
                    relayout = false;
                    Glue.LogSink($"[Touch] screen is now {m.X}x{m.Y}");
                    pp.BackBufferWidth = m.X; pp.BackBufferHeight = m.Y;
                    pp.DisplayOrientation = m.Y > m.X ? DisplayOrientation.Portrait : DisplayOrientation.LandscapeLeft;
                    gd.Reset(); goal = null; fingers.Clear(); RescaleMenu();
                    return;
                }
            }
            Measure(pp.BackBufferWidth, pp.BackBufferHeight); HoldScreen();
            bool controls = Enabled && !padActive && !hidden;
            if (!controls && bars == 0) return;
            if (sb == null) { sb = new SpriteBatch(gd); dot = new Texture2D(gd, 1, 1); dot.SetData(new[] { Color.White }); }

            var vp = gd.Viewport; var bs = gd.BlendState; var ds = gd.DepthStencilState; var rs = gd.RasterizerState; var ss = gd.SamplerStates[0]; var sc = gd.ScissorRectangle;
            gd.Viewport = new Viewport(0, 0, (int)w, (int)h);
            sb.Begin(SpriteSortMode.Deferred, BlendState.NonPremultiplied, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone);
            P = Math.Max(2, (int)Math.Round(Math.Min(w, h) / 180)); // one "art pixel", about the size of Fez's own
            if (bars > 0) // some screens clear to white or purple, which would show here
            {
                sb.Draw(dot, new Rectangle(0, 0, (int)w, bars / 2), Color.Black);
                sb.Draw(dot, new Rectangle(0, (int)h - bars / 2, (int)w, bars / 2), Color.Black);
            }
            if (controls)
            {
                if (goal is { } at)
                {
                    var c = View.Project(at, camProj(), camView(), Matrix.Identity);
                    Sprite(Shape.Box, 9 + goalAge / 8 % 2 * 2, new Vector2(c.X, c.Y), Cream, Color.Transparent, 1f);
                }
                foreach (var b in buttons) if (b.Visible()) DrawButton(b);
                if (mode != Mode.Menu) { if (Pad) DrawPad(); else DrawStick(); }
            }
            sb.End();
            gd.Viewport = vp; gd.ScissorRectangle = sc; gd.BlendState = bs; gd.DepthStencilState = ds; gd.RasterizerState = rs; gd.SamplerStates[0] = ss;
        }

        // Look: chunky pixels, cream outline and dark violet face, like Fez's own prompts and menu frames.
        static readonly Color Cream = new(238, 230, 190), Night = new(34, 24, 58);
        enum Shape { Box, Pad, Round }
        static int P = 4;
        static readonly Dictionary<(Shape, int), (Texture2D line, Texture2D face)> sprites = new();

        static bool Inside(Shape s, int n, int x, int y)
        {
            if (x < 0 || y < 0 || x >= n || y >= n) return false;
            int ex = Math.Min(x, n - 1 - x), ey = Math.Min(y, n - 1 - y);
            switch (s)
            {
                case Shape.Box: return ex + ey >= 2 + n / 14;                     // stepped corners
                case Shape.Pad: int arm = n / 3; return (ex >= arm || ey >= arm) && ex + ey >= 1;
                default: float r = n / 2f, a = x + 0.5f - r, b = y + 0.5f - r; return a * a + b * b <= r * r;
            }
        }

        static void Sprite(Shape s, int n, Vector2 c, Color line, Color face, float a)
        {
            if (!sprites.TryGetValue((s, n), out var t))
            {
                Color[] l = new Color[n * n], f = new Color[n * n];
                for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
                {
                    if (!Inside(s, n, x, y)) continue;
                    bool edge = !Inside(s, n, x - 1, y) || !Inside(s, n, x + 1, y) || !Inside(s, n, x, y - 1) || !Inside(s, n, x, y + 1);
                    if (edge) l[y * n + x] = Color.White;
                    else f[y * n + x] = !Inside(s, n, x, y + 3) ? new Color(150, 150, 150) : Color.White; // shaded lower lip
                }
                Texture2D Make(Color[] d) { var tx = new Texture2D(sb.GraphicsDevice, n, n); tx.SetData(d); return tx; }
                sprites[(s, n)] = t = (Make(l), Make(f));
            }
            var r = new Rectangle((int)c.X - n * P / 2, (int)c.Y - n * P / 2, n * P, n * P);
            if (face.A > 0) sb.Draw(t.face, r, Fade(face, a));
            sb.Draw(t.line, r, Fade(line, a));
        }

        static Color Fade(Color c, float a) => new(c.R, c.G, c.B, (byte)(255 * MathHelper.Clamp(a * opacity, 0, 1)));
        /// Icons stay clearer than their buttons, but fade out with them at the lowest settings.
        static float IconAlpha => opacity < 0.4f ? opacity * 1.875f : Math.Min(1, opacity + 0.35f);
        static int Size(float units) => Math.Max(7, (int)Math.Round(units * U / P)) | 1; // odd, so icons centre

        static void DrawButton(Btn b)
        {
            bool on = b.Held > 0; Vector2 c = b.At(); if (on) c.Y += P;
            Sprite(Shape.Box, Size(2 * b.R), c, on ? Color.White : Cream, on ? b.Tint : Night, 1f);
            int px = P * Math.Max(1, Size(2 * b.R) / 13), x0 = (int)c.X - px * 5 / 2, y0 = (int)c.Y - px * 5 / 2 - P / 2;
            for (int y = 0; y < 5; y++) for (int x = 0; x < 5; x++)
                if (b.Icon[y][x] == '#') sb.Draw(dot, new Rectangle(x0 + x * px, y0 + y * px, px, px), new Color((on ? Night : b.Tint).R, (on ? Night : b.Tint).G, (on ? Night : b.Tint).B, (byte)(255 * IconAlpha)));
        }

        static void DrawPad()
        {
            Vector2 c = PadCentre; int n = Size(42);
            Sprite(Shape.Pad, n, c, Cream, Night, 1f);
            foreach (var (dx, dy) in new[] { (0, -1), (0, 1), (-1, 0), (1, 0) })
            {
                bool on = goal == null && ((dx != 0 && Math.Sign(stick.X) == dx) || (dy != 0 && -Math.Sign(stick.Y) == dy));
                Vector2 m = c + new Vector2(dx, dy) * n * P * 0.36f;
                for (int i = 0; i < 3; i++) // stepped arrow
                {
                    int len = (1 + 2 * i) * P * 2, off = (i - 1) * P * 2;
                    int cx = (int)m.X - dx * off, cy = (int)m.Y - dy * off;
                    sb.Draw(dot, dx != 0 ? new Rectangle(cx - P, cy - len / 2, 2 * P, len) : new Rectangle(cx - len / 2, cy - P, len, 2 * P), Fade(on ? new Color(255, 215, 80) : Cream, on ? 2f : 1f));
                }
            }
        }

        static void DrawStick()
        {
            var f = fingers.Values.FirstOrDefault(x => x.Zone == Zone.Stick);
            Vector2 c = f != null ? stickOrigin : new Vector2(Side + 28 * U, h - 28 * U), tilt = f != null ? new Vector2(stick.X, -stick.Y) * 8 * U : Vector2.Zero;
            Sprite(Shape.Round, Size(30), c, Cream, Night, f != null ? 0.9f : 0.6f);
            Sprite(Shape.Box, Size(13), c + tilt, f != null ? Color.White : Cream, f != null ? new Color(255, 215, 80) : Night, 1f);
        }

        #endregion
    }
}
