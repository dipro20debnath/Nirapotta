<#
.SYNOPSIS
    Installs or updates Nirapotta for Windows: copies the app and the monitoring
    service to Program Files, registers the service (LocalSystem, automatic start,
    restart on failure), starts it and adds a Start menu shortcut.

.NOTES
    Works in Windows PowerShell 5.1 and PowerShell 7. Run from the unzipped
    release folder (the one that contains app\ and service\), or double-click Install.cmd.
    This file is part of Nirapotta, licensed under GPL-3.0.
#>
#Requires -RunAsAdministrator
[CmdletBinding()]
param(
    [string]$Source
)

$ErrorActionPreference = 'Stop'
# Windows PowerShell 5.1 leaves $PSScriptRoot empty inside param() defaults, so resolve it here.
if (-not $Source) { $Source = Split-Path -Parent $MyInvocation.MyCommand.Path }
$ServiceName = 'NirapottaService'
$InstallDir = Join-Path $env:ProgramFiles 'Nirapotta'
$AppDir = Join-Path $InstallDir 'App'
$ServiceDir = Join-Path $InstallDir 'Service'
$ServiceExe = Join-Path $ServiceDir 'Nirapotta.Service.exe'
$Shortcut = Join-Path $env:ProgramData 'Microsoft\Windows\Start Menu\Programs\Nirapotta.lnk'
$RunKey = 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Run'

foreach ($required in @('app\Nirapotta.exe', 'service\Nirapotta.Service.exe')) {
    if (-not (Test-Path (Join-Path $Source $required))) {
        throw "Missing $required in $Source. Run this script from the unzipped Nirapotta folder."
    }
}

Write-Host 'Nirapotta: installing...'

# 1. Stop a running app (tray icon) and an existing service so their files can be replaced.
Get-Process -Name 'Nirapotta' -ErrorAction SilentlyContinue | Stop-Process -Force
$existing = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
if ($existing -and $existing.Status -ne 'Stopped') {
    Stop-Service -Name $ServiceName -Force
    $existing.WaitForStatus('Stopped', [TimeSpan]::FromSeconds(30))
}

# 2. Copy files. Program Files is writable only by administrators, so a normal
#    user cannot replace the service binary (threat model T3).
New-Item -ItemType Directory -Force -Path $AppDir, $ServiceDir | Out-Null
Copy-Item -Path (Join-Path $Source 'app\*') -Destination $AppDir -Recurse -Force
Copy-Item -Path (Join-Path $Source 'service\*') -Destination $ServiceDir -Recurse -Force
foreach ($script in @('Uninstall-Nirapotta.ps1', 'Test-Nirapotta.ps1')) {
    $from = Join-Path $Source $script
    if (Test-Path $from) { Copy-Item -Path $from -Destination $InstallDir -Force }
}
# Files from a downloaded zip carry the "downloaded from the internet" mark. The
# user has just approved this install as administrator, so clear it on our files only.
Get-ChildItem -Path $InstallDir -Recurse -File | Unblock-File

# 3. Register or update the service.
$binPath = '"' + $ServiceExe + '"'
if ($existing) {
    & sc.exe config $ServiceName binPath= $binPath start= auto obj= LocalSystem | Out-Null
} else {
    New-Service -Name $ServiceName `
        -BinaryPathName $binPath `
        -DisplayName 'Nirapotta Security Monitor' `
        -Description 'Watches Windows security settings and the security event log for Nirapotta. Everything stays on this computer.' `
        -StartupType Automatic | Out-Null
}
# Restart after 10 seconds, then after 1 minute (twice); reset the count after a day.
& sc.exe failure $ServiceName reset= 86400 actions= restart/10000/restart/60000/restart/60000 | Out-Null
if ($LASTEXITCODE -ne 0) { throw "sc.exe failure returned $LASTEXITCODE" }
# Also when the service stops itself with an error code, not only when it crashes.
& sc.exe failureflag $ServiceName 1 | Out-Null
if ($LASTEXITCODE -ne 0) { throw "sc.exe failureflag returned $LASTEXITCODE" }

# 4. Start it and wait until it is running.
Start-Service -Name $ServiceName
(Get-Service -Name $ServiceName).WaitForStatus('Running', [TimeSpan]::FromSeconds(30))

# 5. Start menu shortcut for all users.
$shell = New-Object -ComObject WScript.Shell
$link = $shell.CreateShortcut($Shortcut)
$link.TargetPath = Join-Path $AppDir 'Nirapotta.exe'
$link.WorkingDirectory = $AppDir
$link.Description = 'Nirapotta security'
$link.Save()

# 6. Tray icon for every user at sign-in (shows new high-risk alerts as notifications).
#    Not started now: this script runs as Administrator, and the tray must run as the user.
New-ItemProperty -Path $RunKey -Name 'Nirapotta' -Value ('"{0}" --tray' -f (Join-Path $AppDir 'Nirapotta.exe')) -PropertyType String -Force | Out-Null

Write-Host "Nirapotta installed in $InstallDir. The service is running."
Write-Host 'Open it from the Start menu: Nirapotta. From the next sign-in it also starts in the notification area.'
