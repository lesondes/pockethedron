#!/usr/bin/env bash
# Builds SDL3, FNA3D and FAudio for Android arm64 with the NDK and copies the
# .so files to work/CelesteAndroid/natives/android-arm64, where FezAndroid.csproj
# looks for them. Same steps as CelesteAndroid's scripts/build-natives-android.ps1
# (MIT), written for a Linux runner.
#   build-natives-android.sh <CelesteAndroid dir>
set -euo pipefail
root=${1:?CelesteAndroid folder}
ndk=${ANDROID_NDK_HOME:?ANDROID_NDK_HOME is not set}
toolchain="$ndk/build/cmake/android.toolchain.cmake"
[ -f "$toolchain" ] || { echo "No NDK toolchain at $toolchain" >&2; exit 1; }

build="$root/build/android-arm64"
out="$root/natives/android-arm64"
mkdir -p "$build" "$out"

# Fixes SDL needs that no release has yet. Skipped when already applied.
sdl_patch="$(cd "$(dirname "$0")/../patches" && pwd)/sdl-android-surface.patch"
if ! git -C "$root/external/SDL" apply --reverse --check "$sdl_patch" 2>/dev/null; then
  git -C "$root/external/SDL" apply "$sdl_patch"
fi

common=(-G Ninja
  "-DCMAKE_TOOLCHAIN_FILE=$toolchain"
  -DANDROID_ABI=arm64-v8a
  -DANDROID_PLATFORM=android-26
  # 16 KB pages (Android 15 and newer); harmless on 4 KB devices.
  -DANDROID_SUPPORT_FLEXIBLE_PAGE_SIZES=ON
  -DCMAKE_BUILD_TYPE=Release)

cmake_build() {
  local name=$1 src=$2; shift 2
  echo "=== $name ==="
  cmake -S "$src" -B "$build/$name" "${common[@]}" "$@"
  cmake --build "$build/$name" --parallel
}

cmake_build SDL3 "$root/external/SDL" \
  -DSDL_SHARED=ON -DSDL_STATIC=OFF -DSDL_TEST_LIBRARY=OFF -DSDL_TESTS=OFF -DSDL_EXAMPLES=OFF
sdl=(-DBUILD_SDL3=ON "-DSDL3_INCLUDE_DIRS=$root/external/SDL/include" "-DSDL3_LIBRARIES=$build/SDL3/libSDL3.so")
cmake_build FNA3D "$root/external/FNA/lib/FNA3D" "${sdl[@]}"
cmake_build FAudio "$root/external/FNA/lib/FAudio" "${sdl[@]}"

strip="$ndk/toolchains/llvm/prebuilt/linux-x86_64/bin/llvm-strip"
for so in "$build/SDL3/libSDL3.so" "$build/FNA3D/libFNA3D.so" "$build/FAudio/libFAudio.so"; do
  cp "$so" "$out/"
  "$strip" --strip-unneeded "$out/$(basename "$so")"
done
ls -l "$out"
