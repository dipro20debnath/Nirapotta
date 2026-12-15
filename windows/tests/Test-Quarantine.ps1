<#
.SYNOPSIS
    CI only: "stop and quarantine" and "restore" on real Windows, through the app's own code
    (Nirapotta.exe --quarantine / --restore, the same path as the button).
    Starts an unsigned program from Downloads, takes the path and SHA-256 from its real-time
    alert, then requires:
      - a wrong SHA-256 is refused and the program keeps running (nothing stopped first);
      - a file in the Windows folder is refused;
      - with the right SHA-256: the process ends, the file leaves Downloads, the quarantined
        copy is scrambled (no MZ header);
      - restore puts back the identical file and does not start it;
      - restore never overwrites a file that took its place.

.NOTES
    Works in Windows PowerShell 5.1 and PowerShell 7. Part of Nirapotta, GPL-3.0.
#>
[CmdletBinding()]
param(
    [string]$App = "$env:ProgramFiles\Nirapotta\App\Nirapotta.exe",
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
        return [System.Text.Encoding]::UTF8.GetString((Read-Exactly $pipe $length)) | ConvertFrom-Json
    } finally {
        $pipe.Dispose()
    }
}

function Invoke-App([string[]]$Arguments) {
    $quoted = $Arguments | ForEach-Object { '"' + $_ + '"' }
    $p = Start-Process -FilePath $App -ArgumentList $quoted -Wait -PassThru
    return $p.ExitCode
}

# The outcome codes: 10 + QuarantineOutcome (Done 0, Missing 1, Changed 2, Denied 3, InUse 4, Occupied 5, Damaged 6, NotAllowed 7).
$store = Join-Path $env:LOCALAPPDATA 'Nirapotta\Quarantine'

# 1. A dangerous program starts, and the real-time watch reports it with its path and hash.
$downloads = Join-Path $env:USERPROFILE 'Downloads'
New-Item -ItemType Directory -Force -Path $downloads | Out-Null
$name = 'nirapotta-ci-q-' + [guid]::NewGuid().ToString('N').Substring(0, 8) + '.exe'
$exe = Join-Path $downloads $name
Add-Type -OutputType ConsoleApplication -OutputAssembly $exe -TypeDefinition 'public static class P { public static void Main() { System.Threading.Thread.Sleep(300000); } }'
$sha = (Get-FileHash -Algorithm SHA256 -LiteralPath $exe).Hash.ToLowerInvariant()
$process = Start-Process -FilePath $exe -WindowStyle Hidden -PassThru
$alert = $null
$deadline = (Get-Date).AddSeconds($AlertWithinSeconds)
while (-not $alert -and (Get-Date) -lt $deadline) {
    $alert = @((Invoke-Nirapotta 'get-alerts').alerts | Where-Object { $_.kind -eq 'finding' -and "$($_.facts.subject)" -eq "Process: $name" })[0]
    if (-not $alert) { Start-Sleep -Milliseconds 300 }
}
Report 'Alert carries the file' ($alert -and "$($alert.facts.path)" -eq $exe -and "$($alert.facts.sha256)" -eq $sha) ("path {0}, sha256 {1}" -f $alert.facts.path, $alert.facts.sha256)
if (-not $alert) { Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue; exit 1 }

