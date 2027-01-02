# Picture filters

PocketHedron can change how FEZ looks on screen: colour, bloom, light shafts, a retro palette, a CRT screen, film grain and a day and night look. Every one is off until you turn it on in the settings, so the game looks exactly as it always has unless you pick one.

This page explains how the filters work and how to change them. It exists because the filters add a shader build step that the rest of the port doesn't have, and the next person to touch them needs to know it.

## What each setting does

| Setting | Choices | What it does |
| --- | --- | --- |
| PICTURE COLOUR | Off, Warm, Cool, Vivid, Faded, Retro wave | Changes the colour of the whole picture: saturation, contrast, then a tint |
| BLOOM | Off, Low, High | Bright parts of the picture glow into their surroundings |
| LIGHT SHAFTS | Off, Soft, Strong | Bright parts of the picture are smeared down from just above the top of the screen, like light through a window. Warm by day, orange at dawn and dusk, faint at night |
| RETRO PALETTE | Off, Pocket green, CGA, Sunset, Grey | Redraws the picture in 4 to 6 colours, picked by brightness, with dithering between them |
| CRT SCREEN | Off, Soft, Strong | A slightly curved screen with scanlines, an RGB dot mask and darker corners |
| FILM GRAIN | Off, Low, Medium, High | Moving noise over the picture |
| DAY AND NIGHT LOOK | Off, Gentle, Deep | Bluer, darker nights and warmer dawns and dusks, following the game's own clock |
| DAY CYCLE SPEED | Half, Normal, Double | How fast the game's day passes |

They run in this order: colour and the day and night look, then bloom and light shafts, then the palette, then the CRT screen, then grain. The touch controls are drawn after all of them, so they never change.

## How it works

FEZ draws each frame to the screen. When any filter is on, `FezPatcher` redirects the game's calls that pick where to draw (`SetRenderTarget`, `SetRenderTargets`, `GetRenderTargets` and `GetBackBufferData`), so the game draws into a texture the size of the screen instead. At the end of the frame, `FezShims/Fx.cs` draws that texture to the screen through each filter in turn. With every filter off, the redirected calls pass straight through, and nothing extra is drawn.

The day and night look and the cycle speed read FEZ's clock by reflection (`FezEngine.Services.ITimeManager`, its `DayFraction`, `CurrentTime` and `TimeFactor` properties). If the game names these differently, the log line `[Fx] clock ...` says which ones were found, and the look falls back to no tint.

## The shaders

FNA only loads shaders as Direct3D 9 effect files. The usual compilers for those run only on Windows, so the filters are written in Direct3D 9 shader assembly (`port/FezShims/Fx/*.psasm`, with the same code in HLSL in each file's comments) and built by a small Python script with no dependencies:

    python3 tools/fx/build_fx.py            # writes port/FezShims/Fx/*.fxb
    python3 tools/fx/build_fx.py --check    # fails if a .fxb doesn't match its source (CI runs this)

Each shader is a ps_2_0 pixel shader, the same shader model as FNA's own SpriteBatch shader, in a one-pass effect that sets only the pixel shader. The built `.fxb` files are committed and packed into `FezShims.dll`.

`tools/fx/validate.c` checks the built effects with MojoShader, the library FNA uses to read them, and writes each shader out as SPIR-V (what the phone's Vulkan renderer uses) or GLSL:

    cc -DMOJOSHADER_EFFECT_SUPPORT tools/fx/validate.c -I/usr/include/mojoshader -lmojoshader -o /tmp/fxcheck
    /tmp/fxcheck spirv port/FezShims/Fx/*.fxb

The first build was checked three ways: MojoShader's own assembler gives the same shader code as `build_fx.py`, every effect loads with no errors, and every shader's SPIR-V passes `spirv-val` for Vulkan 1.0.

## Cost on the phone

Each filter is one or two full-screen passes. Colour, palette, CRT and grain each read and write the screen once. Bloom and light shafts share a quarter-size bright pass, then add a few more quarter-size passes and one full-screen pass to put the glow back. The scene texture, its depth buffer and one spare texture take about 50 MB of graphics memory at 3120x1440, and only while a filter is on.

## Known limits

- Light shafts always come from just above the top middle of the picture. Following FEZ's real sun, and making the game's own god rays better, needs the game's drawing code, which a PC session reads from your copy.
- The retro palettes pick colours by brightness, like a Game Boy Camera, not by the nearest colour.
- On OpenGL ES (not used on the phone, which runs Vulkan) the CRT scanlines could lose precision on some GPUs.
