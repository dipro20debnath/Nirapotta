<#
.SYNOPSIS
    CI only: "stop and quarantine" with Administrator permission (decision 040), through the
    helper the app starts with Windows' Administrator prompt (Nirapotta.Service.exe --admin-*).
    The CI runner is already elevated, so the prompt itself is not shown; everything after it is
    the real code. Requires:
      - a file the service never flagged is refused (exit 20) and left alone, even with the
        same content as a flagged one; a wrong SHA-256 is refused the same way;
      - the Windows folder is refused (exit 17);
      - a flagged file whose folder was swapped for a link to another copy is refused (exit 17)
        and the copy behind the link survives (the handle check, not just the name);
      - a running flagged program is stopped and moved into %ProgramData%\Nirapotta\Quarantine,
        scrambled; the service lists it over the pipe without its key;
      - a program flagged only by a scan (medium, no alert) in a ProgramData folder that only
        Administrators may write is accepted too;
      - restore gives back the identical file without starting it, never overwrites, and
        "delete" removes the quarantined copy.

.NOTES
    Works in Windows PowerShell 5.1 and PowerShell 7. Part of Nirapotta, GPL-3.0.
#>
[CmdletBinding()]
param(
    [string]$Helper = "$env:ProgramFiles\Nirapotta\Service\Nirapotta.Service.exe",
    [int]$AlertWithinSeconds = 15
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
        return [System.Text.Encoding]::UTF8.GetString((Read-Exactly $pipe $length))
    } finally {
        $pipe.Dispose()
    }
}

# The helper's exit code; its own lines go to the log.
function Invoke-Helper([string[]]$Arguments) {
    $quoted = $Arguments | ForEach-Object { '"' + $_ + '"' }
    $p = Start-Process -FilePath $Helper -ArgumentList $quoted -Wait -PassThru -NoNewWindow
    return $p.ExitCode
}

function New-Program([string]$Path) {
    Add-Type -OutputType ConsoleApplication -OutputAssembly $Path -TypeDefinition 'public static class P { public static void Main() { System.Threading.Thread.Sleep(300000); } }'
    return (Get-FileHash -Algorithm SHA256 -LiteralPath $Path).Hash.ToLowerInvariant()
}

function Wait-Alert([string]$Name) {
    $deadline = (Get-Date).AddSeconds($AlertWithinSeconds)
    while ((Get-Date) -lt $deadline) {
        $alert = @((Invoke-Nirapotta 'get-alerts' | ConvertFrom-Json).alerts | Where-Object { $_.kind -eq 'finding' -and "$($_.facts.subject)" -eq "Process: $Name" })[0]
        if ($alert) { return $alert }
        Start-Sleep -Milliseconds 300
    }
    return $null
}

function Get-AdminList { return @((Invoke-Nirapotta 'get-admin-quarantine' | ConvertFrom-Json).quarantine) }

# Exit codes: 0 done; 10 + QuarantineOutcome (Missing 11, Changed 12, Denied 13, InUse 14,
# Occupied 15, Damaged 16, NotAllowed 17); 20 not flagged by the service; 23 no service.
$store = Join-Path $env:ProgramData 'Nirapotta\Quarantine'
$downloads = Join-Path $env:USERPROFILE 'Downloads'
New-Item -ItemType Directory -Force -Path $downloads | Out-Null
$tag = [guid]::NewGuid().ToString('N').Substring(0, 8)
$name = "nirapotta-ci-aq-$tag.exe"
$exe = Join-Path $downloads $name
$sha = New-Program $exe
$process = Start-Process -FilePath $exe -WindowStyle Hidden -PassThru
$alert = Wait-Alert $name
Report 'Alert carries the file' ($alert -and "$($alert.facts.path)" -eq $exe -and "$($alert.facts.sha256)" -eq $sha) ("path {0}, sha256 {1}" -f $alert.facts.path, $alert.facts.sha256)
if (-not $alert) { Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue; exit 1 }

