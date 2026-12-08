@echo off
setlocal DisableDelayedExpansion
set "HEISTKIT_INSTALLER=%~f0"
set "HEISTKIT_GAME=%~1"
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoLogo -NoProfile -Command "$ErrorActionPreference='Stop'; try { $parts=[IO.File]::ReadAllText($env:HEISTKIT_INSTALLER) -split '(?m)^# POWERSHELL PAYLOAD\r?\n',2; & ([ScriptBlock]::Create($parts[1])) } catch { [Console]::Error.WriteLine($_.Exception.Message); exit 1 }"
set "HEISTKIT_RESULT=%errorlevel%"
if not defined HEISTKIT_NO_PAUSE pause
exit /b %HEISTKIT_RESULT%
# POWERSHELL PAYLOAD
$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
Add-Type -AssemblyName System.IO.Compression.FileSystem

function Test-Game([string] $Folder) {
    $Folder -and [IO.File]::Exists((Join-Path $Folder 'OAR\Binaries\Win64\OAR-Win64-Shipping.exe'))
}
function Download-Verified([string] $Uri, [string] $Path, [string] $Hash) {
    Invoke-WebRequest -UseBasicParsing -TimeoutSec 90 -Uri $Uri -OutFile $Path
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        $stream = [IO.File]::OpenRead($Path)
        try { $actual = [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','') }
        finally { $stream.Dispose() }
    } finally { $sha.Dispose() }
    if ($actual -ne $Hash) {
        throw 'Download failed SHA-256 verification.'
    }
}

$game = $env:HEISTKIT_GAME
if (-not $game) {
    $steam = (Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction SilentlyContinue).SteamPath
    if (-not $steam) { $steam = Join-Path ${env:ProgramFiles(x86)} 'Steam' }
    $libraries = @($steam)
    $vdf = Join-Path $steam 'steamapps\libraryfolders.vdf'
    if ([IO.File]::Exists($vdf)) {
        $libraries += [regex]::Matches([IO.File]::ReadAllText($vdf), '(?m)^\s*"path"\s+"([^"]+)"') |
            ForEach-Object { $_.Groups[1].Value.Replace('\\', '\') }
    }
    foreach ($library in $libraries) {
        $candidate = Join-Path $library 'steamapps\common\One-armed robber'
        if (Test-Game $candidate) { $game = $candidate; break }
    }
}
if (-not $game) {
    $game = (Read-Host 'Paste the game folder shown by Steam > Manage > Browse local files').Trim().Trim('"')
}
if (-not (Test-Game $game)) { throw 'The selected folder does not contain One-Armed Robber.' }
$bin = (Resolve-Path (Join-Path $game 'OAR\Binaries\Win64')).ProviderPath
$loader = Join-Path $bin 'ue4ss'
$proxy = Join-Path $bin 'dwmapi.dll'
foreach ($running in Get-Process -Name 'OAR','OAR-Win64-Shipping' -ErrorAction SilentlyContinue) {
    if (-not $running.Path -or $running.Path -eq (Join-Path $bin 'OAR-Win64-Shipping.exe') -or
        $running.Path -eq (Join-Path $game 'OAR.exe')) {
        throw 'Close this copy of One-Armed Robber and run setup again.'
    }
}
$hasLoader = [IO.File]::Exists((Join-Path $loader 'UE4SS.dll')) -and [IO.File]::Exists($proxy)
if (-not $hasLoader -and ((Test-Path -LiteralPath $loader) -or (Test-Path -LiteralPath $proxy))) {
    throw 'An existing loader is incomplete or already owns dwmapi.dll. Restore that loader before installing.'
}

$destination = $env:HEISTKIT_HOME
if (-not $destination) { $destination = Join-Path $env:LOCALAPPDATA 'HeistKit' }
$destination = [IO.Path]::GetFullPath($destination)
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
$temp = Join-Path $tempRoot ('heist-kit-' + [guid]::NewGuid().ToString('N'))
if (-not $temp.StartsWith($tempRoot,[StringComparison]::OrdinalIgnoreCase)) { throw 'Invalid temporary directory.' }
[void][IO.Directory]::CreateDirectory($temp)
try {
    $repo = 'Manixpcshot/one-armed-robber-heist-kit'
    $release = Invoke-RestMethod -UseBasicParsing -TimeoutSec 30 -Uri "https://api.github.com/repos/$repo/releases/latest" -Headers @{'User-Agent'='HeistKitInstaller'}
    if ($release.draft -or $release.prerelease -or $release.tag_name -cnotmatch '^v\d+\.\d+\.\d+$') {
        throw 'GitHub did not return a stable Heist Kit release.'
    }
    $asset = @($release.assets | Where-Object { $_.name -ceq 'HeistKit-Windows.zip' -and $_.state -eq 'uploaded' })
    $url = "https://github.com/$repo/releases/download/" + $release.tag_name + '/HeistKit-Windows.zip'
    if ($asset.Count -ne 1 -or $asset[0].browser_download_url -cne $url) {
        throw 'The release is missing a verifiable Windows package.'
    }
    $digest = [regex]::Match([string]$asset[0].digest,'^sha256:([a-fA-F0-9]{64})$')
    if (-not $digest.Success) { throw 'The package is missing its GitHub SHA-256 digest.' }
    $archive = Join-Path $temp 'HeistKit.zip'
    Write-Host "Downloading Heist Kit $($release.tag_name)..."
    Download-Verified $url $archive $digest.Groups[1].Value
    $package = Join-Path $temp 'package'
    [IO.Compression.ZipFile]::ExtractToDirectory($archive,$package)
    if (-not $hasLoader) {
        $loaderZip = Join-Path $temp 'UE4SS.zip'
        $loaderPackage = Join-Path $temp 'loader'
        Write-Host 'Installing UE4SS v4.0.0...'
        Download-Verified 'https://github.com/UE4SS-RE/RE-UE4SS/releases/download/v4.0.0/UE4SS_v4.0.0.zip' $loaderZip '251AD0D1381A241750E036F5918CBF2B5D7EC58EBC608CB2DD09D459D0C81E45'
        [IO.Compression.ZipFile]::ExtractToDirectory($loaderZip,$loaderPackage)
        $order = Join-Path $loaderPackage 'ue4ss\Mods\mods.txt'
        $disabled = [IO.File]::ReadAllText($order) -replace '(?m)^([ \t]*[A-Za-z0-9_]+[ \t]*:[ \t]*)1[ \t]*\r?$', '${1}0'
        [IO.File]::WriteAllText($order,$disabled,[Text.Encoding]::ASCII)
        Copy-Item -LiteralPath (Join-Path $loaderPackage 'ue4ss') -Destination $bin -Recurse
        [IO.File]::Copy((Join-Path $loaderPackage 'dwmapi.dll'),$proxy)
    }
    $scripts = Join-Path $loader 'Mods\HeistKit\Scripts'
    [void][IO.Directory]::CreateDirectory($destination)
    $exe = Join-Path $destination 'HeistKit.exe'
    $runningKit = Get-Process -Name 'HeistKit' -ErrorAction SilentlyContinue | Where-Object Path -eq $exe
    foreach ($process in $runningKit) {
        Stop-Process -Id $process.Id
        $process.WaitForExit(3000) | Out-Null
    }
    [void][IO.Directory]::CreateDirectory($scripts)
    [IO.File]::Copy((Join-Path $package 'HeistKit\Scripts\main.lua'),(Join-Path $scripts 'main.lua'),$true)
    [IO.File]::Copy((Join-Path $package 'HeistKit\enabled.txt'),(Join-Path $scripts '..\enabled.txt'),$true)
    [IO.File]::Copy((Join-Path $package 'HeistKit.exe'),$exe,$true)
    [IO.File]::WriteAllText((Join-Path $destination 'bridge.txt'),$scripts,(New-Object Text.UTF8Encoding($false)))
    [IO.File]::WriteAllText((Join-Path $scripts 'companion-path.txt'),$exe,(New-Object Text.UTF8Encoding($false)))
    if (-not $env:HEISTKIT_TEST) {
        $shell = New-Object -ComObject WScript.Shell
        $shortcut = $shell.CreateShortcut((Join-Path ([Environment]::GetFolderPath('Programs')) 'Heist Kit.lnk'))
        $shortcut.TargetPath = $exe
        $shortcut.Arguments = '--show'
        $shortcut.WorkingDirectory = $destination
        $shortcut.Save()
        Start-Process -FilePath $exe -WorkingDirectory $destination -WindowStyle Hidden
    }
    Write-Host 'Installed. Run Heist Kit from Start if needed. Start a solo mission in One-Armed Robber and press F5.'
} finally {
    $resolvedTemp = (Resolve-Path -LiteralPath $temp).ProviderPath
    if ($resolvedTemp -eq $temp -and $resolvedTemp.StartsWith($tempRoot,[StringComparison]::OrdinalIgnoreCase)) {
        Remove-Item -LiteralPath $resolvedTemp -Recurse -Force -ErrorAction SilentlyContinue
    }
}