try {
    # 2. A wrong hash: refused before anything is stopped.
    $code = Invoke-App @('--quarantine', $exe, ('0' * 64))
    $process.Refresh()
    Report 'Wrong SHA-256 refused, program untouched' ($code -eq 12 -and -not $process.HasExited -and (Test-Path -LiteralPath $exe)) "exit $code, still running: $(-not $process.HasExited)"

    # 3. The Windows folder is never touched.
    $notepad = Join-Path $env:windir 'System32\notepad.exe'
    $code = Invoke-App @('--quarantine', $notepad, (Get-FileHash -Algorithm SHA256 -LiteralPath $notepad).Hash)
    Report 'Windows folder refused' ($code -eq 17 -and (Test-Path -LiteralPath $notepad)) "exit $code"

    # 4. Stop and quarantine, with the alert's own path and hash.
    $code = Invoke-App @('--quarantine', "$($alert.facts.path)", "$($alert.facts.sha256)")
    $process.Refresh()
    $meta = @(Get-ChildItem -LiteralPath $store -Filter *.json -ErrorAction SilentlyContinue | Where-Object { (Get-Content -Raw -LiteralPath $_.FullName | ConvertFrom-Json).originalPath -eq $exe })[0]
    $item = if ($meta) { Get-Content -Raw -LiteralPath $meta.FullName | ConvertFrom-Json } else { $null }
    $bin = if ($item) { Join-Path $store ($item.id + '.bin') } else { '' }
    $head = if ($bin -and (Test-Path -LiteralPath $bin)) { [System.IO.File]::ReadAllBytes($bin)[13..14] } else { @() }
    $scrambled = $head.Count -eq 2 -and -not ($head[0] -eq 0x4D -and $head[1] -eq 0x5A)
    Report 'Stopped and quarantined' ($code -eq 0 -and $process.HasExited -and -not (Test-Path -LiteralPath $exe) -and $item -and $scrambled) ("exit {0}, process ended: {1}, file gone: {2}, entry: {3}, scrambled: {4}" -f $code, $process.HasExited, -not (Test-Path -LiteralPath $exe), $item.id, $scrambled)

    # 5. Restore puts back the very same file, and does not start it.
    $code = Invoke-App @('--restore', $item.id)
    $back = (Test-Path -LiteralPath $exe) -and (Get-FileHash -Algorithm SHA256 -LiteralPath $exe).Hash.ToLowerInvariant() -eq $sha
    $running = @(Get-Process | Where-Object { try { $_.Path -eq $exe } catch { $false } }).Count
    Report 'Restored, identical, not running' ($code -eq 0 -and $back -and $running -eq 0 -and -not (Test-Path -LiteralPath $meta.FullName)) "exit $code, same SHA-256: $back, running: $running"

    # 6. Restore never overwrites what took the file's place.
    $code = Invoke-App @('--quarantine', $exe, $sha)
    $item = @(Get-ChildItem -LiteralPath $store -Filter *.json | ForEach-Object { Get-Content -Raw -LiteralPath $_.FullName | ConvertFrom-Json } | Where-Object { $_.originalPath -eq $exe })[0]
    Set-Content -LiteralPath $exe -Value 'placeholder'
    $occupied = Invoke-App @('--restore', $item.id)
    $kept = (Get-Content -Raw -LiteralPath $exe).Trim() -eq 'placeholder'
    Report 'Restore does not overwrite' ($code -eq 0 -and $occupied -eq 15 -and $kept) "quarantine exit $code, restore exit $occupied, placeholder kept: $kept"
    Remove-Item -LiteralPath $exe
    $code = Invoke-App @('--restore', $item.id)
    Report 'Restore once the place is free' ($code -eq 0 -and (Get-FileHash -Algorithm SHA256 -LiteralPath $exe).Hash.ToLowerInvariant() -eq $sha) "exit $code"
} finally {
    Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $exe -ErrorAction SilentlyContinue
}

if ($failed -gt 0) { Write-Host "$failed check(s) failed."; exit 1 }
$summary = @('### Stop and quarantine', '', "On real Windows: wrong hash refused with the program left running; the Windows folder refused; stop and quarantine ended the process and moved a scrambled copy; restore gave back the identical file without starting it; restore never overwrote a file in its place.")
$summary | ForEach-Object { Write-Host $_ }
if ($env:GITHUB_STEP_SUMMARY) { $summary | Out-File -FilePath $env:GITHUB_STEP_SUMMARY -Append -Encoding utf8 }
