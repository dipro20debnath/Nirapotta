<#
.SYNOPSIS
    Checks an installed Nirapotta: the service is running, it answers on its
    named pipe, and its data folder is closed to normal users. Prints a short
    report and exits with 1 if any check fails. Safe to run at any time.

.NOTES
    Works in Windows PowerShell 5.1 and PowerShell 7. Part of Nirapotta, GPL-3.0.
#>
[CmdletBinding()]
param(
    # CI only: require the alerts that the workflow provokes on purpose.
    [switch]$ExpectAlerts,
    # CI only: require the findings for the unsigned and the tampered program the workflow plants.
    [switch]$ExpectFindings,
    # CI only: the workflow wiped the database; require the "log-tampered" alert.
    [switch]$ExpectTamperAlert,
    # CI only: a clean reinstall after "-RemoveData"; a "log-tampered" alert would be a false alarm.
    [switch]$ExpectNoTamperAlert,
    # CI only: the workflow cleared the Security log, then failed logons for 'nirapotta-ci-ghost'.
    [switch]$ExpectAfterLogCleared,
    # CI only: the workflow made the service forget the devices it knew; require this alert (e.g. usb-keyboard).
    [string]$ExpectDeviceAlert,
    # CI only: a fresh install must remember the devices already there, not report them.
    [switch]$ExpectNoDeviceAlert,
    # CI only: the workflow encrypted one decoy and renamed another; require both ransomware alerts.
    [switch]$ExpectCanaryAlert,
    # CI only: the early warning was turned off; removing its decoys must not raise an alarm.
    [switch]$ExpectNoCanaryDeleted,
    # CI only (Day 24): Defender found the EICAR test file; require the malware alert built from its event 1116.
    [switch]$ExpectMalwareAlert,
    # CI only (Day 26): a check's status, e.g. 'defender-exclusions=Fail' or 'defender-exclusions!=Fail'.
    [string[]]$ExpectCheckStatus = @(),
    # Write the chained event log here (same format as the app's export) for tools/event_chain.py.
    # Windows PowerShell 5.1 only: PowerShell 7 turns timestamps into dates and the hashes no longer match.
    [string]$ExportTo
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

# 1. Service state
$service = Get-Service -Name 'NirapottaService' -ErrorAction SilentlyContinue
if ($service) {
    Report 'Service' ($service.Status -eq 'Running') ("status {0}, start type {1}" -f $service.Status, $service.StartType)
} else {
    Report 'Service' $false 'not installed'
}

# 2. Pipe round trip: 4-byte little-endian length + UTF-8 JSON (docs/ARCHITECTURE.md)
function Invoke-Nirapotta([string]$Command, [long]$After = 0, [string]$Text) {
    $pipe = New-Object System.IO.Pipes.NamedPipeClientStream('.', 'Nirapotta.Service.v1', [System.IO.Pipes.PipeDirection]::InOut)
    try {
        $pipe.Connect(5000)
        $textJson = if ($Text) { ',"text":' + (ConvertTo-Json $Text) } else { '' }
        $request = [System.Text.Encoding]::UTF8.GetBytes('{"version":1,"command":"' + $Command + '","after":' + $After + $textJson + '}')
        $pipe.Write([BitConverter]::GetBytes([int]$request.Length), 0, 4)
        $pipe.Write($request, 0, $request.Length)
        $pipe.Flush()
        $length = [BitConverter]::ToInt32((Read-Exactly $pipe 4), 0)
        return [System.Text.Encoding]::UTF8.GetString((Read-Exactly $pipe $length)) | ConvertFrom-Json
    } finally {
        $pipe.Dispose()
    }
}

try {
    $response = Invoke-Nirapotta 'get-status'
    $ok = [bool]$response.ok -and $null -ne $response.status -and [int64]$response.status.eventCount -ge 1
    Report 'Pipe' $ok ("version {0}, {1} events recorded, real-time watch on: {2}, live score: {3}" -f $response.status.serviceVersion, $response.status.eventCount, [bool]$response.status.watching, $response.status.liveScore)
} catch {
    Report 'Pipe' $false $_.Exception.Message
}

# 3. Security checks answer (their verdicts depend on this PC, so only the answer itself must be well-formed)
try {
    # A first scan can take minutes: the service says so, and the same scan is asked for again.
    $began = Get-Date
    do { $response = Invoke-Nirapotta 'get-security-checks' } while ($response.error -eq 'scan-running' -and ((Get-Date) - $began).TotalMinutes -lt 10)
    $scanSeconds = [math]::Round(((Get-Date) - $began).TotalSeconds, 1)
    if (-not $response.ok) { throw "the service answered: $($response.error) (after $scanSeconds s)" }
    $checks = @($response.checks)
    $a = $response.assessment
    Report 'Security checks' ([bool]$response.ok -and $checks.Count -eq 10 -and $null -ne $a) ("{0} results, score {1}, {2} startup entries, {3} running programs, {4} findings, {5} s" -f $checks.Count, $a.score, $a.autorunCount, $a.processCount, @($a.findings).Count, $scanSeconds)
    foreach ($c in $checks) {
        $facts = ($c.facts.PSObject.Properties | ForEach-Object { "$($_.Name)=$($_.Value)" }) -join ', '
        Write-Host ("         {0,-10} {1,-13} {2}" -f $c.id, $c.status, $facts)
    }
    foreach ($f in @($a.findings)) {
        Write-Host ("         {0} {1,-8} {2} {3}" -f $f.ruleId, $f.severity, $f.checkId, $f.subject)
    }
    foreach ($expect in $ExpectCheckStatus) {
        if ($expect -notmatch '^([\w-]+)(!?=)(\w+)$') { Report 'Expected check' $false "cannot read '$expect'"; continue }
        $id = $Matches[1]; $not = $Matches[2] -eq '!='; $want = $Matches[3]
        $got = @($checks | Where-Object { $_.id -eq $id } | ForEach-Object { $_.status })[0]
        $ok = if ($not) { $got -and $got -ne $want } else { $got -eq $want }
        Report "Check $id" $ok ("is {0}, expected {1}{2}" -f $got, $(if ($not) { 'not ' } else { '' }), $want)
    }
    if ($ExpectFindings) {
        $ids = @($a.findings | ForEach-Object { $_.ruleId })
        $missing = @(@('WIN-008', 'WIN-010') | Where-Object { $ids -notcontains $_ })
        Report 'Program signatures' ($missing.Count -eq 0) ("expected WIN-008 (unsigned, running from Temp) and WIN-010 (changed after signing); missing: {0}" -f ($missing -join ', '))
    }
} catch {
    Report 'Security checks' $false $_.Exception.Message
}

# 3b. Link checker (Day 17): the service judges a pasted link without opening it.
try {
    $response = Invoke-Nirapotta 'check-link' -Text 'https://bkash-bonus.example/login'
    $codes = @($response.link.findings | ForEach-Object { $_.code }) -join ','
    Report 'Link checker' ([bool]$response.ok -and $response.link.verdict -eq 'Danger' -and $codes -eq 'brand-impersonation') ("fake bKash link: {0} ({1}), threat list used: {2}" -f $response.link.verdict, $codes, $response.link.feedChecked)
} catch {
    Report 'Link checker' $false $_.Exception.Message
}

# 4. Security-log alerts from the last 7 days
try {
    $response = Invoke-Nirapotta 'get-alerts'
    $alerts = @($response.alerts)
    $kinds = @($alerts | ForEach-Object { $_.kind })
    $ok = [bool]$response.ok
    if ($ExpectTamperAlert -and $kinds -notcontains 'log-tampered') { $ok = $false; Write-Host '         missing expected alert: log-tampered' }
    if ($ExpectNoTamperAlert -and $kinds -contains 'log-tampered') { $ok = $false; Write-Host '         false alarm: log-tampered after a clean reinstall' }
    if ($ExpectAfterLogCleared) {
        if ($kinds -notcontains 'security-log-cleared') { $ok = $false; Write-Host '         missing expected alert: security-log-cleared' }
        # Record numbers start again at 1 after clearing; events after it must still be read.
        if (-not @($alerts | Where-Object { $_.kind -eq 'logon-failures' -and $_.facts.user -eq 'nirapotta-ci-ghost' })) { $ok = $false; Write-Host '         missing: failed logons after the log was cleared' }
    }
    # Never right: the service reporting Nirapotta's own setup program (it runs from Temp, unsigned until signing).
    if (@($alerts | Where-Object { $_.kind -eq 'finding' -and $_.facts.subject -like '*Nirapotta-Setup-*' })) { $ok = $false; Write-Host '         false alarm: Nirapotta''s own setup program was reported' }
    if ($ExpectDeviceAlert -and $kinds -notcontains $ExpectDeviceAlert) { $ok = $false; Write-Host "         missing expected alert: $ExpectDeviceAlert" }
    if ($ExpectCanaryAlert) {
        $how = @($alerts | Where-Object { $_.kind -eq 'ransomware-canary' } | ForEach-Object { $_.facts.how })
        foreach ($h in @('changed', 'renamed')) {
            if ($how -notcontains $h) { $ok = $false; Write-Host "         missing expected alert: ransomware-canary ($h)" }
        }
    }
    if ($ExpectMalwareAlert -and -not @($alerts | Where-Object { $_.kind -eq 'malware-detected' -and "$($_.facts.threat)" -like '*EICAR*' })) { $ok = $false; Write-Host '         missing expected alert: malware-detected (EICAR)' }
    if ($ExpectNoCanaryDeleted -and $kinds -contains 'canary-deleted') { $ok = $false; Write-Host '         false alarm: turning the early warning off reported a deleted decoy' }
    if ($ExpectNoDeviceAlert -and @($kinds | Where-Object { $_ -like 'usb-*' })) { $ok = $false; Write-Host '         false alarm: devices already connected at install were reported as new' }
    if ($ExpectAlerts) {
        $expected = @('account-created', 'admin-added', 'logon-failures', 'suspicious-service', 'suspicious-task')
        # A program planted after the service started becomes a "finding" alert at the next scan.
        if ($ExpectFindings) { $expected += 'finding' }
        foreach ($k in $expected) {
            if ($kinds -notcontains $k) { $ok = $false; Write-Host "         missing expected alert: $k" }
        }
    }
    Report 'Alerts' $ok ("{0} in the last 7 days" -f $alerts.Count)
    foreach ($al in $alerts) {
        $facts = ($al.facts.PSObject.Properties | ForEach-Object { "$($_.Name)=$($_.Value)" }) -join ', '
        Write-Host ("         {0,-16} {1,-7} {2}" -f $al.kind, $al.severity, $facts)
    }
} catch {
    Report 'Alerts' $false $_.Exception.Message
}

# 5. Hash-chained event log (docs/EVENT_LOG.md)
try {
    $events = New-Object System.Collections.ArrayList
    $first = Invoke-Nirapotta 'get-events' 0
    $chain = $first.chain
    $page = $first
    while ($page.ok -and @($page.events).Count -gt 0) {
        [void]$events.AddRange(@($page.events))
        $page = Invoke-Nirapotta 'get-events' ([long]$events[$events.Count - 1].seq)
    }
    Report 'Event log chain' ([bool]$chain.ok -and [int64]$chain.count -eq $events.Count) ("{0} events, head {1}{2}" -f $chain.count, $chain.head, $(if ($chain.problem) { ", problem: $($chain.problem) at $($chain.firstBadSeq)" } else { '' }))
    if ($ExportTo) {
        $doc = [ordered]@{
            format = 'nirapotta-event-log'; version = 1; platform = 'windows'; exportedAt = (Get-Date).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ')
            chain = [ordered]@{ ok = [bool]$chain.ok; count = $events.Count; head = $(if ($events.Count) { $events[$events.Count - 1].hash } else { '0' * 64 }) }
            events = @($events | ForEach-Object { [ordered]@{ seq = [int64]$_.seq; ts = $_.ts; kind = $_.kind; severity = $_.severity; message = $_.message; prev = $_.prev; hash = $_.hash } })
        }
        [System.IO.File]::WriteAllText($ExportTo, ($doc | ConvertTo-Json -Depth 5), (New-Object System.Text.UTF8Encoding($false)))
        Write-Host "         exported to $ExportTo"
    }
} catch {
    Report 'Event log chain' $false $_.Exception.Message
}

# 6. Tray icon starts at sign-in for every user
$run = Get-ItemProperty -Path 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'Nirapotta' -ErrorAction SilentlyContinue
Report 'Tray at sign-in' ($null -ne $run -and $run.Nirapotta -like '*Nirapotta.exe" --tray') ("Run entry: {0}" -f $run.Nirapotta)

# 7. Data folder must not be readable by ordinary users (threat model T2)
$dataDir = Join-Path $env:ProgramData 'Nirapotta'
if (Test-Path $dataDir) {
    $acl = Get-Acl -Path $dataDir
    $sids = $acl.Access | ForEach-Object { $_.IdentityReference.Translate([System.Security.Principal.SecurityIdentifier]).Value }
    $allowed = @('S-1-5-18', 'S-1-5-32-544') # LocalSystem, Administrators
    $extra = @($sids | Where-Object { $allowed -notcontains $_ })
    Report 'Data folder ACL' ($extra.Count -eq 0 -and $acl.AreAccessRulesProtected) ("{0} rules, inheritance blocked: {1}, others: {2}" -f $sids.Count, $acl.AreAccessRulesProtected, ($extra -join ', '))
} else {
    Report 'Data folder ACL' $false "$dataDir not found"
}

if ($failed -gt 0) {
    Write-Host "$failed check(s) failed."
    exit 1
}
Write-Host 'All checks passed.'
