# PocketHedron

![PocketHedron: a phone-cube icon glowing under a starry night sky](docs/brand/pockethedron-social-preview.png)

*Heavy is the fez.*

A native Android port of FEZ that runs your own PC copy of the game. A LESONDES project.

PocketHedron is a fan project. It is not made, supported or endorsed by Polytron Corporation. FEZ, its art, music and characters belong to Polytron.

## What this repo holds

- An Android launcher that imports your copy of FEZ, patches it on the phone and runs it
- A patcher that writes patched copies of the game's .NET files, so the original FEZ.exe is never changed
- Small stand-ins (shims) for the parts of the 2016 game that newer FNA and SDL3 no longer provide
- Touch controls drawn over the game
- A PC test host used to check every level before a phone build
- A check that stops game files, decompiled code, app builds and signing keys from ever being committed

It holds no game files, no game code and no decompiled game code. You need to own FEZ 1.12 for PC, from Steam or GOG.

## Status

Early test builds. On a Galaxy S26 Ultra the game imports from a zip, patches on the phone, starts, plays in portrait and landscape, and keeps saves, at about 120 fps. All 161 levels load and rotate through their four views on the PC test host.

Version 1.0.0 has been played on that phone, including boxed portrait and tilt 3D. Known issue: the game crashed once when leaving the app shortly after coming back to it, which can lose progress since the last autosave.

Not confirmed yet on the phone: folder import, the save copy buttons, controller and touch switching, full play-throughs, OpenGL ES and long sessions. Steam leaderboards and achievements are off, since the game runs without Steam.

## Features

- Import FEZ from a folder or a zip, patched on the phone
- Touch controls: D-pad, optional stick in landscape, swipe to rotate the world, two fingers to look around, tap to walk to a spot
- Touch control opacity from 5% to 100%, size from 50% to 120% for each layout, and a swipe direction setting
- Landscape fills wide phone screens, with the controls and counters clear of the camera hole
- Portrait as a 16:9 picture with the controls under it, or filling the whole screen; turn the phone in game or in menus
- Tilt 3D: the sky layers shift as you tilt the phone (off, low, medium or high)
- Controllers over Bluetooth; the touch overlay hides while a controller is in use
- Copy saves out of the app and back in

## Planned

Later: a real camera tilt, a touch layout editor, and HAT mod loader support

## Requirements

- An ARM64 Android phone with Android 8 or newer (tested so far only on a Galaxy S26 Ultra)
- Your own copy of FEZ 1.12 for PC (Steam or GOG)

## Install

The download is a launcher-only APK, with no game files in it:

1. Install the APK from the [Releases page](https://github.com/lesondes/pockethedron/releases).
2. Copy your FEZ install folder to the phone, or zip it first.
3. Open PocketHedron, pick the folder or zip, and let it import and patch the game.

Never share an APK, folder or zip that holds your game files.

## Building

The build uses CelesteAndroid's FNA, SDL and native library setup. Build notes are in SPIKE_NOTES.md until a fuller guide is written. Before committing, point git at the repo's hooks so the game file check runs:

    git config core.hooksPath .githooks

## Credits

- [CelesteAndroid](https://github.com/BelmanteGu/CelesteAndroid) by BelmanteGu, the approach, FNA setup and Android groundwork this port builds on (MIT)
- [FNA](https://github.com/FNA-XNA/FNA) by Ethan Lee and the MonoGame Team (Microsoft Public License)
- [FNA3D](https://github.com/FNA-XNA/FNA3D) and [FAudio](https://github.com/FNA-XNA/FAudio) by Ethan Lee and contributors (zlib)
- [SDL](https://www.libsdl.org/) (zlib)
- [Mono.Cecil](https://github.com/jbevain/cecil) by Jb Evain (MIT)
- [HAT](https://github.com/FEZModding/HAT) by the FEZModding community, the mod loader planned for later (MIT)
- FNADroid by 0x0ade, earlier work on FNA for Android
- FEZ by Polytron Corporation

The PocketHedron icon, mascot, wordmark and banner are original LESONDES art, in docs/brand. They contain no art from FEZ.

See THIRD_PARTY_NOTICES.md.

## Licence

The code in this repo is under the MIT License (see LICENSE). Third-party components keep their own licences. FEZ itself is not covered by any licence here.
