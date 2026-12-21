<#
.SYNOPSIS
    CI only: the camera and microphone watch (decision 043) on real Windows. The runner has no
    camera, so this writes the same records Windows writes when a program uses one
    (HKCU\...\CapabilityAccessManager\ConsentStore, LastUsedTimeStart / LastUsedTimeStop) for
    made-up programs under C:\NirapottaTest, and checks:
      - a program turning on camera and microphone together becomes one "started" notice and one
        pop-up within -NoticeWithinSeconds;
      - turning them off becomes one "stopped" notice with how long they were on;
      - a use shorter than the gap between looks is still one "stopped" notice;
      - location alone is a notice for the list but never a pop-up;
      - the pop-up window really opens (a screenshot is saved for the run's artifacts).
    All test records are removed afterwards.

.NOTES
    Works in Windows PowerShell 5.1 and PowerShell 7. Part of Nirapotta, GPL-3.0.
#>
[CmdletBinding()]
param(
    [string]$App = "$env:ProgramFiles\Nirapotta\App\Nirapotta.exe",
    [string]$Screenshot = "$env:RUNNER_TEMP\sensor\toast.png",
    [int]$NoticeWithinSeconds = 3
)

$ErrorActionPreference = 'Stop'
$failed = 0
function Report([string]$Name, [bool]$Ok, [string]$Detail) {
    $mark = if ($Ok) { 'OK  ' } else { 'FAIL' }
    Write-Host ("[{0}] {1}: {2}" -f $mark, $Name, $Detail)
    if (-not $Ok) { $script:failed++ }
}

$store = 'Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore'
$meeting = 'C:#NirapottaTest#MeetingApp.exe'
$quick = 'C:#NirapottaTest#QuickRecorder.exe'
$maps = 'NirapottaTest.Maps_1a2b3c4d5e6f7'
$created = New-Object System.Collections.Generic.List[string]

# Through .NET: the program keys contain ':' and '#', which PowerShell's registry paths dislike.
function Set-Use([string]$Capability, [string]$Key, [bool]$Packaged, [long]$Start, [long]$Stop) {
    $path = if ($Packaged) { "$store\$Capability\$Key" } else { "$store\$Capability\NonPackaged\$Key" }
    $existing = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey($path)
    if ($null -eq $existing) { $script:created.Add($path) } else { $existing.Close() }
    $k = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey($path)
    try {
        # Windows writes Start first, then Stop: keep that order.
        $k.SetValue('LastUsedTimeStart', [long]$Start, [Microsoft.Win32.RegistryValueKind]::QWord)
        $k.SetValue('LastUsedTimeStop', [long]$Stop, [Microsoft.Win32.RegistryValueKind]::QWord)
    } finally { $k.Close() }
}

function Now { [DateTime]::UtcNow.ToFileTimeUtc() }

$log = Join-Path $env:RUNNER_TEMP 'sensor-watch.log'
Remove-Item $log -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path (Split-Path $Screenshot) | Out-Null

# The leading comma keeps a one-line log an array (PowerShell unrolls arrays a function returns).
function Lines { if (Test-Path $log) { ,[string[]]@(Get-Content -LiteralPath $log -Encoding UTF8) } else { ,[string[]]@() } }
function Since([int]$From) { @((Lines) | Select-Object -Skip $From) }

# Waits until a line matching $Pattern appears after line $From; returns @(seconds, line) or $null.
function Wait-Line([string]$Pattern, [int]$From, [double]$Seconds) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.Elapsed.TotalSeconds -lt $Seconds) {
        $lines = Lines
        for ($i = $From; $i -lt $lines.Count; $i++) {
            if ($lines[$i] -match $Pattern) { return @($sw.Elapsed.TotalSeconds, $lines[$i]) }
        }
        Start-Sleep -Milliseconds 100
    }
    return $null
}

