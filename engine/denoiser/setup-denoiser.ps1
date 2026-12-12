<#
.SYNOPSIS
One-command setup of the optional DLSS Ray Reconstruction denoiser plugin (docs/dlss-ray-reconstruction.md), Windows.

.DESCRIPTION
  setup-denoiser.ps1 [-GameDir <dir>] [-AcceptNvidiaLicence]
  setup-denoiser.ps1 -Uninstall [-GameDir <dir>]

Steps, in this order; it stops at the first one that is not right:
  1. checks the graphics card and driver (an NVIDIA RTX card, driver 580 or newer) before anything is downloaded;
  2. checks for the Microsoft C++ Build Tools (vswhere) and the Vulkan headers (the Vulkan SDK, VULKAN_SDK); when one is
     missing it prints the winget command to install it and stops. It never installs anything itself;
  3. downloads NVIDIA's LICENSE.txt of the DLSS SDK (github.com/NVIDIA/DLSS) and shows it; nothing else is downloaded until
     you type yes. -AcceptNvidiaLicence skips the question, for your own automation only;
  4. downloads the SDK files the build needs (about 50 MB) from NVIDIA's repository and checks every file against the
     SHA-256 in sdk-pin.txt next to this script;
  5. builds the plugin with the same cl command as build.sh and installs pt_denoiser.dll and NVIDIA's Ray Reconstruction
     model library (nvngx_dlssd.dll) into <game dir>\denoiser.
This project distributes no NVIDIA file: the SDK is downloaded and the plugin built here, on your machine, under your own
agreement with NVIDIA. The plugin you build is for your own install; do not share it.
-Uninstall removes exactly the files this script installed and the folder it keeps its download and build in. Running it
again is safe: files already downloaded that match their SHA-256 are not fetched again.

Game dir: the folder of MS2Godot.exe; by default the folder above this script's folder.
Download and build folder: %APPDATA%\Godot\app_userdata\MS2Godot\denoiser-setup.

