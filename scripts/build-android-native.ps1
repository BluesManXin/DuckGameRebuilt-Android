# Builds the three native libraries used by the Android port.
# Requires: ANDROID_NDK_HOME, cmake/ninja from the SDK, SDL3 source at ..\SDL3-src,
# FNA3D source at ..\FNA3D-src and FAudio at ..\FNA-src\lib\FAudio.

param(
    [string]$Abi = "arm64-v8a",
    [string]$OutSuffix = "arm64"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$sdk = $env:ANDROID_HOME
if (-not $sdk) { $sdk = "D:\Android\Sdk" }
$ndk = $env:ANDROID_NDK_HOME
if (-not $ndk) { $ndk = Join-Path $sdk "ndk\27.2.12479018" }
$cmake = Join-Path $sdk "cmake\3.22.1\bin\cmake.exe"
$ninja = Join-Path $sdk "cmake\3.22.1\bin\ninja.exe"
$toolchain = Join-Path $ndk "build\cmake\android.toolchain.cmake"

function Build-Native([string]$source, [string]$build, [string[]]$extra) {
    & $cmake -S $source -B $build -G Ninja `
        "-DCMAKE_TOOLCHAIN_FILE=$toolchain" `
        "-DANDROID_ABI=$Abi" "-DANDROID_PLATFORM=android-24" `
        "-DCMAKE_BUILD_TYPE=Release" "-DCMAKE_MAKE_PROGRAM=$ninja" @extra
    & $cmake --build $build --parallel 8
}

Build-Native "$root\SDL3-src" "$root\build\sdl3-$OutSuffix" @(
    "-DSDL_SHARED=ON", "-DSDL_STATIC=OFF", "-DSDL_TESTS=OFF",
    "-DSDL_EXAMPLES=OFF", "-DSDL_INSTALL=OFF"
)
Build-Native "$root\FNA3D-src" "$root\build\fna3d-$OutSuffix" @(
    "-DBUILD_SDL3=ON",
    "-DSDL3_INCLUDE_DIRS=$root/SDL3-src/include",
    "-DSDL3_LIBRARIES=$root/build/sdl3-$OutSuffix/libSDL3.so"
)
Build-Native "$root\FNA-src\lib\FAudio" "$root\build\faudio-$OutSuffix" @(
    "-DBUILD_SDL3=ON",
    "-DSDL3_INCLUDE_DIRS=$root/SDL3-src/include",
    "-DSDL3_LIBRARIES=$root/build/sdl3-$OutSuffix/libSDL3.so"
)
