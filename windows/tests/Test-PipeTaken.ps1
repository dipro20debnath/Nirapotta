<#
.SYNOPSIS
    CI only (decision 050): when the service cannot have its pipe it must end, so that Windows starts
    it again; it must not stay "running" and answer nobody. Takes the pipe's name first, starts the
    service, checks that its process ends, gives the name back and waits for Windows to restart it.
    Needs Administrator (the runner has it).

.NOTES
    Works in Windows PowerShell 5.1 and PowerShell 7. ASCII only. Part of Nirapotta, GPL-3.0.
#>
[CmdletBinding()]
param([int]$EndsWithin = 30, [int]$BackWithin = 60)

$ErrorActionPreference = 'Stop'
function Service-Id { [int](Get-CimInstance Win32_Service -Filter "Name='NirapottaService'").ProcessId }

Stop-Service NirapottaService
$thief = New-Object System.IO.Pipes.NamedPipeServerStream 'Nirapotta.Service.v1', 'InOut', 1
try {
    try { Start-Service NirapottaService } catch { Write-Host "Start-Service: $($_.Exception.Message)" }
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $first = Service-Id
    while ($first -and (Get-Process -Id $first -ErrorAction SilentlyContinue) -and $clock.Elapsed.TotalSeconds -lt $EndsWithin) { Start-Sleep -Milliseconds 200 }
    Write-Host ("The service without its pipe (process {0}) was gone after {1:0.0} s" -f $first, $clock.Elapsed.TotalSeconds)
    if ($first -and (Get-Process -Id $first -ErrorAction SilentlyContinue)) { throw 'The service stayed running without its pipe' }
}
finally { $thief.Dispose() }
$clock = [Diagnostics.Stopwatch]::StartNew()
$back = $false
while (-not $back -and $clock.Elapsed.TotalSeconds -lt $BackWithin) {
    Start-Sleep -Milliseconds 500
    $client = New-Object System.IO.Pipes.NamedPipeClientStream '.', 'Nirapotta.Service.v1', 'InOut'
    try { $client.Connect(500); $back = $true } catch { } finally { $client.Dispose() }
}
Write-Host ("Back by itself: {0}, after {1:0.0} s" -f $back, $clock.Elapsed.TotalSeconds)
if (-not $back) { throw 'Windows did not bring the service back' }
Write-Host 'OK'
