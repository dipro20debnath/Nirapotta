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
    Chocolatey. Without -SignThumbprint the build is unsigned. With it (on the maintainer's PC,
    docs/RELEASE.md), Sign-Nirapotta.ps1 signs the programs and scripts before the checksums
    are written and before they go into the setup, and Inno Setup signs the setup program and
    its uninstaller with the same certificate; every signature is checked.

.EXAMPLE
    .\Build-Nirapotta.ps1 -Arch x64 -Version 0.1.0-beta.1 -Setup

.EXAMPLE
    .\Build-Nirapotta.ps1 -Arch x64 -Version 1.0.0 -Setup -SignThumbprint 0123ABCD...

.NOTES
    Part of Nirapotta, GPL-3.0. Works in Windows PowerShell 5.1 and PowerShell 7.
#>
[CmdletBinding()]
param(
    [ValidateSet('x64', 'arm64')] [string]$Arch = 'x64',
    # Shown to users (setup name, Settings > Apps); the numeric part also goes into the file versions.
    [ValidatePattern('^\d+\.\d+\.\d+(-[0-9A-Za-z.]+)?$')] [string]$Version,
    [switch]$Setup,
    # The code-signing certificate in Cert:\CurrentUser\My (SimplySign Desktop logged in).
    [string]$SignThumbprint,
    [string]$TimestampUrl = 'http://time.certum.pl',
    # Where dist\ and dist-setup\ go; the repository by default.
    [string]$OutputRoot
)

$ErrorActionPreference = 'Stop'
$windows = Split-Path -Parent $PSScriptRoot
$repo = Split-Path -Parent $windows
if (-not $Version) {
    $Version = ([xml](Get-Content (Join-Path $windows 'Directory.Build.props'))).Project.PropertyGroup.Version
}
$fileVersion = ($Version -split '-')[0]
if (-not $OutputRoot) { $OutputRoot = $repo }
New-Item -ItemType Directory -Force -Path $OutputRoot | Out-Null
$OutputRoot = (Resolve-Path $OutputRoot).Path
$dist = Join-Path $OutputRoot ($(if ($Arch -eq 'x64') { 'dist' } else { 'dist-arm64' }))
$payload = Join-Path $dist 'Nirapotta'
$setupDir = Join-Path $OutputRoot 'dist-setup'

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
Get-ChildItem (Join-Path $windows 'installer') -File | Where-Object Extension -notin '.iss', '.bmp' | Copy-Item -Destination $payload
Copy-Item (Join-Path $repo 'LICENSE') (Join-Path $payload 'LICENSE.txt')
$root = (Resolve-Path $payload).Path
if ($SignThumbprint) {
    # Signs, checks every signature, then writes SHA256SUMS.txt over the signed files.
    & (Join-Path $PSScriptRoot 'Sign-Nirapotta.ps1') -Folder $root -Thumbprint $SignThumbprint -TimestampUrl $TimestampUrl
} else {
    Get-ChildItem $root -Recurse -File | Where-Object Name -ne 'SHA256SUMS.txt' | Sort-Object FullName | ForEach-Object {
        '{0}  {1}' -f (Get-FileHash -Algorithm SHA256 -Path $_.FullName).Hash.ToLowerInvariant(), $_.FullName.Substring($root.Length + 1).Replace('\', '/')
    } | Set-Content -Path (Join-Path $root 'SHA256SUMS.txt') -Encoding ascii
}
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
$isccArgs = @('/Q', "/DAppVersion=$Version", "/DFileVersion=$fileVersion", "/DArch=$Arch", "/DPayload=$root", "/DOutputDir=$setupDir")
if ($SignThumbprint) {
    # Inno Setup signs the uninstaller it builds into the setup, then the setup itself
    # ($f: the file, quoted by Inno Setup; $q: a quote).
    $signTool = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\signtool.exe" -ErrorAction SilentlyContinue |
        Sort-Object { [version]($_.Directory.Parent.Name) } -Descending | Select-Object -First 1 -ExpandProperty FullName
    if (-not $signTool) { throw 'signtool.exe not found. Install the Windows SDK (signing tools).' }
    $isccArgs += @('/DSigned', "/Snirapotta=`$q$signTool`$q sign /sha1 $SignThumbprint /fd sha256 /tr $TimestampUrl /td sha256 /d Nirapotta `$f")
}
Invoke-Checked $iscc ($isccArgs + @((Join-Path $windows 'installer\Nirapotta.iss')))
$exe = Join-Path $setupDir "Nirapotta-Setup-$Version-$Arch.exe"
if (-not (Test-Path $exe)) { throw "Expected $exe" }
if ($SignThumbprint) {
    $sig = Get-AuthenticodeSignature -FilePath $exe
    if ($sig.Status -ne 'Valid' -or $sig.SignerCertificate.Thumbprint -ne $SignThumbprint.ToUpperInvariant() -or -not $sig.TimeStamperCertificate) {
        throw "Setup signature: $($sig.Status) $($sig.StatusMessage)"
    }
    Write-Host "Setup signed by $($sig.SignerCertificate.Subject), timestamped by $($sig.TimeStamperCertificate.Subject)"
}
'{0}  {1}' -f (Get-FileHash -Algorithm SHA256 -Path $exe).Hash.ToLowerInvariant(), (Split-Path -Leaf $exe) |
    Tee-Object -FilePath "$exe.sha256"
