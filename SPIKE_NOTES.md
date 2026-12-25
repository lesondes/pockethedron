# FEZ Android spike notes (Dec 24, 2026)

## Result: PASS
FEZ 1.12 (Steam) reached its title screen on the phone, then went further: save slot menu, main menu,
new game, Gomez walking in his room, and a trip to the home screen and back (it resumed on the pause menu).

- Phone: SM-S948U, "S26 Ultra" (not the base S26 in the report). Android 16, SM8850, 3120x1440, Adreno 840.
- Renderer: Vulkan through SDL_GPU. Preloading took about 2 seconds.
- Memory: about 1.1 GB total PSS at the save menu. FEZ keeps its .pak files in RAM.
- Captures: `captures/` (kept out of git because they show game art).

## How it works
FEZ.exe and its DLLs are .NET code, so nothing was decompiled into the build or rewritten.
`port/FezPatcher` writes patched copies of the game DLLs, repointing a few references to `port/FezShims`.
`port/FezDesktop` runs the result on the PC; `port/FezAndroid` runs it on the phone.

| Problem | Fix |
|---|---|
| Music used old FNA's Vorbisfile (needs a native library) | Same API rebuilt on the stb_vorbis inside FAudio |
| FEZ calls SDL2 directly; current FNA uses SDL3 | Small stand-in. Reports "Linux", so saves follow XDG_DATA_HOME, set to the app's private storage |
| FEZ reads GPU limits from a removed FNA internal (IGLDevice) | InitializeCapabilities replaced |
| Removed DisplayMode comparison | Replaced |
| Steam | SteamAPI.Init returns false; FEZ has its own no-Steam path. Leaderboards and achievements are greyed out |
| Windows-only error dialog, Bitmap field, msvcrt memcpy | Stubbed or replaced |
| 32-bit flag on the game files | Cleared |

## Crashes found on the phone, one cause
1. Starting a new game: `GraphicsDevice.SetVertexBuffers`, "This method does not accept null".
2. Walking through the first doorway (found by D): `Texture2D.GetData` in SkyHost.InitializeSky, "The rectangle is too large or too small".

Both come from the FNA commit CelesteAndroid pins (7c26942, Sept 23 2026), which sits in a run of new strictness checks.
FNA later fixed the first and reverted the second (39d1e9e). It also fixed the "Disposing target that is still bound" exit error (7342fe5).
Fix: use the FNA 26.12 release (ee5f78d) in `work/CelesteAndroid/external/FNA`, with FNA3D and FAudio rebuilt from it.
Avoid FNA master for now: 4bac79f (after 26.12) forbids changing a used DepthStencilState, which FEZ may do (not checked).

## All-levels sweep (PC)
`FezDesktop ... --sweep part parts start` loads every level with FEZ's own loader and rotates through all four views.
FNA 26.12: 161 of 161 levels, no crashes or load failures. It does not cover puzzles, cutscenes, menus, warps or the ending.

## Differences from the brief
- CelesteAndroid was not built unchanged. It needs a copy of Celeste and an FMOD download behind an account.
  Its native build script ran unchanged, and its FNA, SDL Java code and project settings are what the PocketHedron app uses.
- Patching ran on the PC. The real port should do it on the phone.
- Game files were copied over adb. There is no import screen yet.

## Not tested
- The doorway fix on the phone itself (the sweep ran on the PC).
- On the phone: world rotation, outdoor levels, save and reload, frame rate, long sessions, OpenGL ES, normal exit.

D confirmed on the phone: sound works. The log shows a PS5 controller connected and recognised.

