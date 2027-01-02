# PocketHedron

![PocketHedron: a phone-cube icon glowing under a starry night sky](docs/brand/pockethedron-social-preview.png)

*Heavy is the fez.*

A native Android player for the Steam version of FEZ. It runs your own copy of the game on your phone. A LESONDES project.

PocketHedron is a fan project. It is not made, supported or endorsed by Polytron Corporation. FEZ, its art, music and characters belong to Polytron.

<a href="https://quiverlauncher.com/apps/fez-pockethedron">
  <img src="https://quiverlauncher.com/badges/available-on-quiver.png" alt="Available on Quiver Launcher" height="56" />
</a>

## What this repo holds

- An Android launcher that imports your copy of FEZ, patches it on the phone and runs it
- A patcher that writes patched copies of the game's .NET files, so the original FEZ.exe is never changed
- Small stand-ins (shims) for the parts of the 2016 game that newer FNA and SDL3 no longer provide
- Touch controls drawn over the game
- A PC test host used to check every level before a phone build
- A check that stops game files, decompiled code, app builds and signing keys from ever being committed

It holds no game files, no game code and no decompiled game code. You need FEZ v1.12 from Steam.

## Status

PocketHedron v1.0.1 is out. It adds the licence texts of the open source parts inside the app. It's been played on a Galaxy S26 Ultra, at about 120 fps.

Known issues:
- On-screen buttons can cover part of the map legend in landscape mode.
- Tested so far only on a Galaxy S26 Ultra.
- Steam leaderboards and achievements are off, since the game runs without Steam.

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
- FEZ v1.12 from Steam

## Install

The download is a launcher-only APK. No game files are included (FEZ v1.12 needed from Steam).

1. Download the APK from the [Releases page](https://github.com/lesondes/pockethedron/releases) and install it.
2. Zip the FEZ folder from your Steam install.
3. Open PocketHedron, tap CHOOSE FEZ ZIP, pick your file.
4. Press PLAY.

Never share an APK, folder or zip that holds your game files.

Saves stay inside the app and are not part of Android's cloud backup. Use COPY SAVES TO A FOLDER before you uninstall PocketHedron or move to a new phone.

## Check your download

Get PocketHedron only from the [Releases page](https://github.com/lesondes/pockethedron/releases). Each release has a SHA256SUMS file with the checksum of its APK. Releases are signed with the LESONDES key, whose certificate SHA-256 is:

    85:AF:78:1B:FF:EB:46:1C:17:BA:3D:99:A5:AE:FA:98:32:17:EA:08:85:A2:2E:BC:53:54:84:B6:72:4B:23:85

An APK that doesn't match its release's SHA256SUMS, or is signed with another certificate, did not come from this repo.

## Building

The build uses CelesteAndroid's FNA, SDL and native library setup. Build notes are in SPIKE_NOTES.md until a fuller guide is written. Before committing, point git at the repo's hooks so the game file check runs:

    git config core.hooksPath .githooks

The picture filter shaders are built from port/FezShims/Fx by tools/fx/build_fx.py. docs/picture-filters.md explains how.

Builds also pack the licence texts in licenses/ into the APK. licenses/README.md explains why they are needed and how to keep them current.

Keep personal details out of the repo. That means no real names or initials, personal emails, PC or phone account names, folder paths from your own PC (like a C:\Users folder or a game drive), or device model and serial numbers, in files, commit messages, issues, pull requests or release text. This repo is public, and its history keeps everything ever committed. Naming the phone a build was tested on, like Galaxy S26 Ultra, is fine. The game file check blocks some of these on its own (personal commit emails and Windows user folder paths).

## How it's made

PocketHedron is AI-assisted. It's built with Claude, and the commits keep the AI credit. Every change is tested on a phone and a PC: a Galaxy S26 Ultra, and a Windows 11 PC with an RTX 3060.

## Credits

- [CelesteAndroid](https://github.com/BelmanteGu/CelesteAndroid) by BelmanteGu, the approach, FNA setup and Android groundwork this port builds on (MIT)
- [FNA](https://github.com/FNA-XNA/FNA) by Ethan Lee and the MonoGame Team (Microsoft Public License)
- [FNA3D](https://github.com/FNA-XNA/FNA3D) by Ethan Lee, with [MojoShader](https://github.com/icculus/mojoshader) by Ryan C. Gordon (zlib)
- [FAudio](https://github.com/FNA-XNA/FAudio) by Ethan Lee, Luigi Auriemma and the MonoGame Team (zlib), with [stb_vorbis](https://github.com/nothings/stb) by Sean Barrett (MIT or public domain)
- [SDL](https://www.libsdl.org/) by Sam Lantinga and contributors (zlib), with [HIDAPI](https://github.com/libusb/hidapi) by Alan Ott, Signal 11 Software (BSD-style or the original HIDAPI licence)
- [Mono.Cecil](https://github.com/jbevain/cecil) by Jb Evain (MIT)
- [.NET](https://github.com/dotnet/runtime) and [.NET for Android](https://github.com/dotnet/android) by the .NET Foundation and Contributors (MIT)
- [HAT](https://github.com/FEZModding/HAT) by the FEZModding community, the mod loader planned for later (MIT)
- FNADroid by 0x0ade, earlier work on FNA for Android
- FEZ by Polytron Corporation

The PocketHedron icon, mascot, wordmark and banner are original LESONDES art, in docs/brand. They contain no art from FEZ.

See THIRD_PARTY_NOTICES.md.

## Licence

The code in this repo is under the MIT License (see LICENSE). Third-party components keep their own licences. Builds after v1.0.0 carry their full texts inside the APK, and the launcher shows them under OPEN SOURCE LICENCES. FEZ itself is not covered by any licence here.