$cleanup = New-Object System.Collections.Generic.List[string]
$cleanup.Add($exe)
try {
    # 1. Only what the service flagged: the same bytes under another name are refused, and so is a wrong hash.
    $twin = Join-Path $downloads "nirapotta-ci-aq-twin-$tag.exe"
    Copy-Item -LiteralPath $exe -Destination $twin
    $cleanup.Add($twin)
    $code = Invoke-Helper @('--admin-quarantine', $twin, $sha)
    Report 'Unflagged file refused' ($code -eq 20 -and (Test-Path -LiteralPath $twin)) "exit $code"
    $code = Invoke-Helper @('--admin-quarantine', $exe, ('0' * 64))
    $process.Refresh()
    Report 'Wrong SHA-256 refused, program untouched' ($code -eq 20 -and -not $process.HasExited) "exit $code, still running: $(-not $process.HasExited)"

    # 2. The Windows folder is never touched.
    $notepad = Join-Path $env:windir 'System32\notepad.exe'
    $code = Invoke-Helper @('--admin-quarantine', $notepad, (Get-FileHash -Algorithm SHA256 -LiteralPath $notepad).Hash)
    Report 'Windows folder refused' ($code -eq 17 -and (Test-Path -LiteralPath $notepad)) "exit $code"

    # 3. A folder swapped for a link: the name says one place, the handle another. Nothing is deleted.
    $dir = Join-Path $downloads "nirapotta-ci-aq-dir-$tag"
    $elsewhere = Join-Path $downloads "nirapotta-ci-aq-elsewhere-$tag"
    New-Item -ItemType Directory -Force -Path $dir, $elsewhere | Out-Null
    $cleanup.Add($dir); $cleanup.Add($elsewhere); $cleanup.Add("$dir-moved")
    $linkName = "nirapotta-ci-aq-link-$tag.exe"
    $linked = Join-Path $dir $linkName
    $linkedSha = New-Program $linked
    $linkedProcess = Start-Process -FilePath $linked -WindowStyle Hidden -PassThru
    $linkedAlert = Wait-Alert $linkName
    Stop-Process -Id $linkedProcess.Id -Force
    $linkedProcess.WaitForExit(5000) | Out-Null
    Start-Sleep -Milliseconds 500
    Copy-Item -LiteralPath $linked -Destination (Join-Path $elsewhere $linkName)
    Rename-Item -LiteralPath $dir -NewName "nirapotta-ci-aq-dir-$tag-moved"
    cmd.exe /c mklink /J "$dir" "$elsewhere" | Out-Null
    $code = Invoke-Helper @('--admin-quarantine', $linked, $linkedSha)
    $survived = Test-Path -LiteralPath (Join-Path $elsewhere $linkName)
    Report 'Folder swapped for a link refused, nothing deleted' ($linkedAlert -and $code -eq 17 -and $survived) "alert: $([bool]$linkedAlert), exit $code, copy behind the link kept: $survived"
    cmd.exe /c rmdir "$dir" | Out-Null

    # 4. Stop and quarantine as Administrator, with the alert's own path and hash.
    $code = Invoke-Helper @('--admin-quarantine', "$($alert.facts.path)", "$($alert.facts.sha256)")
    $process.Refresh()
    $listed = @(Get-AdminList | Where-Object { $_.originalPath -eq $exe })[0]
    $raw = Invoke-Nirapotta 'get-admin-quarantine'
    $bin = if ($listed) { Join-Path $store ($listed.id + '.bin') } else { '' }
    $head = if ($bin -and (Test-Path -LiteralPath $bin)) { [System.IO.File]::ReadAllBytes($bin)[13..14] } else { @() }
    $scrambled = $head.Count -eq 2 -and -not ($head[0] -eq 0x4D -and $head[1] -eq 0x5A)
    $noKey = $raw -notmatch '"key"'
    Report 'Stopped and quarantined as Administrator' ($code -eq 0 -and $process.HasExited -and -not (Test-Path -LiteralPath $exe) -and $listed -and $scrambled -and $noKey) ("exit {0}, process ended: {1}, file gone: {2}, listed by the service: {3}, scrambled: {4}, no key on the pipe: {5}" -f $code, $process.HasExited, -not (Test-Path -LiteralPath $exe), $listed.id, $scrambled, $noKey)

    # 5. Restore: the identical file, not started; then never over something in its place; then delete.
    $code = Invoke-Helper @('--admin-restore', $listed.id)
    $back = (Test-Path -LiteralPath $exe) -and (Get-FileHash -Algorithm SHA256 -LiteralPath $exe).Hash.ToLowerInvariant() -eq $sha
    $running = @(Get-Process | Where-Object { try { $_.Path -eq $exe } catch { $false } }).Count
    $gone = -not @(Get-AdminList | Where-Object { $_.id -eq $listed.id })
    Report 'Restored, identical, not running' ($code -eq 0 -and $back -and $running -eq 0 -and $gone) "exit $code, same SHA-256: $back, running: $running, off the list: $gone"

    $code = Invoke-Helper @('--admin-quarantine', $exe, $sha)
    $again = @(Get-AdminList | Where-Object { $_.originalPath -eq $exe })[0]
    Set-Content -LiteralPath $exe -Value 'placeholder'
    $occupied = Invoke-Helper @('--admin-restore', $again.id)
    $kept = (Get-Content -Raw -LiteralPath $exe).Trim() -eq 'placeholder'
    Report 'Restore does not overwrite' ($code -eq 0 -and $occupied -eq 15 -and $kept) "quarantine exit $code, restore exit $occupied, placeholder kept: $kept"
    $code = Invoke-Helper @('--admin-delete', $again.id)
    $deleted = -not @(Get-AdminList | Where-Object { $_.id -eq $again.id }) -and -not (Test-Path -LiteralPath (Join-Path $store ($again.id + '.bin')))
    Report 'Delete removes the quarantined copy' ($code -eq 0 -and $deleted) "exit $code, gone: $deleted"

    # 6. Flagged only by a scan (medium: no alert), in a folder only Administrators may write.
    $locked = Join-Path $env:ProgramData "nirapotta-ci-aq-$tag"
    New-Item -ItemType Directory -Force -Path $locked | Out-Null
    $cleanup.Add($locked)
    icacls.exe $locked /inheritance:r /grant:r '*S-1-5-18:(OI)(CI)F' '*S-1-5-32-544:(OI)(CI)F' '*S-1-5-32-545:(OI)(CI)RX' | Out-Null
    $tool = Join-Path $locked 'tool.exe'
    $toolSha = New-Program $tool
    $toolProcess = Start-Process -FilePath $tool -WindowStyle Hidden -PassThru
    Start-Sleep -Seconds 2
    $code = Invoke-Helper @('--admin-quarantine', $tool, $toolSha)
    $toolProcess.Refresh()
    $toolItem = @(Get-AdminList | Where-Object { $_.originalPath -eq $tool })[0]
    Report 'Scan-only finding in an Administrators-only folder' ($code -eq 0 -and $toolProcess.HasExited -and -not (Test-Path -LiteralPath $tool) -and $toolItem) "exit $code, rule $($toolItem.rule), process ended: $($toolProcess.HasExited)"
    if ($toolItem) {
        $code = Invoke-Helper @('--admin-restore', $toolItem.id)
        $toolBack = (Test-Path -LiteralPath $tool) -and (Get-FileHash -Algorithm SHA256 -LiteralPath $tool).Hash.ToLowerInvariant() -eq $toolSha
        Report 'Restored into the Administrators-only folder' ($code -eq 0 -and $toolBack) "exit $code, same SHA-256: $toolBack"
    }
} finally {
    Get-Process | Where-Object { try { $_.Path -like '*nirapotta-ci-aq-*' } catch { $false } } | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 500
    foreach ($path in $cleanup) { Remove-Item -LiteralPath $path -Recurse -Force -ErrorAction SilentlyContinue }
}

if ($failed -gt 0) { Write-Host "$failed check(s) failed."; exit 1 }
$summary = @('### Stop and quarantine with Administrator permission', '', 'On real Windows, through the helper the app starts with the Administrator prompt: unflagged files, a wrong hash, the Windows folder and a folder swapped for a link were refused with nothing deleted; a flagged running program was stopped and moved into the protected quarantine (listed over the pipe without its key); a scan-only finding in an Administrators-only folder was accepted; restore gave back the identical file without starting it and never overwrote; delete removed the copy.')
$summary | ForEach-Object { Write-Host $_ }
if ($env:GITHUB_STEP_SUMMARY) { $summary | Out-File -FilePath $env:GITHUB_STEP_SUMMARY -Append -Encoding utf8 }
