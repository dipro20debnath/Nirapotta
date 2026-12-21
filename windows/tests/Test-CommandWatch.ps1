<#
.SYNOPSIS
    CI only: hidden PowerShell and script files are caught as they start (decision 042), and
    "stop this command" ends exactly that process. Harmless stand-ins for the real attacks:
      - PowerShell with a hidden window and an encoded command (it only sleeps) must become a
        WIN-012 "finding" alert naming its process within -AlertWithinSeconds, with no scan;
      - an ordinary PowerShell started at the same time must not;
      - a .js file run from Downloads (it only sleeps) must become a WIN-015 alert;
      - a scan run while the hidden PowerShell is still going finds it too;
      - the Administrator helper refuses a wrong start time (exit 20) and leaves the process
        running, stops it with the right one (exit 0), and then reports it gone (exit 11).

.NOTES
    Works in Windows PowerShell 5.1 and PowerShell 7. Part of Nirapotta, GPL-3.0.
#>
[CmdletBinding()]
param(
    [string]$Helper = "$env:ProgramFiles\Nirapotta\Service\Nirapotta.Service.exe",
    [int]$WaitForWatchSeconds = 300,
    [int]$AlertWithinSeconds = 10
)

$ErrorActionPreference = 'Stop'
$failed = 0
function Report([string]$Name, [bool]$Ok, [string]$Detail) {
    $mark = if ($Ok) { 'OK  ' } else { 'FAIL' }
    Write-Host ("[{0}] {1}: {2}" -f $mark, $Name, $Detail)
    if (-not $Ok) { $script:failed++ }
}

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

function Wait-Alert([int64]$After, [scriptblock]$Match, [int]$Seconds) {
    $deadline = (Get-Date).AddSeconds($Seconds)
    while ((Get-Date) -lt $deadline) {
        $status = (Invoke-Nirapotta 'get-status').status
        if ([int64]$status.lastAlertId -gt $After) {
            $found = @((Invoke-Nirapotta 'get-alerts').alerts | Where-Object { $_.kind -eq 'finding' -and [int64]$_.id -gt $After } | Where-Object $Match)[0]
            if ($found) { return $found }
        }
        Start-Sleep -Milliseconds 200
    }
    return $null
}

