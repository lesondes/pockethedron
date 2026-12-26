# Licences of the open source parts

PocketHedron is built on open source software. This folder holds the licence text of each part that ends up inside the PocketHedron APK. Every build packs the .txt files here into the APK, together with PocketHedron's own LICENSE, and the launcher shows them under OPEN SOURCE LICENCES.

## Why the APK carries them

An APK holds compiled copies of these parts. Some of their licences ask that their notices come with every copy, so the APK has to carry them:

- The MIT License (Mono.Cecil, .NET, .NET for Android, CelesteAndroid, the Mono.Xna code in FNA, stb_vorbis) says "The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software."
- The Microsoft Public License (FNA, and the LzxDecoder code in FNA) says "If you distribute any portion of the software, you must retain all copyright, patent, trademark, and attribution notices that are present in the software."
- HIDAPI, inside SDL3, can be used under one of three licences. Its BSD-style licence asks that copies in binary form reproduce its notice. Its original licence asks only that the notice in its source files stays. Both texts are here.
- The zlib License (SDL3, FNA3D, FAudio, MojoShader) asks only that its notice stays in copies of the source. Its texts are here as well, so every part is credited in one place.

PocketHedron v1.0.0 left these texts out of its APK. Builds after v1.0.0 carry them.

## What is here

| File | Part | Licence | From |
| --- | --- | --- | --- |
| CelesteAndroid-LICENSE.txt | CelesteAndroid | MIT | CelesteAndroid repo, LICENSE |
| FNA-LICENSE.txt | FNA | Microsoft Public License (Ms-PL) | FNA 26.12, licenses/LICENSE |
| FNA-MonoXna-LICENSE.txt | Mono.Xna code in FNA | MIT | FNA 26.12, licenses/monoxna.LICENSE |
| FNA-LzxDecoder-LICENSE.txt | LzxDecoder code in FNA | Ms-PL or LGPL 2.1 (PocketHedron uses Ms-PL) | FNA 26.12, licenses/lzxdecoder.LICENSE |
| FNA3D-LICENSE.txt | FNA3D | zlib | FNA 26.12, lib/FNA3D/LICENSE |
| MojoShader-LICENSE.txt | MojoShader, inside FNA3D | zlib | FNA 26.12, lib/FNA3D/MojoShader/LICENSE.txt |
| FAudio-LICENSE.txt | FAudio | zlib | FNA 26.12, lib/FAudio/LICENSE |
| stb_vorbis-LICENSE.txt | stb_vorbis, inside FAudio | MIT or public domain | FNA 26.12, the licence at the end of lib/FAudio/src/stb_vorbis.h |
| SDL3-LICENSE.txt | SDL3 | zlib | SDL, as pinned by CelesteAndroid, LICENSE.txt |
| HIDAPI-LICENSE.txt | HIDAPI, inside SDL3 | Choice of three licences | SDL, src/hidapi/LICENSE.txt |
| HIDAPI-LICENSE-bsd.txt | HIDAPI | BSD-style | SDL, src/hidapi/LICENSE-bsd.txt |
| HIDAPI-LICENSE-orig.txt | HIDAPI | Original HIDAPI licence | SDL, src/hidapi/LICENSE-orig.txt |
| Mono.Cecil-LICENSE.txt | Mono.Cecil | MIT | Mono.Cecil 0.11.6, LICENSE.txt |
| dotnet-runtime-LICENSE.txt | .NET runtime | MIT | dotnet/runtime v10.0.16, LICENSE.TXT |
| dotnet-runtime-THIRD-PARTY-NOTICES.txt | Parts inside the .NET runtime | Several, listed in the file | dotnet/runtime v10.0.16, THIRD-PARTY-NOTICES.TXT |
| dotnet-android-LICENSE.txt | .NET for Android | MIT | dotnet/android 36.1.135, LICENSE.TXT |
| dotnet-android-THIRD-PARTY-NOTICES.txt | Parts inside .NET for Android | Several, listed in the file | dotnet/android 36.1.135, THIRD-PARTY-NOTICES.TXT |

CelesteAndroid, FNA and SDL match the pins in .github/workflows/android-release.yml, and Mono.Cecil matches port/FezPatcher/FezPatcher.csproj. The .NET runtime files match the runtime inside the v1.0.0 APK (10.0.16). The .NET for Android files come from version 36.1.135, the version of the .NET Android workload used for the test builds.

SDL3 is built with one small patch, .github/patches/sdl-android-surface.patch. The zlib License asks that altered source be plainly marked. The patch file says what it changes and why.

## Keeping them current

The files are exact copies. Don't edit them.

When the workflow's pinned CelesteAndroid or FNA version changes, copy the new licence files here. The release workflow compares the CelesteAndroid, FNA, FNA3D, MojoShader, FAudio, stb_vorbis, SDL3 and HIDAPI files with the sources it builds from, and stops if one differs. It also stops if the APK doesn't hold every .txt file here and PocketHedron's LICENSE.

The .NET SDK in the workflow and Mono.Cecil in FezPatcher.csproj are not checked this way. When either changes version, copy their files again by hand from the same places.