$proc = Start-Process -FilePath $App -ArgumentList '--sensor-watch', '90', "`"$log`"" -PassThru
try {
    $ready = Wait-Line '^ready$' 0 30
    Report 'Watch started' ($null -ne $ready) $(if ($ready) { 'first look taken in {0:N1} s' -f $ready[0] } else { 'no "ready" in 30 s' })
    if (-not $ready) { throw 'The watch did not start.' }

    # 1. A meeting app turns on camera and microphone together.
    $from = (Lines).Count
    $t = Now
    Set-Use 'webcam' $meeting $false $t 0
    Set-Use 'microphone' $meeting $false ($t + 10000) 0
    $n = Wait-Line '^notice\tMeetingApp\tstarted\tCamera,Microphone' $from 10
    Report 'Camera and microphone on = one notice' ($null -ne $n -and $n[0] -le $NoticeWithinSeconds) $(if ($n) { 'after {0:N2} s: {1}' -f $n[0], $n[1] } else { 'none in 10 s' })
    $toast = Wait-Line '^toast\tMeetingApp\t' $from 5
    Report 'Pop-up shown' ($null -ne $toast) $(if ($toast) { $toast[1] } else { 'no pop-up line' })

    # Let the pop-up finish sliding in, then photograph the corner above the taskbar.
    Start-Sleep -Milliseconds 1200
    try {
        Add-Type -AssemblyName System.Windows.Forms, System.Drawing
        $area = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
        $w = [Math]::Min(520, $area.Width); $h = [Math]::Min(220, $area.Height)
        $bmp = New-Object System.Drawing.Bitmap $w, $h
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.CopyFromScreen($area.Right - $w, $area.Bottom - $h, 0, 0, $bmp.Size)
        $bmp.Save($Screenshot, [System.Drawing.Imaging.ImageFormat]::Png)
        $g.Dispose(); $bmp.Dispose()
        Write-Host "Screenshot: $Screenshot"
    } catch {
        Write-Host "No screenshot ($($_.Exception.Message)); not a failure."
    }

    # Only one notice for the pair: no separate camera-only or microphone-only line.
    $dupes = @(Since $from | Where-Object { $_ -match '^notice\tMeetingApp\tstarted\t(Camera|Microphone)$' })
    Report 'No duplicate notices' ($dupes.Count -eq 0) ("{0} extra" -f $dupes.Count)

    # 2. The meeting ends after (pretend) 27 minutes.
    Start-Sleep -Seconds 7   # let the first pop-up leave
    $from = (Lines).Count
    $end = $t + [TimeSpan]::FromMinutes(27).Ticks
    Set-Use 'webcam' $meeting $false $t $end
    Set-Use 'microphone' $meeting $false ($t + 10000) $end
    $n = Wait-Line '^notice\tMeetingApp\tstopped\tCamera,Microphone\t(\d+)' $from 10
    $ok = $null -ne $n -and $n[0] -le $NoticeWithinSeconds -and [int]($n[1] -split "`t")[4] -ge 1619 -and [int]($n[1] -split "`t")[4] -le 1621
    Report 'Turned off = one notice with how long' $ok $(if ($n) { 'after {0:N2} s: {1}' -f $n[0], $n[1] } else { 'none in 10 s' })
    $toast = Wait-Line '^toast\tMeetingApp\t' $from 5
    Report 'Turned-off pop-up shown' ($null -ne $toast) $(if ($toast) { $toast[1] } else { 'no pop-up line' })

    # 3. A use of a moment: started and stopped before the watch looked.
    Start-Sleep -Seconds 7
    $from = (Lines).Count
    $s = Now
    Set-Use 'microphone' $quick $false $s ($s + 20000000)
    $n = Wait-Line '^notice\tQuickRecorder\tstopped\tMicrophone' $from 10
    Report 'A two-second use is still news' ($null -ne $n) $(if ($n) { 'after {0:N2} s: {1}' -f $n[0], $n[1] } else { 'none in 10 s' })
    $started = @(Since $from | Where-Object { $_ -match '^notice\tQuickRecorder\tstarted' })
    Report 'and only one notice' ($started.Count -eq 0) ("{0} started lines" -f $started.Count)

    # 4. Location: listed, never a pop-up.
    Start-Sleep -Seconds 7
    $from = (Lines).Count
    Set-Use 'location' $maps $true (Now) 0
    $n = Wait-Line '^notice\tMaps\tstarted\tLocation' $from 10
    Report 'Location use is noticed' ($null -ne $n) $(if ($n) { $n[1] } else { 'none in 10 s' })
    $toast = Wait-Line '^toast\tMaps\t' $from 3
    Report 'but no pop-up for location' ($null -eq $toast) $(if ($toast) { $toast[1] } else { 'none, as intended' })
}
finally {
    if (-not $proc.HasExited) { Stop-Process -Id $proc.Id -Force }
    foreach ($path in $created) { try { [Microsoft.Win32.Registry]::CurrentUser.DeleteSubKeyTree($path, $false) } catch { Write-Host "Could not remove $path" } }
    Write-Host '--- watch log ---'
    (Lines) | ForEach-Object { Write-Host $_ }
}

if ($failed -gt 0) { throw "$failed sensor watch check(s) failed" }
Write-Host 'Sensor watch checks passed.'
