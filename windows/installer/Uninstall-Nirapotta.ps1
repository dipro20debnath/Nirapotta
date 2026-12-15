<#
.SYNOPSIS
    Removes Nirapotta: stops and deletes the service, removes the program files
    and the Start menu shortcut. Recorded events and the Administrator quarantine in
    %ProgramData%\Nirapotta are kept unless -RemoveData is given.

.NOTES
    Works in Windows PowerShell 5.1 and PowerShell 7. Part of Nirapotta, GPL-3.0.
#>
#Requires -RunAsAdministrator
[CmdletBinding()]
param(
    [switch]$RemoveData
)

$ErrorActionPreference = 'Stop'
$ServiceName = 'NirapottaService'
$InstallDir = Join-Path $env:ProgramFiles 'Nirapotta'
$DataDir = Join-Path $env:ProgramData 'Nirapotta'
$Shortcut = Join-Path $env:ProgramData 'Microsoft\Windows\Start Menu\Programs\Nirapotta.lnk'

$service = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
if ($service) {
    if ($service.Status -ne 'Stopped') {
        Stop-Service -Name $ServiceName -Force
        $service.WaitForStatus('Stopped', [TimeSpan]::FromSeconds(30))
    }
    & sc.exe delete $ServiceName | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "sc.exe delete returned $LASTEXITCODE" }
}

Remove-ItemProperty -Path 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'Nirapotta' -ErrorAction SilentlyContinue
Get-Process -Name 'Nirapotta' -ErrorAction SilentlyContinue | Stop-Process -Force
# The service's event-log source for checkpoints (entries already written stay in the Nirapotta log;
# before day 26 they were in the Application log).
if ([System.Diagnostics.EventLog]::SourceExists('Nirapotta')) {
    if ($RemoveData) {
        # Event 1001: the data is removed on purpose, so a later reinstall's fresh log is not
        # reported as tampering (LogCheckpoint.ResetEventId).
        [System.Diagnostics.EventLog]::WriteEntry('Nirapotta', 'Nirapotta event log reset: data removed by the uninstaller (-RemoveData)', 'Information', 1001)
    }
    if ([System.Diagnostics.EventLog]::LogNameFromSourceName('Nirapotta', '.') -eq 'Nirapotta') {
        # .NET will not delete a source that has its log's name. Remove the source's key and keep
        # the log: its reset mark and its security settings are still there for a reinstall.
        Remove-Item -Path 'HKLM:\SYSTEM\CurrentControlSet\Services\EventLog\Nirapotta\Nirapotta' -Recurse -Force
    } else {
        [System.Diagnostics.EventLog]::DeleteEventSource('Nirapotta')
    }
}
if (Test-Path $Shortcut) { Remove-Item -Path $Shortcut -Force }
if (Test-Path $InstallDir) { Remove-Item -Path $InstallDir -Recurse -Force }

if ($RemoveData -and (Test-Path $DataDir)) {
    Remove-Item -Path $DataDir -Recurse -Force
    Write-Host 'Nirapotta removed, including recorded events.'
} else {
    Write-Host "Nirapotta removed. Recorded events are kept in $DataDir (run with -RemoveData to delete them)."
}
