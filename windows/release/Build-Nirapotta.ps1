<#
.SYNOPSIS
    Builds Nirapotta for Windows: the self-contained app and service, the zip folder with the
    PowerShell installer, and (with -Setup) the setup program made with Inno Setup.

.DESCRIPTION
    Used by .github/workflows/windows.yml and windows-release.yml, and on a developer PC.
    Output, for -Arch x64 (arm64 the same with -arm64):
      dist\Nirapotta\                      folder for the zip: app\, service\, scripts, SHA256SUMS.txt
      dist-setup\Nirapotta-Setup-<version>-x64.exe
    Inno Setup 6 or 7 is used if installed; on a CI runner without it, it is installed with
    Chocolatey. The build is unsigned; windows\release\Sign-Nirapotta.ps1 signs on the
    maintainer's PC (docs/CODE_SIGNING.md).

.EXAMPLE
    .\Build-Nirapotta.ps1 -Arch x64 -Version 0.1.0-beta.1 -Setup

.NOTES
    Part of Nirapotta, GPL-3.0. Works in Windows PowerShell 5.1 and PowerShell 7.
#>
[CmdletBinding()]
param(
    [ValidateSet('x64', 'arm64')] [string]$Arch = 'x64',
    # Shown to users (setup name, Settings > Apps); the numeric part also goes into the file versions.
    [ValidatePattern('^\d+\.\d+\.\d+(-[0-9A-Za-z.]+)?$')] [string]$Version,
    [switch]$Setup
)

$ErrorActionPreference = 'Stop'
$windows = Split-Path -Parent $PSScriptRoot
$repo = Split-Path -Parent $windows
if (-not $Version) {
    $Version = ([xml](Get-Content (Join-Path $windows 'Directory.Build.props'))).Project.PropertyGroup.Version
}
$fileVersion = ($Version -split '-')[0]
$dist = Join-Path $repo ($(if ($Arch -eq 'x64') { 'dist' } else { 'dist-arm64' }))
$payload = Join-Path $dist 'Nirapotta'
$setupDir = Join-Path $repo 'dist-setup'

function Invoke-Checked([string]$exe, [string[]]$arguments) {
    & $exe @arguments
    if ($LASTEXITCODE -ne 0) { throw "$exe exited with $LASTEXITCODE" }
}

# 1. Self-contained single-file app and service.
$common = @('-c', 'Release', '-r', "win-$Arch", '--self-contained', '-p:PublishSingleFile=true',
    '-p:IncludeNativeLibrariesForSelfExtract=true', '-p:EnableCompressionInSingleFile=true', '-p:DebugType=None',
    "-p:Version=$fileVersion", "-p:InformationalVersion=$Version")
if (Test-Path $payload) { Remove-Item $payload -Recurse -Force }
Invoke-Checked dotnet (@('publish', (Join-Path $windows 'src/Nirapotta.App')) + $common + @('-o', (Join-Path $payload 'app')))
Invoke-Checked dotnet (@('publish', (Join-Path $windows 'src/Nirapotta.Service')) + $common + @('-o', (Join-Path $payload 'service')))

# 2. The folder for the zip: scripts, licence and checksums (same format as Sign-Nirapotta.ps1,
#    checkable with sha256sum -c). The Inno Setup script is not part of it.
Get-ChildItem (Join-Path $windows 'installer') -File | Where-Object Extension -ne '.iss' | Copy-Item -Destination $payload
Copy-Item (Join-Path $repo 'LICENSE') (Join-Path $payload 'LICENSE.txt')
$root = (Resolve-Path $payload).Path
Get-ChildItem $root -Recurse -File | Where-Object Name -ne 'SHA256SUMS.txt' | Sort-Object FullName | ForEach-Object {
    '{0}  {1}' -f (Get-FileHash -Algorithm SHA256 -Path $_.FullName).Hash.ToLowerInvariant(), $_.FullName.Substring($root.Length + 1).Replace('\', '/')
} | Set-Content -Path (Join-Path $root 'SHA256SUMS.txt') -Encoding ascii
Get-Content (Join-Path $root 'SHA256SUMS.txt')

if (-not $Setup) { return }

# 3. The setup program.
function Find-Iscc {
    foreach ($dir in @("${env:ProgramFiles(x86)}\Inno Setup 6", "$env:ProgramFiles\Inno Setup 7", "${env:ProgramFiles(x86)}\Inno Setup 7", "$env:ProgramFiles\Inno Setup 6")) {
        $exe = Join-Path $dir 'ISCC.exe'
        if (Test-Path $exe) { return $exe }
    }
    $cmd = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    return $null
}
$iscc = Find-Iscc
if (-not $iscc -and $env:CI -and (Get-Command choco -ErrorAction SilentlyContinue)) {
    Write-Host 'Inno Setup not found; installing it with Chocolatey.'
    Invoke-Checked choco @('install', 'innosetup', '-y', '--no-progress')
    $iscc = Find-Iscc
}
if (-not $iscc) { throw 'Inno Setup (ISCC.exe) not found. Install Inno Setup 6 or 7 from https://jrsoftware.org/isdl.php' }
Write-Host "Inno Setup compiler: $iscc ($((Get-Item $iscc).VersionInfo.ProductVersion))"

New-Item -ItemType Directory -Force -Path $setupDir | Out-Null
Invoke-Checked $iscc @('/Q', "/DAppVersion=$Version", "/DFileVersion=$fileVersion", "/DArch=$Arch",
    "/DPayload=$root", "/DOutputDir=$setupDir", (Join-Path $windows 'installer\Nirapotta.iss'))
$exe = Join-Path $setupDir "Nirapotta-Setup-$Version-$Arch.exe"
if (-not (Test-Path $exe)) { throw "Expected $exe" }
'{0}  {1}' -f (Get-FileHash -Algorithm SHA256 -Path $exe).Hash.ToLowerInvariant(), (Split-Path -Leaf $exe) |
    Tee-Object -FilePath "$exe.sha256"
