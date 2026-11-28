# Building the Android port

This repository contains the Android host, the Duck Game patches, the Java SDL
glue, and prebuilt Android native libraries for arm64-v8a and x86_64.

The large third-party source checkouts and the generated `content.zip` are not
committed. They are needed only for a from-source rebuild.

## Requirements

- .NET 10 SDK + `net10.0-android` workload
- JDK 17
- Android SDK with platform 36, build-tools 35, NDK 27.2.12479018
- CMake 3.22.1 and Ninja
- Windows PowerShell for the helper scripts

## Fetch third-party sources

From the repository root:

```powershell
git clone https://github.com/TheFlyingFoool/DGR-FNA.git FNA-src
git clone https://github.com/FNA-XNA/FNA3D.git FNA3D-src
git clone https://github.com/0x0ade/FNADroid.git FNADroid-src
git clone https://github.com/libsdl-org/SDL.git SDL3-src

git -C FNA-src apply ..\patches\fna-android.patch
```

The FNA patch is required: Android's `SDL_GetBasePath()` returns
`assets:`, so FNA must use the extracted game root as its base directory.

## Native libraries

Build SDL3, FNA3D and FAudio for the ABIs you need:

```powershell
.\scripts\build-android-native.ps1 -Abi arm64-v8a
.\scripts\build-android-native.ps1 -Abi x86_64
```

The expected outputs are under `build/sdl3-*`, `build/fna3d-*` and
`build/faudio-*`. `build/sdl3-java.jar` is already committed.

## Content

The game content is shipped in `assets/content.zip`. It is generated from
`deps/Content` and is not committed because it is about 155 MB:

```powershell
.\scripts\package-content.ps1
```

## Build APK

```powershell
$env:DOTNET_ROOT='D:\dotnet'
$env:JAVA_HOME='D:\Android\jdk-17.0.21.1+2'
dotnet build android\DuckGame.Android.csproj -c Release
```

The debug-signed APK is written to:

```text
android\bin\Android\Release\net10.0-android\com.duckgame.rebuilt-Signed.apk
```

## Release

Use the same keystore for every release; changing it prevents in-app updates
from installing over the previous APK. Release tags follow the Android
versionCode:

```text
android-v9
android-v10
```

The update checker reads the latest GitHub Release, compares the tag number with
the installed `versionCode`, and opens the arm64 APK asset in the browser.
