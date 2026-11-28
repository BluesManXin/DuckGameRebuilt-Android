# Packs deps/Content, lang.txt and gamecontrollerdb.txt for the Android asset manager.
Add-Type -AssemblyName System.IO.Compression.FileSystem

$root = Split-Path -Parent $PSScriptRoot
$deps = Join-Path $root "deps"
$assets = Join-Path $root "assets"
New-Item -ItemType Directory -Force $assets | Out-Null

Copy-Item (Join-Path $deps "lang.txt") (Join-Path $assets "lang.txt") -Force
Copy-Item (Join-Path $deps "gamecontrollerdb.txt") (Join-Path $assets "gamecontrollerdb.txt") -Force
$zip = Join-Path $assets "content.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }

# Use forward slashes, as required by the ZIP spec and by Java/Android.
$archive = [System.IO.Compression.ZipFile]::Open($zip, "Create")
try {
    Get-ChildItem (Join-Path $deps "Content") -Recurse -File | ForEach-Object {
        $rel = "Content/" + $_.FullName.Substring((Join-Path $deps "Content").Length + 1).Replace('\', '/')
        [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $_.FullName, $rel)
    }
    foreach ($name in @("lang.txt", "gamecontrollerdb.txt")) {
        $path = Join-Path $deps $name
        if (Test-Path $path) {
            [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $path, $name)
        }
    }
} finally {
    $archive.Dispose()
}

Get-Item $zip | Select-Object FullName, Length
