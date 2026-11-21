<#
.SYNOPSIS
    Signs a Nirapotta Windows build with the maintainer's code-signing certificate and
    writes SHA256SUMS.txt. Run on the maintainer's own computer (docs/RELEASE.md), on its own or
    through Build-Nirapotta.ps1 -SignThumbprint.

.DESCRIPTION
    Signs app\Nirapotta.exe, service\Nirapotta.Service.exe and the installer scripts with
    signtool (SHA-256 file digest, RFC 3161 timestamp), checks every signature with
    Get-AuthenticodeSignature, then writes SHA-256 checksums of every file.
    The certificate is picked by thumbprint from the current user's store; with Certum's
    SimplySign cloud certificate, start SimplySign Desktop and log in first so the
    certificate appears there. The private key never leaves the card or the cloud HSM.

.EXAMPLE
    .\Sign-Nirapotta.ps1 -Folder ..\..\dist\Nirapotta -Thumbprint 0123ABCD...

.NOTES
    Part of Nirapotta, GPL-3.0. Works in Windows PowerShell 5.1 and PowerShell 7.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string]$Folder,
    [Parameter(Mandatory)] [string]$Thumbprint,
    [string]$TimestampUrl = 'http://time.certum.pl',
    [string]$SignTool
)

$ErrorActionPreference = 'Stop'
$Folder = (Resolve-Path $Folder).Path
$Thumbprint = ($Thumbprint -replace '\s', '').ToUpperInvariant()

if (-not $SignTool) {
    # signtool comes with the Windows SDK; take the newest x64 one.
    $SignTool = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\signtool.exe" -ErrorAction SilentlyContinue |
        Sort-Object { [version]($_.Directory.Parent.Name) } -Descending | Select-Object -First 1 -ExpandProperty FullName
}
if (-not $SignTool -or -not (Test-Path $SignTool)) {
    throw 'signtool.exe not found. Install the Windows SDK (signing tools) or pass -SignTool.'
}

$cert = Get-ChildItem Cert:\CurrentUser\My | Where-Object { $_.Thumbprint -eq $Thumbprint } | Select-Object -First 1
if (-not $cert) { throw "No certificate with thumbprint $Thumbprint in Cert:\CurrentUser\My (is SimplySign Desktop logged in?)" }
if (-not ($cert.EnhancedKeyUsageList | Where-Object { $_.ObjectId -eq '1.3.6.1.5.5.7.3.3' })) { throw "$($cert.Subject) is not a code-signing certificate" }
Write-Host "Signing as: $($cert.Subject) (valid until $($cert.NotAfter.ToString('yyyy-MM-dd')))"

$targets = @(
    'app\Nirapotta.exe',
    'service\Nirapotta.Service.exe',
    'Install-Nirapotta.ps1', 'Uninstall-Nirapotta.ps1', 'Test-Nirapotta.ps1'
) | ForEach-Object { Join-Path $Folder $_ }
foreach ($t in $targets) { if (-not (Test-Path $t)) { throw "Missing ${t}: is $Folder an unzipped Nirapotta build?" } }

# A timestamp server can be briefly unreachable; signing the same files again is harmless.
for ($try = 1; $try -le 3; $try++) {
    & $SignTool sign /sha1 $Thumbprint /fd sha256 /tr $TimestampUrl /td sha256 /d 'Nirapotta' /du 'https://github.com/dipro20debnath/Nirapotta' $targets
    if ($LASTEXITCODE -eq 0) { break }
    if ($try -eq 3) { throw "signtool failed with exit code $LASTEXITCODE (timestamp server: $TimestampUrl)" }
    Write-Host "signtool failed with exit code $LASTEXITCODE; trying again in 15 s"
    Start-Sleep -Seconds 15
}

$bad = 0
foreach ($t in $targets) {
    $sig = Get-AuthenticodeSignature -FilePath $t
    $ok = $sig.Status -eq 'Valid' -and $sig.SignerCertificate.Thumbprint -eq $Thumbprint -and $null -ne $sig.TimeStamperCertificate
    Write-Host ("[{0}] {1}: {2}{3}" -f $(if ($ok) { 'OK  ' } else { 'FAIL' }), (Split-Path $t -Leaf), $sig.Status, $(if ($sig.TimeStamperCertificate) { ', timestamped' } else { ', NO timestamp' }))
    if (-not $ok) { $bad++ }
}
if ($bad -gt 0) { throw "$bad file(s) not signed correctly" }

# Checksums last, so they cover the signed files.
$sums = Join-Path $Folder 'SHA256SUMS.txt'
Get-ChildItem $Folder -Recurse -File | Where-Object { $_.FullName -ne $sums } | Sort-Object FullName | ForEach-Object {
    '{0}  {1}' -f (Get-FileHash -Algorithm SHA256 -Path $_.FullName).Hash.ToLowerInvariant(), $_.FullName.Substring($Folder.Length + 1).Replace('\', '/')
} | Set-Content -Path $sums -Encoding ascii
Write-Host "Wrote $sums. Zip the folder and attach it to the GitHub release."
