<#
.SYNOPSIS
    CI only: the real-time watch reports a dangerous program as it starts, without a scan.
    Waits for the watch to be on, starts a new unsigned program from Downloads, and requires
    a "finding" alert for it (WIN-008) within -AlertWithinSeconds. Asks the service only for
    its status and alerts: a scan would find the program by itself and prove nothing.

.NOTES
    Works in Windows PowerShell 5.1 and PowerShell 7. Part of Nirapotta, GPL-3.0.
#>
[CmdletBinding()]
param(
    # The watch starts after the service's first scan, 2 minutes after the service.
    [int]$WaitForWatchSeconds = 300,
    [int]$AlertWithinSeconds = 10
)

$ErrorActionPreference = 'Stop'

function Read-Exactly([System.IO.Stream]$Stream, [int]$Count) {
    $buffer = New-Object byte[] $Count
    $offset = 0
    while ($offset -lt $Count) {
        $read = $Stream.Read($buffer, $offset, $Count - $offset)
        if ($read -le 0) { throw 'The service closed the pipe early.' }
        $offset += $read
    }
    return ,$buffer
}

# Same framing as Test-Nirapotta.ps1: 4-byte little-endian length + UTF-8 JSON.
function Invoke-Nirapotta([string]$Command) {
    $pipe = New-Object System.IO.Pipes.NamedPipeClientStream('.', 'Nirapotta.Service.v1', [System.IO.Pipes.PipeDirection]::InOut)
    try {
        $pipe.Connect(5000)
        $request = [System.Text.Encoding]::UTF8.GetBytes('{"version":1,"command":"' + $Command + '","after":0}')
        $pipe.Write([BitConverter]::GetBytes([int]$request.Length), 0, 4)
        $pipe.Write($request, 0, $request.Length)
        $pipe.Flush()
        $length = [BitConverter]::ToInt32((Read-Exactly $pipe 4), 0)
        return [System.Text.Encoding]::UTF8.GetString((Read-Exactly $pipe $length)) | ConvertFrom-Json
    } finally {
        $pipe.Dispose()
    }
}

# 1. The watch is on.
$deadline = (Get-Date).AddSeconds($WaitForWatchSeconds)
do {
    $status = (Invoke-Nirapotta 'get-status').status
    if ($status.watching) { break }
    Start-Sleep -Seconds 2
} while ((Get-Date) -lt $deadline)
if (-not $status.watching) { throw "The real-time watch was not on within $WaitForWatchSeconds s." }
$before = [int64]$status.lastAlertId
Write-Host ("Watch on. Live score {0}, newest alert {1}." -f $status.liveScore, $before)

# 2. A program the watch has never seen: unsigned, in Downloads, with a new name each run.
$downloads = Join-Path $env:USERPROFILE 'Downloads'
New-Item -ItemType Directory -Force -Path $downloads | Out-Null
$name = 'nirapotta-ci-live-' + [guid]::NewGuid().ToString('N').Substring(0, 8) + '.exe'
$exe = Join-Path $downloads $name
Add-Type -OutputType ConsoleApplication -OutputAssembly $exe -TypeDefinition 'public static class P { public static void Main() { System.Threading.Thread.Sleep(120000); } }'
$started = Get-Date
$process = Start-Process -FilePath $exe -WindowStyle Hidden -PassThru

# 3. Its alert, with no scan in between.
$found = $null
try {
    while (((Get-Date) - $started).TotalSeconds -lt $AlertWithinSeconds) {
        $status = (Invoke-Nirapotta 'get-status').status
        if ([int64]$status.lastAlertId -gt $before) {
            $found = @((Invoke-Nirapotta 'get-alerts').alerts | Where-Object { $_.kind -eq 'finding' -and "$($_.facts.subject)" -eq "Process: $name" })[0]
            if ($found) { break }
        }
        Start-Sleep -Milliseconds 200
    }
    $seconds = [math]::Round(((Get-Date) - $started).TotalSeconds, 1)
} finally {
    Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 500
    Remove-Item -LiteralPath $exe -ErrorAction SilentlyContinue
}
if (-not $found) { throw "No alert for $name within $AlertWithinSeconds s." }
$after = (Invoke-Nirapotta 'get-status').status
$summary = @(
    '### Real-time watch',
    '',
    ("An unsigned program started from Downloads became a **{0}** alert ({1}) **{2} s** after it started, with no scan. Live score {3} → {4}." -f $found.severity, $found.facts.rule, $seconds, $status.liveScore, $after.liveScore)
)
$summary | ForEach-Object { Write-Host $_ }
if ($env:GITHUB_STEP_SUMMARY) { $summary | Out-File -FilePath $env:GITHUB_STEP_SUMMARY -Append -Encoding utf8 }
if ($found.facts.rule -ne 'WIN-008') { throw "Expected rule WIN-008, got $($found.facts.rule)." }
if ($null -eq $after.liveScore) { throw 'The service reports no live score.' }
