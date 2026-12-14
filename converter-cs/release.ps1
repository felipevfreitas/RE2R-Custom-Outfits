# Builds the two downloads of a converter release into converter-cs\bin\release:
#   Wardrobe-Converter.exe  single file (Costura embeds the libraries in the .exe)
#   Wardrobe-Converter.zip  folder version: the .exe with the libraries next to it (no Costura).
#                           Antivirus heuristics flag the single file more often.
# With -Publish it also creates the GitHub release v<version> with both files (needs gh, logged in).
# The version comes from <Version> in App\App.csproj.
# -Notes: what changed in this version (Markdown), added after the downloads table.
param([switch]$Publish, [string]$Notes = '')
$ErrorActionPreference = 'Stop'

$root = $PSScriptRoot
$app = Join-Path $root 'App\App.csproj'
$version = ([xml](Get-Content $app -Raw)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if (-not $version) { throw 'No <Version> in App.csproj' }

$out = Join-Path $root 'bin\release'
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
$single = Join-Path $out 'single'
$folder = Join-Path $out 'Wardrobe Converter'

# --no-incremental: both builds share obj\, and a reused obj\ exe would carry the other build's weaving
dotnet build $app -c Release --no-incremental -o $single
if ($LASTEXITCODE) { throw 'single-file build failed' }
dotnet build $app -c Release --no-incremental -p:DisableFody=true -o $folder
if ($LASTEXITCODE) { throw 'folder build failed' }

# the folder version needs the .config (binding redirects); package docs are not needed
Get-ChildItem $folder -Include *.xml, *.pdb -Recurse | Remove-Item -Force
if (-not (Test-Path (Join-Path $folder 'Wardrobe-Converter.exe.config'))) { throw 'folder version has no .exe.config' }

$exe = Join-Path $out 'Wardrobe-Converter.exe'
$zip = Join-Path $out 'Wardrobe-Converter.zip'
Copy-Item (Join-Path $single 'Wardrobe-Converter.exe') $exe
# entries written one by one: ZipFile.CreateFromDirectory on .NET Framework names them with '\'
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::Open($zip, 'Create')
try {
    foreach ($f in Get-ChildItem $folder -File -Recurse) {
        $name = 'Wardrobe Converter/' + $f.FullName.Substring($folder.Length + 1).Replace('\', '/')
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $f.FullName, $name, 'Optimal')
    }
} finally { $archive.Dispose() }

Write-Host ''
Write-Host "Converter $version"
Get-Item $exe, $zip | ForEach-Object { Write-Host ('  {0}  {1:N1} MB' -f $_.Name, ($_.Length / 1MB)) }

if ($Publish) {
    $body = @"
| Download | |
|---|---|
| **Wardrobe-Converter.zip** | **Main version.** Extract it and run ``Wardrobe-Converter.exe`` from the folder. |
| **Wardrobe-Converter.exe** | Single file. It works just as well, but some antivirus programs wrongly flag it as a virus because the libraries are packed inside the ``.exe``. |

$Notes
"@
    gh release create "v$version" $exe $zip --title "Wardrobe Converter $version" --notes $body
    if ($LASTEXITCODE) { throw 'gh release create failed' }
}