function Invoke-Helper([string[]]$Arguments) {
    $p = Start-Process -FilePath $Helper -ArgumentList $Arguments -Wait -PassThru -WindowStyle Hidden
    return $p.ExitCode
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

# 2. Hidden + encoded PowerShell (a new command each run, so it is news), and an ordinary one.
$marker = [guid]::NewGuid().ToString('N').Substring(0, 8)
$encoded = [Convert]::ToBase64String([System.Text.Encoding]::Unicode.GetBytes("Start-Sleep -Seconds 90 # nirapotta-ci-$marker"))
$plain = Start-Process -FilePath powershell.exe -ArgumentList '-NoProfile', '-Command', "Start-Sleep -Seconds 40; '$marker'" -WindowStyle Hidden -PassThru
$started = Get-Date
$hidden = Start-Process -FilePath powershell.exe -ArgumentList '-NoProfile', '-WindowStyle', 'Hidden', '-EncodedCommand', $encoded -PassThru
$jsPath = $null
$js = $null
try {
    $alert = Wait-Alert $before { [int]$_.facts.pid -eq $hidden.Id } $AlertWithinSeconds
    $seconds = [math]::Round(((Get-Date) - $started).TotalSeconds, 1)
    Report 'Hidden encoded PowerShell' ($null -ne $alert -and $alert.facts.rule -eq 'WIN-012' -and $alert.facts.path -eq '') `
        ("{0} alert {1} after {2} s, subject '{3}', no quarantine path" -f $alert.severity, $alert.facts.rule, $seconds, $alert.facts.subject)
    if ($null -eq $alert) { throw 'Without the alert nothing else can be checked.' }
    $live = (Invoke-Nirapotta 'get-status').status.liveScore

    $plainAlert = @((Invoke-Nirapotta 'get-alerts').alerts | Where-Object { $_.kind -eq 'finding' -and [int]$_.facts.pid -eq $plain.Id })[0]
    Report 'Ordinary PowerShell' ($null -eq $plainAlert) 'no alert for an ordinary command started at the same time'

    # 3. A script file from Downloads, as a phishing attachment would run.
    $downloads = Join-Path $env:USERPROFILE 'Downloads'
    New-Item -ItemType Directory -Force -Path $downloads | Out-Null
    $jsPath = Join-Path $downloads "bkash-statement-$marker.js"
    Set-Content -LiteralPath $jsPath -Value 'WScript.Sleep(60000);' -Encoding ASCII
    $mark2 = (Invoke-Nirapotta 'get-status').status.lastAlertId
    $js = Start-Process -FilePath "$env:WINDIR\System32\wscript.exe" -ArgumentList "`"$jsPath`"" -PassThru
    $jsAlert = Wait-Alert $mark2 { [int]$_.facts.pid -eq $js.Id } $AlertWithinSeconds
    Report 'Script from Downloads' ($null -ne $jsAlert -and $jsAlert.facts.rule -eq 'WIN-015') ("alert {0} for {1}" -f $jsAlert.facts.rule, $jsAlert.facts.subject)

    # 4. The scan sees the still-running hidden command as the same finding.
    do { $scan = Invoke-Nirapotta 'get-security-checks' } while ($scan.error -eq 'scan-running')
    $inScan = @($scan.assessment.findings | Where-Object { $_.subject -eq $alert.facts.subject })[0]
    Report 'Scan finds it too' ($null -ne $inScan -and $inScan.ruleId -eq 'WIN-012' -and [int]$inScan.process.pid -eq $hidden.Id) ("finding {0}, process {1}" -f $inScan.ruleId, $inScan.process.pid)

    # 5. Stopping through the Administrator helper: exactly this process, matched by start time.
    $pid1 = "$($alert.facts.pid)"
    $code = Invoke-Helper @('--admin-stop', $pid1, ([int64]$alert.facts.started + 1).ToString())
    $hidden.Refresh()
    Report 'Wrong start time refused' ($code -eq 20 -and -not $hidden.HasExited) "exit $code, still running: $(-not $hidden.HasExited)"
    $code = Invoke-Helper @('--admin-stop', $pid1, "$($alert.facts.started)")
    $hidden.Refresh()
    Report 'Stopped' ($code -eq 0 -and $hidden.HasExited) "exit $code, exited: $($hidden.HasExited)"
    $code = Invoke-Helper @('--admin-stop', $pid1, "$($alert.facts.started)")
    Report 'Already gone' ($code -eq 11) "exit $code"
    $plain.Refresh()
    Report 'Other PowerShell untouched' (-not $plain.HasExited) 'the ordinary PowerShell is still running'

    $summary = @(
        '### Hidden PowerShell watch',
        '',
        ("A hidden, encoded PowerShell command became a **{0}** alert (**{1}**) **{2} s** after it started, with no scan; live score now {3}. A .js file from Downloads: {4}. Stopped through the Administrator helper by process id and start time." -f $alert.severity, $alert.facts.rule, $seconds, $live, $jsAlert.facts.rule)
    )
    $summary | ForEach-Object { Write-Host $_ }
    if ($env:GITHUB_STEP_SUMMARY) { $summary | Out-File -FilePath $env:GITHUB_STEP_SUMMARY -Append -Encoding utf8 }
} finally {
    foreach ($p in @($hidden, $plain, $js)) {
        if ($p) { Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue }
    }
    if ($jsPath) {
        Start-Sleep -Milliseconds 500
        Remove-Item -LiteralPath $jsPath -ErrorAction SilentlyContinue
    }
}
if ($failed -gt 0) { throw "$failed check(s) failed." }
