<#
.SYNOPSIS
    CI only: what a user does first. Opens the installed app's window, presses "Scan now" and checks
    that a score and the result cards appear, that the window keeps answering while the scan runs,
    and that nothing crashes. Saves pictures of the window during and after the scan (decision 048:
    the radar turns only while the scan runs; the tick is shown only when it was earned).

.NOTES
    Works in Windows PowerShell 5.1 and PowerShell 7. ASCII only. Part of Nirapotta, GPL-3.0.
#>
[CmdletBinding()]
param(
    [string]$App = "$env:ProgramFiles\Nirapotta\App\Nirapotta.exe",
    [Parameter(Mandatory = $true)] [string]$PolicyVersion,
    [string]$Pictures = "$env:RUNNER_TEMP\scan-window",
    [int]$WithinSeconds = 60
)

$ErrorActionPreference = 'Stop'
$failed = 0
function Report([string]$Name, [bool]$Ok, [string]$Detail) {
    Write-Host ("[{0}] {1}: {2}" -f $(if ($Ok) { 'OK  ' } else { 'FAIL' }), $Name, $Detail)
    if (-not $Ok) { $script:failed++ }
}

Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing, System.Windows.Forms
Add-Type -Namespace Nirapotta -Name ScanPic -MemberDefinition @'
[DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr window, IntPtr dc, uint flags);
[DllImport("user32.dll")] public static extern bool SystemParametersInfo(uint action, uint param, IntPtr value, uint flags);
[DllImport("user32.dll", EntryPoint = "SystemParametersInfo")] public static extern bool ReadParameter(uint action, uint param, out int value, uint flags);
'@
New-Item -ItemType Directory -Force -Path $Pictures | Out-Null
$dir = Join-Path $env:LOCALAPPDATA 'Nirapotta'
New-Item -ItemType Directory -Force -Path $dir | Out-Null
$json = '{"language":"bn","simpleMode":false,"onboardingDone":true,"consent":{"granted":true,"policyVersion":"' + $PolicyVersion + '","at":"2026-01-01T00:00:00+00:00"}}'
[System.IO.File]::WriteAllText((Join-Path $dir 'settings.json'), $json, (New-Object System.Text.UTF8Encoding $false))

# "Animation effects" on, as on most computers (SPI_GET/SETCLIENTAREAANIMATION); put back at the end.
$was = 0
[void][Nirapotta.ScanPic]::ReadParameter(0x1042, 0, [ref]$was, 0)
[void][Nirapotta.ScanPic]::SystemParametersInfo(0x1043, 0, [IntPtr]1, 3)
Write-Host "Animation effects were $(if ($was) { 'on' } else { 'off' }); on for this test."

Get-Process Nirapotta -ErrorAction SilentlyContinue | Stop-Process -Force
$AE = [System.Windows.Automation.AutomationElement]
$tree = [System.Windows.Automation.TreeScope]
$proc = Start-Process -FilePath $App -PassThru
try {
    $byProcess = New-Object System.Windows.Automation.PropertyCondition($AE::ProcessIdProperty, $proc.Id)
    $win = $null
    for ($i = 0; $i -lt 60 -and -not $win; $i++) { Start-Sleep -Milliseconds 500; $win = $AE::RootElement.FindFirst($tree::Children, $byProcess) }
    if (-not $win) { throw 'No window in 30 s' }
    Start-Sleep -Seconds 2
    $handle = [IntPtr]$win.Current.NativeWindowHandle
    function By-Id([string]$Id) { $win.FindFirst($tree::Descendants, (New-Object System.Windows.Automation.PropertyCondition($AE::AutomationIdProperty, $Id))) }
    function Save-Picture([string]$Name) {
        $r = $win.Current.BoundingRectangle
        $bmp = New-Object System.Drawing.Bitmap ([int]$r.Width), ([int]$r.Height)
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $dc = $g.GetHdc()
        [void][Nirapotta.ScanPic]::PrintWindow($handle, $dc, 2)   # PW_RENDERFULLCONTENT
        $g.ReleaseHdc($dc); $g.Dispose()
        $bmp.Save((Join-Path $Pictures "$Name.png"), [System.Drawing.Imaging.ImageFormat]::Png)
        $bmp.Dispose()
    }

    # The live score may already be on the page, so a score alone proves nothing. A finished scan is:
    # the button was switched off, came back, reads "Scan again", and no message about a problem stays.
    $button = By-Id 'ScanButton'
    if (-not $button) { throw 'No scan button' }
    $first = $button.Current.Name
    foreach ($round in 1, 2) {
        $sw = [Diagnostics.Stopwatch]::StartNew()
        $button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        $n = 0; $slowest = 0; $started = $false; $finished = $false
        while ($sw.Elapsed.TotalSeconds -lt $WithinSeconds) {
            $t = $sw.Elapsed.TotalMilliseconds
            $enabled = $button.Current.IsEnabled
            $slowest = [Math]::Max($slowest, $sw.Elapsed.TotalMilliseconds - $t)
            if (-not $enabled) { $started = $true }
            elseif ($started) { $finished = $true; break }
            if ($started -and $n -lt 6) { Save-Picture ('scan{0}-{1}' -f $round, $n++) }
            Start-Sleep -Milliseconds 50
        }
        $took = $sw.Elapsed.TotalSeconds
        Save-Picture "after$round-0"
        Start-Sleep -Milliseconds 1500; Save-Picture "after$round-1"
        $band = By-Id 'BandText'
        $message = By-Id 'ScanMessage'
        $said = if ($message) { $message.Current.Name } else { '' }
        $ok = $finished -and $band -and $band.Current.Name -and -not $said -and $button.Current.Name -ne $first
        Report "Scan $round from the window ends with a score" $ok ('started: {0}, finished: {1} after {2:N1} s, score: {3}, button: {4}, message: "{5}"' -f $started, $finished, $took, $(if ($band) { $band.Current.Name } else { 'none' }), $button.Current.Name, $said)
        Report "The window answers during scan $round" ($slowest -lt 2000) ('slowest answer {0:N0} ms, {1} pictures while scanning' -f $slowest, $n)
    }
    $watch = By-Id 'WatchText'
    Report 'The watch line is there' ($null -ne $watch -and $watch.Current.Name.Length -gt 0) $(if ($watch) { $watch.Current.Name } else { 'missing' })
    Report 'The app is still running' (-not $proc.HasExited) "process $($proc.Id)"
} finally {
    [void][Nirapotta.ScanPic]::SystemParametersInfo(0x1043, 0, [IntPtr]$was, 3)
    Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue
    Remove-Item (Join-Path $dir 'settings.json') -ErrorAction SilentlyContinue
}
if ($failed -gt 0) { throw "$failed scan window check(s) failed" }
Write-Host 'Scan window checks passed.'
