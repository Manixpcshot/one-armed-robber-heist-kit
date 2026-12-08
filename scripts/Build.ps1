[CmdletBinding()]
param([string] $OutputPath = (Join-Path $PSScriptRoot '../dist'))
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).ProviderPath
$output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputPath)
[void][IO.Directory]::CreateDirectory($output)
$compiler = Join-Path $env:SystemRoot 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $output 'HeistKit.exe'
$art = Join-Path $root 'assets/heist-cover.png'
$icons = Join-Path $root 'assets/heist-icons.png'
$sources = Get-ChildItem (Join-Path $root 'src') -Filter '*.cs' | ForEach-Object FullName
& $compiler /nologo /target:winexe /platform:x64 /optimize+ /r:System.Windows.Forms.dll /r:System.Drawing.dll "/resource:$art,HeistKit.Cover" "/resource:$icons,HeistKit.Icons" "/out:$exe" $sources
if ($LASTEXITCODE) { throw 'Heist Kit compilation failed.' }

$zip = Join-Path $output 'HeistKit-Windows.zip'
[IO.File]::Delete($zip)
Add-Type -AssemblyName System.IO.Compression.FileSystem
$package = [IO.Compression.ZipFile]::Open($zip,[IO.Compression.ZipArchiveMode]::Create)
try {
    [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($package,$exe,'HeistKit.exe')
    $bridge = Join-Path $root 'bridge'
    foreach ($file in Get-ChildItem $bridge -Recurse -File) {
        $entry = $file.FullName.Substring($bridge.Length+1).Replace('\','/')
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($package,$file.FullName,$entry)
    }
} finally { $package.Dispose() }
$installer = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'Install-HeistKit.cmd')) -replace '\r?\n', "`r`n"
[IO.File]::WriteAllText((Join-Path $output 'Install-HeistKit.cmd'),$installer,[Text.Encoding]::ASCII)
Write-Host "Built $zip"
