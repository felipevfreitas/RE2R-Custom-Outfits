# Builds the converter release download, converter-cs\bin\release\Wardrobe-Converter.zip:
#   Wardrobe-Converter.exe and its .config at the root of the zip (no wrapping folder), the libraries in lib\
#   (App.config points the program there).
# There is no single-file .exe any more: Costura.Fody packed the libraries inside it, and Defender's machine
# learning deleted it as Trojan:Win32/Wacatac.B!ml (VirusTotal: 12/67, against 6/66 for the folder).
# With -Publish it also creates the GitHub release v<version> (needs gh, logged in).
# The version comes from <Version> in App\App.csproj. -Notes: what changed in this version (Markdown).
param([switch]$Publish, [string]$Notes = '')
$ErrorActionPreference = 'Stop'

$root = $PSScriptRoot
$app = Join-Path $root 'App\App.csproj'
$version = ([xml](Get-Content $app -Raw)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if (-not $version) { throw 'No <Version> in App.csproj' }

$out = Join-Path $root 'bin\release'
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
$folder = Join-Path $out 'files'

dotnet build $app -c Release --no-incremental -o $folder
if ($LASTEXITCODE) { throw 'build failed' }

# the .config is needed (lib probing and binding redirects); package docs are not
Get-ChildItem $folder -Include *.xml, *.pdb -Recurse | Remove-Item -Force
$config = Join-Path $folder 'Wardrobe-Converter.exe.config'
if (-not (Select-String -Path $config -Pattern 'privatePath="lib"' -Quiet)) { throw '.exe.config without the lib probing' }
$lib = New-Item (Join-Path $folder 'lib') -ItemType Directory
Get-ChildItem $folder -Filter *.dll | Move-Item -Destination $lib

$zip = Join-Path $out 'Wardrobe-Converter.zip'
# entries written one by one: ZipFile.CreateFromDirectory on .NET Framework names them with '\'
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::Open($zip, 'Create')
try {
    foreach ($f in Get-ChildItem $folder -File -Recurse) {
        $name = $f.FullName.Substring($folder.Length + 1).Replace('\', '/')
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $f.FullName, $name, 'Optimal')
    }
} finally { $archive.Dispose() }

Write-Host ''
Write-Host ('Converter {0}: {1}  {2:N1} MB' -f $version, $zip, ((Get-Item $zip).Length / 1MB))

if ($Publish) {
    $body = @"
Download **Wardrobe-Converter.zip**, extract it to a folder and run ``Wardrobe-Converter.exe``.

$Notes
"@
    gh release create "v$version" $zip --title "Wardrobe Converter $version" --notes $body
    if ($LASTEXITCODE) { throw 'gh release create failed' }
}