## Known issues looked up
- CelesteAndroid: needs forced landscape (#4, #8), invariant culture (#2), Esc acting as Back (#5), first-time JIT stutter (#13).
  The first two are handled in the spike app. Its docs say FNA polls only the first touch device, which matters for touch.
- FNA/FNA3D trackers: no open Android rendering bug found. HAT: changing save slots crashes (#40), relevant to later mod support.

## Installed (all in `tools/`; delete the folder to remove)
.NET SDK 10.0.405 with Android workload 36.1.135, Android platform 36, build-tools 36.0.0, platform-tools 37.0.3,
CMake 3.31.6 with Ninja, NDK 27.3.13750724, ilspycmd 11.3.0, FNA nightly Windows libraries, NuGet packages. Existing Java 21 was used.
One exception to "nothing on C:": the Android build tools wrote a 3.5 KB debug signing key to
`%LOCALAPPDATA%\Xamarin\Mono for Android\debug.keystore`. Keep it while the test app is installed, or updates will need an uninstall first.
On the phone: "Fez Spike" (com.lesondes.fezspike), about 400 MB with game files. Uninstall it like any app.

## Effort
Base port, controller first: was 25 to 50 h at 60%. Now 12 to 25 h at 75%, same scale as the report.
Left to do: import screen, on-phone patching, controller check, save and reload, exit handling, and playing through the game to find
more old-versus-new FNA differences. That last one is the main unknown.

## Repeat the build (Git Bash, from this folder)
    . tools/env.sh
    cd port/FezDesktop && dotnet build
    bin/Debug/net10.0/win-x64/FezDesktop.exe ../../work/fez-game ../../work/patched ../../work/userdata   # patches, then runs
    cd ../FezAndroid && dotnet build -p:AndroidSdkDirectory=$ANDROID_HOME -p:JavaSdkDirectory="$JAVA_HOME"
Then install the APK and copy `Content` to files/game and `work/patched` to files/patched with run-as.


## v0.8 test build (2026-12-24)

Label "Tarboosh" (a guess, package id still com.lesondes.fezspike so the save carries over).

**New**
- Launcher: import FEZ from a folder or zip, patch it on the phone, play, copy saves out and in, settings.
- Touch: D-pad in both layouts by default (FEZ's own hints show a D-pad), stick optional in landscape. FEZ style pixel buttons.
- Opacity 20 to 100% in 20% steps (default 40), three sizes per layout, screen auto/landscape/portrait, tap to go on/off, swipe direction.
- Full-screen portrait. Rotating works in game and in menus. The map and inventory hold the orientation while open.
- Swipe rotates the view. Two fingers look around. Tap walks there, then talks or enters a door.
- The overlay hides when a controller is used and returns on touch.

**Found and fixed**
- Original DLLs next to Content were loaded instead of the patched ones: they now go in files/game/original.
- Cecil needed mscorlib to write some enum constants, which a phone does not have: written as plain numbers.
- Camera divided by zero if the screen changed size during the intro: guarded in set_PixelsPerTrixel.
- Menus kept their old size and tap areas after rotating: Rescale and RenderToTexture are called again.
- Debug FNA stops on NaN matrices, and opening the inventory makes a harmless one. The builds now use release FNA.

**Checked on PC:** all 161 levels (see work/sweep*.log), new game, movement, jump, tap to go, door, swipe rotate, map, inventory, pause, rotating in menus and in game.
**Checked on the phone:** zip import, patching, start, portrait title, about 120 fps in D's own session, save kept.
**Not checked on the phone:** the final update itself (D-pad in landscape), menus after rotating, folder import, save copy buttons, the in-game settings button, controller and touch switching.
**Known:** in portrait the map's button help is cut off at the right, and the map legend sits under the D-pad. Tap to go does not plan routes.


## v1.0.0 test build (2026-12-25)

App id com.lesondes.pockethedron, so Android installs it beside the old test app. FEZ has to be imported once more; saves can move over with the copy buttons.

**New**
- Portrait: a 16:9 picture between black bars with the controls under it (default), or the full screen as in v0.8. Uses FEZ's own letterbox fields.
- Landscape: controls and the cube and key counters keep clear of the camera hole.
- Tilt 3D (`port/FezShims/Tilt.cs`): the gyroscope moves an imagined eye; stars, sky layers and clouds slide by depth, the level stays put. Whatever way the phone is held slowly becomes the middle. No sky, no effect, so most indoor rooms look the same.

- Touch controls: opacity 5 to 100% (icons now fade too), size 50 to 120% for each layout. 120% is as large as they go before they touch. Swipe and tap distances no longer change with the size.

**Found and fixed**
- Startup logos were stretched if the phone turned after the game started: FEZ shapes them once. `Logos.cs` shapes them for each frame. The Trixel cube was also cropped in full-screen portrait.
- Continue could leave the game stuck in its intro state: no touch controls, no pause menu. A race in FEZ between the first drawn frame and the end of loading; 4 of 7 runs here. Fixed in Intro.UpdateLogo.
- A music fade while a stream was opening could end the game (OggStream.SyncAllFilter, no sound object yet). Seen once in 6 runs. Fades now skip streams that are not ready.

- Crash when the app closes from the background (seen once on the S26 Ultra, in vkDestroySurfaceKHR). Bug in SDL 3.4.16, also in its main branch on 2026-12-25: with the window gone, SDL destroys the Vulkan surface, fails to make a new one and keeps the old handle, so closing destroys it twice. Patched by `.github/patches/sdl-android-surface.patch`, which the native build script applies. On Windows, apply it with `git -C work/CelesteAndroid/external/SDL apply --ignore-whitespace <patch>` before the CelesteAndroid script. Not checked on a phone yet.

**Checked on PC, at the phone's own 3120x1440 and 1440x3120:** Continue 8 of 8 after the fixes, save and reload after a full restart, rotating, map, pause, switching portrait mode in game, tilt with a still camera.
All 161 levels load and rotate. One sweep part crashed on its way into TRIAL\NATURE_HUB (culling during a load, with six copies of the game running) and passed when run again; the sweep forces loads from its own thread, so this looks like the test, but it is not proven.
**Not checked on the phone:** all of the above. The tilt direction and strength can only be judged there.
**Known:** in full-screen portrait the map's button help is still cut off, and the D-pad covers the map legend there and in landscape. Boxed portrait has neither problem.
FEZ.exe, Steam 1.12, SHA-1: 74f4d81a9465a6ab00aec186b3ca0d6bcdc5bd39
