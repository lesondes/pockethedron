# Third-party notices

PocketHedron's own code is under the MIT License (see LICENSE). The components below keep their own licences. This repo does not include their source. Builds fetch CelesteAndroid with its SDL3, and FNA 26.12 with FNA3D and FAudio, from their own repos. Mono.Cecil comes from NuGet, and .NET and .NET for Android come with the .NET SDK.

| Component | Used for | Licence | Copyright |
| --- | --- | --- | --- |
| [CelesteAndroid](https://github.com/BelmanteGu/CelesteAndroid) | FNA, SDL Java and native library setup, Android project settings | MIT | BelmanteGu and CelesteAndroid contributors |
| [FNA](https://github.com/FNA-XNA/FNA) | XNA reimplementation the game runs on | Microsoft Public License (Ms-PL) | Ethan Lee and the MonoGame Team |
| Mono.Xna code in FNA | Some of FNA's math and geometry types | MIT | The Mono.Xna Team |
| LzxDecoder in FNA | Reading compressed XNA content | Ms-PL or LGPL 2.1 (used under Ms-PL) | Stuart Caie, Ali Scissons |
| [FNA3D](https://github.com/FNA-XNA/FNA3D) | Graphics | zlib | Ethan Lee |
| [MojoShader](https://github.com/icculus/mojoshader) | Shader translation, inside FNA3D | zlib | Ryan C. Gordon |
| [FAudio](https://github.com/FNA-XNA/FAudio) | Audio | zlib | Ethan Lee, Luigi Auriemma and the MonoGame Team |
| [stb_vorbis](https://github.com/nothings/stb) | Music decoding, inside FAudio | MIT or public domain | Sean Barrett |
| [SDL3](https://www.libsdl.org/) | Window, input, sensors, Android Java glue | zlib | Sam Lantinga and contributors |
| [HIDAPI](https://github.com/libusb/hidapi) | Controller support, inside SDL3 | BSD-style, GPL 3 or the original HIDAPI licence (the BSD-style and original texts are included) | Alan Ott, Signal 11 Software |
| [Mono.Cecil](https://github.com/jbevain/cecil) | Patching the game's .NET files | MIT | Jb Evain; Novell, Inc. |
| [.NET](https://github.com/dotnet/runtime) | Runtime the app runs on | MIT, with its own third-party notices | .NET Foundation and Contributors |
| [.NET for Android](https://github.com/dotnet/android) | Android bindings and app startup | MIT, with its own third-party notices | .NET Foundation and Contributors |

SDL3 is built with one small patch, .github/patches/sdl-android-surface.patch, which fixes a crash when the app closes from the background. The zlib License asks that altered source be plainly marked, and the patch file says what it changes.

Some of these licences ask that their notices come with every copy of the software, and an APK is a copy. The MIT License says its notice "shall be included in all copies or substantial portions of the Software". The Ms-PL says "If you distribute any portion of the software, you must retain all copyright, patent, trademark, and attribution notices that are present in the software." HIDAPI's BSD-style licence asks the same for copies in binary form. So the full licence text of each component above is kept in the licenses folder and packed into the APK, and the launcher shows them under OPEN SOURCE LICENCES. licenses/README.md says where each file comes from.

PocketHedron v1.0.0 left these texts out of its APK. Builds after v1.0.0 carry them.

FEZ is © Polytron Corporation. No part of the game is included in this repo or in any PocketHedron build. Each player supplies their own copy.
