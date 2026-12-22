<#
.SYNOPSIS
    CI only (decision 050): programs that connect to the service and say nothing must not end it.
    Opens connections and keeps them open, then checks that the same service process still runs and
    answers. Before the fix, four at once ended the service.

.NOTES
    Works in Windows PowerShell 5.1 and PowerShell 7. ASCII only. Part of Nirapotta, GPL-3.0.
#>
[CmdletBinding()]
param([int]$Clients = 30, [int]$WithinSeconds = 25)

$ErrorActionPreference = 'Stop'
function Service-Id { (Get-CimInstance Win32_Service -Filter "Name='NirapottaService'").ProcessId }
function New-Client { New-Object System.IO.Pipes.NamedPipeClientStream '.', 'Nirapotta.Service.v1', 'InOut', 'Asynchronous' }
function Test-Answer {
    $client = New-Client
    try {
        $client.Connect(2000)
        $body = [Text.Encoding]::UTF8.GetBytes('{"version":1,"command":"ping"}')
        $client.Write([BitConverter]::GetBytes([int]$body.Length), 0, 4)
        $client.Write($body, 0, $body.Length)
        $client.Flush()
        return $client.ReadByte() -ge 0
    }
    catch { return $false }
    finally { $client.Dispose() }
}

$before = Service-Id
if (-not $before) { throw 'The service is not running' }
if (-not (Test-Answer)) { throw 'The service does not answer before the test' }
$held = New-Object System.Collections.ArrayList
try {
    for ($i = 0; $i -lt $Clients; $i++) {
        $client = New-Client
        try { $client.Connect(300); [void]$held.Add($client) } catch { $client.Dispose() }
    }
    Write-Host "$($held.Count) of $Clients silent connections were open at once."
    if ($held.Count -lt 4) { throw 'Fewer than 4 connections: this proves nothing' }
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $answered = $false
    while (-not $answered -and $clock.Elapsed.TotalSeconds -lt $WithinSeconds) { $answered = Test-Answer; if (-not $answered) { Start-Sleep -Milliseconds 300 } }
    $after = Service-Id
    Write-Host ("Service process {0} before, {1} after; answered: {2}, after {3:0.0} s" -f $before, $after, $answered, $clock.Elapsed.TotalSeconds)
    if ($after -ne $before) { throw 'The service ended while programs were connected' }
    if (-not $answered) { throw 'The service no longer answers' }
}
finally { foreach ($client in $held) { $client.Dispose() } }
Write-Host 'OK'