Test hooks (tools/release/test_setup_denoiser.py; not for players): MS2_SETUP_GPU_LIST (a file of "name, driver" lines
instead of nvidia-smi), MS2_SETUP_BASE_URL, MS2_SETUP_PIN, MS2_SETUP_DATA_DIR, MS2_SETUP_SKIP_TOOLCHAIN_CHECK=1.
#>
[CmdletBinding()]
param(
    [string]$GameDir = '',
    [switch]$AcceptNvidiaLicence,
    [switch]$Uninstall
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'   # Invoke-WebRequest is very slow with its progress bar on Windows PowerShell 5.1
$MinDriver = 580
$here = Split-Path -Parent $MyInvocation.MyCommand.Path

function Stop-Setup([string]$msg) {
    [Console]::Error.WriteLine("setup-denoiser: $msg")
    exit 1
}

# --- where things are ------------------------------------------------------------------------------------------------
if (-not $GameDir) {
    $GameDir = Split-Path -Parent $here
    if (-not (Test-Path (Join-Path $GameDir 'MS2Godot.exe'))) {
        Stop-Setup "no MS2Godot.exe in $GameDir : run this from the release package's denoiser-setup folder, or pass -GameDir <the folder of MS2Godot.exe>"
    }
}
if (-not (Test-Path -PathType Container $GameDir)) { Stop-Setup "$GameDir is not a folder" }
$GameDir = (Resolve-Path $GameDir).Path
if ($env:MS2_SETUP_DATA_DIR) { $work = $env:MS2_SETUP_DATA_DIR }
else { $work = Join-Path $env:APPDATA 'Godot\app_userdata\MS2Godot\denoiser-setup' }
$manifest = Join-Path $work 'installed.txt'
$marker = Join-Path $work '.made-by-setup-denoiser'
$pin = if ($env:MS2_SETUP_PIN) { $env:MS2_SETUP_PIN } else { Join-Path $here 'sdk-pin.txt' }

# --- uninstall -------------------------------------------------------------------------------------------------------
if ($Uninstall) {
    if (-not (Test-Path $manifest)) {
        Write-Output "Nothing to remove: this script has not installed anything for this user (no $manifest)."
        exit 0
    }
    foreach ($f in Get-Content $manifest) {
        if ($f -and (Test-Path -PathType Leaf $f)) {
            Remove-Item -LiteralPath $f -Force; Write-Output "removed $f"
            $dd = Split-Path -Parent $f
            if (-not (Get-ChildItem -Force $dd)) { Remove-Item -LiteralPath $dd; Write-Output "removed $dd" }
        }
    }
    if (Test-Path $marker) { Remove-Item -LiteralPath $work -Recurse -Force; Write-Output "removed $work" }
    Write-Output "Uninstalled. The plugin's own log folder in the game's user folder (denoiser) is left alone; delete it if you like."
    exit 0
}

# --- 1. card and driver ----------------------------------------------------------------------------------------------
$gpus = @()
if ($env:MS2_SETUP_GPU_LIST) {
    if (-not (Test-Path $env:MS2_SETUP_GPU_LIST)) { Stop-Setup 'MS2_SETUP_GPU_LIST: no such file' }
    $gpus = @(Get-Content $env:MS2_SETUP_GPU_LIST | Where-Object { $_ })
} else {
    $smi = Get-Command nvidia-smi.exe -ErrorAction SilentlyContinue
    if (-not $smi -and (Test-Path "$env:ProgramFiles\NVIDIA Corporation\NVSMI\nvidia-smi.exe")) {
        $smi = Get-Item "$env:ProgramFiles\NVIDIA Corporation\NVSMI\nvidia-smi.exe"
    }
    if ($smi) {
        $path = if ($smi.Source) { $smi.Source } else { $smi.FullName }
        $gpus = @(& $path --query-gpu=name,driver_version --format=csv,noheader 2>$null | Where-Object { $_ })
    }
    if (-not $gpus) {
        # no nvidia-smi: the display driver's own version (32.0.15.8097 is NVIDIA driver 580.97)
        foreach ($v in Get-CimInstance Win32_VideoController | Where-Object { $_.Name -like '*NVIDIA*' }) {
            $digits = ($v.DriverVersion -replace '\.', '')
            $tail = $digits.Substring([Math]::Max(0, $digits.Length - 5))
            $gpus += ('{0}, {1}.{2}' -f $v.Name, $tail.Substring(0, $tail.Length - 2), $tail.Substring($tail.Length - 2))
        }
    }
}
if (-not $gpus) { Stop-Setup 'no NVIDIA graphics card found. Ray Reconstruction needs an NVIDIA RTX card with NVIDIA''s own driver.' }
$foundRtx = $false; $foundOld = ''
foreach ($line in $gpus) {
    $i = $line.LastIndexOf(',')
    $name = $line.Substring(0, $i).Trim(); $drv = $line.Substring($i + 1).Trim()
    Write-Output "graphics card: $name, driver $drv"
    if ($name -match '(^|[^A-Za-z])RTX([^A-Za-z]|$)') {
        $major = 0
        if ([int]::TryParse(($drv -split '\.')[0], [ref]$major) -and $major -ge $MinDriver) { $foundRtx = $true; break }
        $foundOld = "$name (driver $drv)"
    }
}
if (-not $foundRtx) {
    if ($foundOld) { Stop-Setup "the NVIDIA driver of $foundOld is too old: Ray Reconstruction needs driver $MinDriver or newer. Update the NVIDIA driver and run this again." }
    Stop-Setup 'no NVIDIA RTX card found. Ray Reconstruction runs only on GeForce RTX / NVIDIA RTX cards. Nothing was downloaded.'
}

# --- 2. MSVC and Vulkan headers --------------------------------------------------------------------------------------
$vsPath = $null; $vkInclude = $null
if ($env:MS2_SETUP_SKIP_TOOLCHAIN_CHECK -ne '1') {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (Test-Path $vswhere) {
        $vsPath = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
    }
    if (-not $vsPath) {
        Stop-Setup ("the Microsoft C++ Build Tools are not installed. Install them (this script never installs anything), then run it again:`n" +
            '  winget install --id Microsoft.VisualStudio.2022.BuildTools --override "--passive --wait --add Microsoft.VisualStudio.Workload.VCTools --includeRecommended"')
    }
    if ($env:VULKAN_SDK -and (Test-Path (Join-Path $env:VULKAN_SDK 'Include\vulkan\vulkan.h'))) {
        $vkInclude = Join-Path $env:VULKAN_SDK 'Include'
    } else {
        Stop-Setup ("the Vulkan headers (the Vulkan SDK) are not installed. Install them, open a new PowerShell window and run this again:`n" +
            '  winget install --id KhronosGroup.VulkanSDK')
    }
}

# --- pins ------------------------------------------------------------------------------------------------------------
if (-not (Test-Path $pin)) { Stop-Setup "missing $pin (the file that names the SDK files and their SHA-256 sums)" }
$pins = @(); $repo = ''; $commit = ''; $version = ''
foreach ($l in Get-Content $pin) {
    if (-not $l -or $l.StartsWith('#')) { continue }
    $p = $l -split '\s+', 3
    switch ($p[0]) {
        'repo' { $repo = $p[1] }
        'commit' { $commit = $p[1] }
        'version' { $version = $p[1] }
        default { $pins += [pscustomobject]@{ Sum = $p[0]; Plat = $p[1]; Path = $p[2] } }
    }
}
$base = if ($env:MS2_SETUP_BASE_URL) { $env:MS2_SETUP_BASE_URL } else { "https://raw.githubusercontent.com/$repo/$commit" }
$sdk = Join-Path $work 'sdk'
New-Item -ItemType Directory -Force -Path $work | Out-Null
New-Item -ItemType File -Force -Path $marker | Out-Null

function Get-Pinned($e) {
    $dest = Join-Path $sdk ($e.Path -replace '/', '\')
    if ((Test-Path $dest) -and ((Get-FileHash -Algorithm SHA256 $dest).Hash.ToLower() -eq $e.Sum)) { return }
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $dest) | Out-Null
    Write-Output "downloading $($e.Path)"
    $part = "$dest.part"
    try { Invoke-WebRequest -UseBasicParsing -Uri "$base/$($e.Path)" -OutFile $part }
    catch { Remove-Item -Force -ErrorAction SilentlyContinue $part; Stop-Setup "download failed: $base/$($e.Path)" }
    $got = (Get-FileHash -Algorithm SHA256 $part).Hash.ToLower()
    if ($got -ne $e.Sum) {
        Remove-Item -Force $part
        Stop-Setup "SHA-256 of $($e.Path) does not match the pinned value (got $got, expected $($e.Sum)). Nothing was built. NVIDIA may have changed the file: report this to the MS2Godot project."
    }
    Move-Item -Force $part $dest
}

# --- 3. licence ------------------------------------------------------------------------------------------------------
$lic = $pins | Where-Object { $_.Path -eq 'LICENSE.txt' } | Select-Object -First 1
if (-not $lic) { Stop-Setup "$pin has no LICENSE.txt line" }
Get-Pinned $lic
Write-Output ''
Write-Output "The NVIDIA DLSS SDK $version comes under NVIDIA's licence, below. It is your own agreement with NVIDIA."
Write-Output 'Nothing else of NVIDIA''s is downloaded until you accept it.'
Write-Output ''
Get-Content (Join-Path $sdk 'LICENSE.txt') | Out-Host
Write-Output ''
if ($AcceptNvidiaLicence) {
    Write-Output 'NVIDIA licence accepted with -AcceptNvidiaLicence.'
} else {
    $answer = Read-Host 'Do you accept the NVIDIA licence above? Type yes to download the SDK and build the plugin'
    if ($answer -ne 'yes') { Stop-Setup 'the NVIDIA licence was not accepted; nothing was downloaded or built. (Run again and type yes to accept.)' }
}

# --- 4. SDK files ----------------------------------------------------------------------------------------------------
foreach ($e in $pins) {
    if ($e.Plat -notin @('all', 'windows') -or $e.Path -eq 'LICENSE.txt') { continue }
    Get-Pinned $e
}

# --- 5. build and install --------------------------------------------------------------------------------------------
$out = Join-Path $work 'out'
if (Test-Path $out) { Remove-Item -Recurse -Force $out }
New-Item -ItemType Directory -Force -Path $out | Out-Null
$src = Join-Path $here 'ngx\pt_denoiser_ngx.cpp'
$ngxLib = Join-Path $sdk 'lib\Windows_x86_64\x64\nvsdk_ngx_s.lib'
$model = Join-Path $sdk 'lib\Windows_x86_64\rel\nvngx_dlssd.dll'
Write-Output 'building the plugin...'
# the same cl command as engine\denoiser\build.sh (PLATFORM=windows), in the x64 build environment
$vcvars = Join-Path $vsPath 'VC\Auxiliary\Build\vcvars64.bat'
$fwd = { param($p) $p -replace '\\', '/' }   # cl takes forward slashes, and a trailing backslash would escape the closing quote
$cl = ('cl /nologo /std:c++17 /O2 /EHsc /MT /LD "/I{0}" "/I{1}" "{2}" "/Fe{3}" "/Fo{4}/" /link "{5}"' -f
    (& $fwd (Join-Path $sdk 'include')), (& $fwd $vkInclude), (& $fwd $src), (& $fwd (Join-Path $out 'pt_denoiser.dll')),
    (& $fwd $out), (& $fwd $ngxLib))
# a batch file keeps cmd.exe's quote handling out of the way
$bat = Join-Path $work 'build.cmd'
Set-Content -Encoding ASCII $bat ('@echo off', "call `"$vcvars`" >nul", 'if errorlevel 1 exit /b 1', $cl, 'exit /b %errorlevel%')
& cmd.exe /d /c $bat
if ($LASTEXITCODE -ne 0) { Stop-Setup 'the build failed (see the compiler output above)' }
if (-not (Test-Path (Join-Path $out 'pt_denoiser.dll'))) { Stop-Setup 'the build made no pt_denoiser.dll' }
Copy-Item -Force $model $out

$dd = Join-Path $GameDir 'denoiser'
New-Item -ItemType Directory -Force -Path $dd | Out-Null
$installed = @()
foreach ($f in 'pt_denoiser.dll', 'nvngx_dlssd.dll') {
    $dest = Join-Path $dd $f
    if (Test-Path $dest) { Write-Output "replacing $dest" }
    Copy-Item -Force (Join-Path $out $f) $dest
    $installed += $dest
}
# the manifest lists every file this script installed, for every game folder it was run on (earlier entries are kept)
$listed = @()
if (Test-Path $manifest) { $listed = @(Get-Content $manifest | Where-Object { $_ }) }
(@($listed) + @($installed | Where-Object { $listed -notcontains $_ })) | Set-Content -Encoding ASCII $manifest
Write-Output ''
Write-Output "Installed into ${dd}:"
$installed | ForEach-Object { Write-Output "  $_" }
Write-Output @'

Start the game, turn on Options > Experimental > Path tracing, and look in the game log
(%APPDATA%\Godot\app_userdata\MS2Godot\logs\godot.log) for the line
    Path tracing denoiser plugin ready: DLSS Ray Reconstruction
Options > Experimental then shows the two Ray Reconstruction rows after a start with path tracing on.
A line that says the plugin is not used names the reason.

To remove it: run this script again with -Uninstall (or delete the denoiser folder next to MS2Godot.exe).
'@
