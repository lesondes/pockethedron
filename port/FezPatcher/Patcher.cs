using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Mono.Cecil.Rocks;

/// Writes patched copies of the player's own Fez assemblies. Never touches the originals.
public static class Patcher
{
    public static readonly string[] GameFiles = { "FEZ.exe", "FezEngine.dll", "Common.dll", "ContentSerialization.dll", "EasyStorage.dll", "XnaWordWrapCore.dll", "SimpleDefinitionLanguage.dll", "Steamworks.NET.dll" };

    public static void Patch(string gameDir, string shimDll, string outDir, Action<string> log)
    {
        Directory.CreateDirectory(outDir);
        using var shims = ModuleDefinition.ReadModule(shimDll);
        using var resolver = new NoResolver();
        foreach (string file in GameFiles)
        {
            using var m = ModuleDefinition.ReadModule(Path.Combine(gameDir, file), new ReaderParameters(ReadingMode.Deferred) { AssemblyResolver = resolver });
            PatchModule(m, shims, log);
            PlainConstants(m);
            m.Attributes &= ~(ModuleAttributes.Required32Bit | ModuleAttributes.Preferred32Bit);
            m.Attributes |= ModuleAttributes.ILOnly;
            m.Architecture = TargetArchitecture.I386;
            m.Write(Path.Combine(outDir, Path.ChangeExtension(file, ".dll")));
            log("patched " + file);
        }
    }

    /// Android has no framework files to look things up in, so patching must work without any.
    sealed class NoResolver : IAssemblyResolver
    {
        public AssemblyDefinition Resolve(AssemblyNameReference n) => throw new AssemblyResolutionException(n);
        public AssemblyDefinition Resolve(AssemblyNameReference n, ReaderParameters p) => throw new AssemblyResolutionException(n);
        public void Dispose() { }
    }

    /// Cecil looks up an enum from another assembly just to write a constant of that type. The compiler has already
    /// copied such constants to where they are used, so the leftover definition can be a plain number.
    static void PlainConstants(ModuleDefinition m)
    {
        TypeReference Plain(object v) => v switch
        {
            int => m.TypeSystem.Int32, uint => m.TypeSystem.UInt32, byte => m.TypeSystem.Byte, sbyte => m.TypeSystem.SByte, short => m.TypeSystem.Int16,
            ushort => m.TypeSystem.UInt16, long => m.TypeSystem.Int64, ulong => m.TypeSystem.UInt64, _ => null
        };
        bool Outside(TypeReference t) => t is not TypeDefinition && !t.IsPrimitive && t.MetadataType != MetadataType.String;
        foreach (var t in m.GetTypes())
        {
            foreach (var f in t.Fields.Where(f => f.IsLiteral && f.HasConstant && Outside(f.FieldType))) if (Plain(f.Constant) is { } p) f.FieldType = p;
            foreach (var q in t.Methods.SelectMany(x => x.Parameters).Where(q => q.HasConstant && q.Constant != null && Outside(q.ParameterType))) { q.HasDefault = false; q.Constant = null; q.HasConstant = false; }
        }
    }

    static void PatchModule(ModuleDefinition m, ModuleDefinition shims, Action<string> log)
    {
        var shimRef = new AssemblyNameReference(shims.Assembly.Name.Name, shims.Assembly.Name.Version);
        bool used = false;
        void Use() { if (!used) { m.AssemblyReferences.Add(shimRef); used = true; } }

        // 1. Whole types that moved into the shim assembly.
        foreach (var t in m.GetTypeReferences())
        {
            if (t.DeclaringType != null) continue; // nested types follow their parent
            bool move = t.FullName is "Vorbisfile" or "SDL2.SDL" or "System.Drawing.Bitmap" || t.Namespace == "System.Windows.Forms";
            if (move) { Use(); t.Scope = shimRef; log($"  {m.Name}: {t.FullName} -> shim"); }
        }

        var glue = shims.GetType("FezShims.Glue");
        MethodReference Glue(string name) { Use(); return m.ImportReference(glue.Methods.Single(x => x.Name == name)); }
        var touch = shims.GetType("FezShims.Touch");
        MethodReference Touch(string name, int args) { Use(); return m.ImportReference(touch.Methods.Single(x => x.Name == name && x.IsPublic && x.Parameters.Count == args)); }
        var fx = shims.GetType("FezShims.Fx");
        MethodReference Fx(string name, int args) { Use(); return m.ImportReference(fx.Methods.Single(x => x.Name == name && x.Parameters.Count == args)); }

        // 2. Single calls.
        foreach (var method in m.GetTypes().SelectMany(t => t.Methods).Where(x => x.HasBody).ToList())
            foreach (var i in method.Body.Instructions)
                if (i.Operand is MethodReference r)
                {
                    string to = (r.DeclaringType.FullName, r.Name) switch
                    {
                        ("System.Threading.Thread", "Abort") => "AbortThread",
                        ("Microsoft.Xna.Framework.Graphics.DisplayMode", "op_Equality") => "DisplayModeEquals",
                        ("Microsoft.Xna.Framework.Graphics.DisplayMode", "op_Inequality") => "DisplayModeNotEquals",
                        ("Steamworks.SteamAPI", "Init") when m.Name == "FEZ.exe" => "SteamInit",
                        ("FezEngine.Structure.OggStream", "memcpy") => "Memcpy",
                        _ => null
                    };
                    // Input goes through the touch layer, which passes real controllers on.
                    var input = (r.DeclaringType.FullName, r.Name) switch
                    {
                        ("Microsoft.Xna.Framework.Input.GamePad", "GetState") => Touch("GetState", r.Parameters.Count),
                        ("Microsoft.Xna.Framework.Input.GamePad", "GetGUIDEXT") => Touch("GetGuid", 1),
                        ("Microsoft.Xna.Framework.Input.Mouse", "GetState") => Touch("GetMouse", 0),
                        _ => null
                    };
                    if (input != null) { i.Operand = input; log($"  {method.FullName}: {r.Name} -> Touch.{input.Name}"); }
                    // Picture filters: while one is on, the game draws into Fx's scene texture wherever it would draw to the screen.
                    if (r.DeclaringType.FullName == "Microsoft.Xna.Framework.Graphics.GraphicsDevice")
                    {
                        MethodReference screen = (r.Name, r.Parameters.Count) switch
                        {
                            ("SetRenderTarget", 1) => Fx("SetRenderTarget", 2),
                            ("SetRenderTarget", 2) => Fx("SetRenderTargetCube", 3),
                            ("SetRenderTargets", 1) => Fx("SetRenderTargets", 2),
                            ("GetRenderTargets", 0) => Fx("GetRenderTargets", 1),
                            _ => null
                        };
                        if (r is GenericInstanceMethod g && r.Name == "GetBackBufferData")
                        {
                            var typed = new GenericInstanceMethod(Fx("GetBackBufferData", r.Parameters.Count + 1));
                            foreach (var a in g.GenericArguments) typed.GenericArguments.Add(a);
                            screen = typed;
                        }
                        if (screen != null) { i.OpCode = OpCodes.Call; i.Operand = screen; log($"  {method.FullName}: {r.Name} -> Fx"); }
                    }
                    if (to == null) continue;
                    i.OpCode = OpCodes.Call; i.Operand = Glue(to);
                    log($"  {method.FullName}: {r.Name} -> {to}");
                }

        // 3. Method bodies.
        var sm = m.GetType("FezEngine.Tools.SettingsManager");
        if (sm != null)
        {
            var body = Clear(sm.Methods.Single(x => x.Name == "InitializeCapabilities"));
            var getType = m.ImportReference(new MethodReference("GetTypeFromHandle", new TypeReference("System", "Type", m, m.TypeSystem.CoreLibrary), new TypeReference("System", "Type", m, m.TypeSystem.CoreLibrary))
            { Parameters = { new ParameterDefinition(new TypeReference("System", "RuntimeTypeHandle", m, m.TypeSystem.CoreLibrary, true)) } });
            body.Emit(OpCodes.Ldtoken, sm); body.Emit(OpCodes.Call, getType); body.Emit(OpCodes.Call, Glue("InitCapabilities")); body.Emit(OpCodes.Ret);
        }

        // Music fades against streams that are still opening or closing, see Glue.SyncStreams.
        var ogg = m.GetType("FezEngine.Structure.OggStream");
        if (ogg != null)
        {
            var typeOf = m.ImportReference(new MethodReference("GetTypeFromHandle", new TypeReference("System", "Type", m, m.TypeSystem.CoreLibrary), new TypeReference("System", "Type", m, m.TypeSystem.CoreLibrary))
            { Parameters = { new ParameterDefinition(new TypeReference("System", "RuntimeTypeHandle", m, m.TypeSystem.CoreLibrary, true)) } });
            foreach (string name in new[] { "SyncAllVolume", "SyncAllFilter" })
            {
                var own = ogg.Methods.Single(x => x.Name == name);
                var core = new MethodDefinition(name + "Core", MethodAttributes.Private | MethodAttributes.Static | MethodAttributes.HideBySig, own.ReturnType) { Body = own.Body };
                foreach (var q in own.Parameters) core.Parameters.Add(new ParameterDefinition(q.Name, q.Attributes, q.ParameterType));
                // The moved body still names the old method's parameters.
                foreach (var i in core.Body.Instructions) if (i.Operand is ParameterDefinition q) i.Operand = core.Parameters[q.Index];
                foreach (var i in core.Body.Instructions.Where(x => x.Operand is MethodReference { Name: "Invoke" })) { i.OpCode = OpCodes.Call; i.Operand = Glue("InvokeIfReady"); }
                ogg.Methods.Add(core);
                own.Body = new MethodBody(own); var il = own.Body.GetILProcessor(); bool filter = own.Parameters.Count == 2;
                il.Emit(OpCodes.Ldtoken, ogg); il.Emit(OpCodes.Call, typeOf);
                il.Emit(filter ? OpCodes.Ldarg_0 : OpCodes.Ldnull); il.Emit(filter ? OpCodes.Ldarg_1 : OpCodes.Ldnull);
                il.Emit(OpCodes.Call, Glue("SyncStreams")); il.Emit(OpCodes.Ret);
            }
            var volume = ogg.Methods.Single(x => x.Name == "set_Volume").Body; var v = volume.GetILProcessor(); var start = volume.Instructions[0];
            foreach (var i in new[] { v.Create(OpCodes.Ldarg_0), v.Create(OpCodes.Ldfld, ogg.Fields.Single(x => x.Name == "soundEffect")), v.Create(OpCodes.Brtrue, start),
                v.Create(OpCodes.Ldarg_0), v.Create(OpCodes.Ldarg_1), v.Create(OpCodes.Stfld, ogg.Fields.Single(x => x.Name == "volume")), v.Create(OpCodes.Ret) }) v.InsertBefore(start, i);
        }

        // Portrait: black bars when boxed, its own zoom level when it fills the screen.
        if (sm != null)
        {
            var setup = sm.Methods.Single(x => x.Name == "SetupViewport"); setup.Body.SimplifyMacros(); var il = setup.Body.GetILProcessor();
            // Fez skips the rest while drawing to a texture; the bar height is the same either way.
            var top = setup.Body.Instructions[0];
            il.InsertBefore(top, il.Create(OpCodes.Ldarg, setup.Parameters[0])); il.InsertBefore(top, il.Create(OpCodes.Call, Touch("BeginViewport", 1)));
            il.InsertBefore(top, il.Create(OpCodes.Stsfld, sm.Fields.Single(x => x.Name == "letterboxH")));
            foreach (var i in setup.Body.Instructions.Where(x => x.OpCode == OpCodes.Stsfld && x.Operand is FieldReference { Name: "viewScale" }).ToList())
            {
                il.InsertAfter(i, il.Create(OpCodes.Stsfld, (FieldReference)i.Operand)); // reuse i so jumps to it stay valid
                i.OpCode = OpCodes.Call; i.Operand = Touch("ViewScale", 1);
            }
            setup.Body.OptimizeMacros();

            var apply = sm.Methods.Single(x => x.Name == "Apply"); il = apply.Body.GetILProcessor(); var first = apply.Body.Instructions[0];
            il.InsertBefore(first, il.Create(OpCodes.Ldsfld, sm.Fields.Single(x => x.Name == "Settings"))); il.InsertBefore(first, il.Create(OpCodes.Call, Touch("BeforeApply", 1)));
        }

        // A screen size change before the pixel scale is known (rotating during the intro) made the camera divide by zero.
        var scale = m.GetType("FezEngine.Services.DefaultCameraManager")?.Methods.Single(x => x.Name == "set_PixelsPerTrixel");
        if (scale != null)
        {
            var il = scale.Body.GetILProcessor(); var start = scale.Body.Instructions[0];
            foreach (var i in new[] { il.Create(OpCodes.Ldarg_1), il.Create(OpCodes.Ldc_R4, 0f), il.Create(OpCodes.Bne_Un, start), il.Create(OpCodes.Ret) }) il.InsertBefore(start, i);
        }

        // Continuing a save: the intro waits to see its camera pan before the pan starts. When the first frame beat the end of
        // the level load it never saw that and stayed up for good (no pause menu, no touch controls). Stop asking.
        var intro = m.GetType("FezGame.Components.Intro")?.Methods.Single(x => x.Name == "UpdateLogo").Body;
        if (intro != null)
        {
            var asks = intro.Instructions.Where(x => x.Operand is MemberReference { Name: "DoPanDown" or "get_DoPanDown" }).ToList();
            if (asks.Count != 1) throw new InvalidOperationException("Intro.UpdateLogo is not the expected version.");
            intro.GetILProcessor().InsertAfter(asks[0], Instruction.Create(OpCodes.Ldc_I4_0)); // the panel object is on the stack: drop it, answer "no"
            asks[0].OpCode = OpCodes.Pop; asks[0].Operand = null;
        }

        var logo = m.GetType("FezGame.Components.FezLogo");
        if (logo != null)
        {
            var body = logo.Methods.Single(x => x.HasBody && x.Body.Instructions.Any(i => i.Operand is MethodReference { Name: "CreateOrthographic" })
                && x.Body.Instructions.Any(i => i.Operand is MethodReference { Name: "get_AspectRatio" })).Body;
            foreach (var i in body.Instructions.Where(x => x.OpCode == OpCodes.Ldc_R4 && (float)x.Operand == 10f).ToList())
                body.GetILProcessor().InsertAfter(i, Instruction.Create(OpCodes.Call, Touch("LogoSize", 1)));
        }

        // Startup logos keep their shape when the screen turns.
        var logos = shims.GetType("FezShims.Logos");
        MethodReference Logos(string name) { Use(); return m.ImportReference(logos.Methods.Single(x => x.Name == name)); }
        int pictures = 0;
        foreach (var name in new[] { "Intro", "PolytronLogo" })
        {
            var body = m.GetType("FezGame.Components." + name)?.Methods.Single(x => x.Name == "Draw").Body; if (body == null) continue;
            foreach (var i in body.Instructions.Where(x => x.Operand is MethodReference { Name: "Draw", DeclaringType.Name: "SpriteBatch" }).ToList())
            {
                string picture = null; // the picture is the first thing loaded for the call
                for (var b = i.Previous; b != null && picture == null; b = b.Previous)
                    if (b.Operand is FieldReference { Name: "spriteBatch" } && b.Next.Next?.Operand is FieldReference f) picture = f.Name;
                if (picture is not ("PolytronText" or "TrixelEngineText" or "TrapdoorLogo")) continue;
                i.OpCode = OpCodes.Call; i.Operand = Logos(picture); pictures++;
            }
            if (name != "Intro") continue;
            var il = body.GetILProcessor(); var first = body.Instructions[0];
            il.InsertBefore(first, il.Create(OpCodes.Ldarg_0)); il.InsertBefore(first, il.Create(OpCodes.Call, Logos("BeforeIntro")));
        }
        if (m.GetType("FezGame.Components.Intro") != null && pictures != 3) throw new InvalidOperationException($"Startup logos: found {pictures} of 3 pictures.");

        // Tilt 3D: shift the sky once the game has placed it.
        var sky = m.GetType("FezEngine.Components.SkyHost");
        if (sky != null)
        {
            var body = sky.Methods.Single(x => x.Name == "ForceDraw").Body; var il = body.GetILProcessor();
            var place = body.Instructions.Single(x => x.Operand is MethodReference { Name: "ResizeLayers" });
            il.InsertAfter(place, il.Create(OpCodes.Call, m.ImportReference(shims.GetType("FezShims.Tilt").Methods.Single(x => x.Name == "AfterLayers"))));
            il.InsertAfter(place, il.Create(OpCodes.Ldarg_0)); Use();
        }

        // Cube and key counters.
        var hud = m.GetType("FezGame.Components.HeadsUpDisplay")?.Methods.Single(x => x.Name == "DrawHud").Body;
        if (hud != null)
            foreach (var (own, to) in new[] { (50f, "HudX"), (58f, "HudY") })
                hud.GetILProcessor().InsertAfter(hud.Instructions.First(x => x.OpCode == OpCodes.Ldc_R4 && (float)x.Operand == own), Instruction.Create(OpCodes.Call, Touch(to, 1)));

        // No mouse pointer while playing by touch: these two draw it at the position they just read.
        foreach (var d in m.GetTypes().Where(t => t.FullName is "FezGame.Components.MenuBase" or "FezGame.Components.WorldMap").SelectMany(t => t.Methods).Where(x => x.Name == "Draw" && x.HasBody))
            foreach (var i in d.Body.Instructions.Where(x => x.Operand is MethodReference { Name: "PositionInViewport" }).ToList())
            { d.Body.GetILProcessor().InsertAfter(i, Instruction.Create(OpCodes.Call, Touch("CursorPoint", 1))); log($"  {d.FullName}: cursor"); }

        var game = m.GetType("FezGame.Fez");
        if (game != null)
        {
            var il = game.Methods.Single(x => x.Name == "Draw").Body.GetILProcessor();
            var begin = il.Body.Instructions[0]; // picture filters: draw this frame into the scene texture
            il.InsertBefore(begin, il.Create(OpCodes.Ldarg_0)); il.InsertBefore(begin, il.Create(OpCodes.Call, Fx("BeforeDraw", 1)));
            var ret = il.Body.Instructions.Last(); // the only return; reuse it so jumps to it still run the hook
            ret.OpCode = OpCodes.Ldarg_0;
            il.Append(il.Create(OpCodes.Call, Touch("AfterDraw", 1))); il.Append(il.Create(OpCodes.Ret));
        }

        var logger = m.GetType("Common.Logger");
        if (logger != null)
        {
            var log3 = logger.Methods.Single(x => x.Name == "Log" && x.Parameters.Count == 3);
            var il = log3.Body.GetILProcessor(); var first = log3.Body.Instructions[0];
            foreach (var op in new[] { OpCodes.Ldarg_0, OpCodes.Ldarg_1, OpCodes.Ldarg_2 }) il.InsertBefore(first, il.Create(op));
            il.InsertBefore(first, il.Create(OpCodes.Call, Glue("Log")));
        }

        var dialog = m.GetType("FezGame.Tools.ErrorDialog");
        if (dialog != null)
        {
            var ctor = dialog.Methods.Single(x => x.IsConstructor && !x.IsStatic);
            foreach (var x in dialog.Methods.Where(x => x != ctor).ToList()) dialog.Methods.Remove(x);
            dialog.Fields.Clear();
            var il = Clear(ctor);
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Call, new MethodReference(".ctor", m.TypeSystem.Void, dialog.BaseType) { HasThis = true });
            il.Emit(OpCodes.Ret);
        }
    }

    static ILProcessor Clear(MethodDefinition d) { d.Body = new MethodBody(d); return d.Body.GetILProcessor(); }
}
