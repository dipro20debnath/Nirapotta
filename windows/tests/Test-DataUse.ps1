<#
.SYNOPSIS
    CI only: the "internet data by program" list (decision 047) on real Windows. Downloads one
    public file with Windows' own curl.exe and checks that the list says curl received that much,
    how long that took, and that the open window shows curl too. With -ExpectUnsupported (Windows
    Server keeps no such count) it checks that the app says so instead of failing.

.NOTES
    Works in Windows PowerShell 5.1 and PowerShell 7. ASCII only. Part of Nirapotta, GPL-3.0.
#>
[CmdletBinding()]
param(
    [string]$App = "$env:ProgramFiles\Nirapotta\App\Nirapotta.exe",
    [string]$Url = 'https://nodejs.org/dist/v22.11.0/node-v22.11.0-x64.msi',
    [string]$PolicyVersion = '',
    [string]$Screenshot = "$env:RUNNER_TEMP\data\card.png",
    [int]$WithinSeconds = 180,
    [switch]$ExpectUnsupported
)

$ErrorActionPreference = 'Stop'
$failed = 0
function Report([string]$Name, [bool]$Ok, [string]$Detail) {
    Write-Host ("[{0}] {1}: {2}" -f $(if ($Ok) { 'OK  ' } else { 'FAIL' }), $Name, $Detail)
    if (-not $Ok) { $script:failed++ }
}

$list = Join-Path $env:RUNNER_TEMP 'data-list.tsv'
function Read-List {
    Remove-Item $list -ErrorAction SilentlyContinue
    $p = Start-Process -FilePath $App -ArgumentList '--data-list', "`"$list`"" -PassThru
    if (-not $p.WaitForExit(60000)) { Stop-Process -Id $p.Id -Force; throw 'The list did not finish in 60 s' }
    if (-not (Test-Path $list)) { throw "No list written (exit code $($p.ExitCode))" }
    ,[string[]]@(Get-Content -LiteralPath $list -Encoding UTF8)
}
# Bytes received by Windows' curl; the CI machine has other curls (Git's), which are other rows.
function Received([string[]]$Lines) {
    foreach ($line in $Lines) {
        $f = $line -split "`t"
        if ($f[0] -eq 'app' -and $f[2] -like '?:\windows\system32\curl.exe') { return [long]$f[3] }
    }
    return [long]0
}

$first = Read-List
$outcome = ($first[0] -split "`t")[1]
if ($ExpectUnsupported) {
    Report 'Windows without this count' ($outcome -eq 'Unsupported' -and $first.Count -eq 1) "outcome $outcome, $($first.Count - 1) programs"
    if ($failed -gt 0) { throw 'data list check failed' }
    return
}
Report 'Windows gives the count' ($outcome -eq 'Ok' -and $first.Count -gt 1) "outcome $outcome, $($first.Count - 1) programs"

$file = Join-Path $env:RUNNER_TEMP 'data-use.bin'
& "$env:SystemRoot\System32\curl.exe" -sSfL -o $file $Url
if ($LASTEXITCODE -ne 0) { throw "curl exited with $LASTEXITCODE" }
$size = (Get-Item $file).Length
Remove-Item $file
$before = Received $first
$sw = [Diagnostics.Stopwatch]::StartNew()
do {
    Start-Sleep -Seconds 5
    $now = Read-List
    $more = (Received $now) - $before
} while ($more -lt $size -and $sw.Elapsed.TotalSeconds -lt $WithinSeconds)
$ratio = $more / $size
Report 'A download is counted for the program that did it' ($ratio -ge 1.0 -and $ratio -le 1.1) ("{0:N0} bytes downloaded, {1:N0} counted ({2:P1}), {3:N0} s after the end" -f $size, $more, $ratio, $sw.Elapsed.TotalSeconds)
$now | Select-Object -First 25 | ForEach-Object { Write-Host "  $_" }

# The window, as a user sees it.
$dir = Join-Path $env:LOCALAPPDATA 'Nirapotta'
New-Item -ItemType Directory -Force -Path $dir, (Split-Path $Screenshot) | Out-Null
$json = '{"language":"bn","simpleMode":false,"onboardingDone":true,"consent":{"granted":true,"policyVersion":"' + $PolicyVersion + '","at":"2026-01-01T00:00:00+00:00"}}'
[System.IO.File]::WriteAllText((Join-Path $dir 'settings.json'), $json, (New-Object System.Text.UTF8Encoding $false))
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing, System.Windows.Forms
$AE = [System.Windows.Automation.AutomationElement]
$tree = [System.Windows.Automation.TreeScope]
$proc = Start-Process -FilePath $App -PassThru
try {
    $byProcess = New-Object System.Windows.Automation.PropertyCondition($AE::ProcessIdProperty, $proc.Id)
    $win = $null
    for ($i = 0; $i -lt 60 -and -not $win; $i++) { Start-Sleep -Milliseconds 500; $win = $AE::RootElement.FindFirst($tree::Children, $byProcess) }
    if (-not $win) { throw 'No window in 30 s' }
    $row = $null
    for ($i = 0; $i -lt 40 -and -not $row; $i++) {
        Start-Sleep -Milliseconds 500
        $row = @($win.FindAll($tree::Descendants, [System.Windows.Automation.Condition]::TrueCondition) | Where-Object { $_.Current.Name -match '\bcurl\b' }) | Select-Object -First 1
    }
    # The row's name is what Narrator reads: "The curl executable (curl.exe): 29.2 MB. ..."
    Report 'The window lists curl, in words' ($null -ne $row -and $row.Current.Name -match '^[^{]*curl[^{]*: [\d.,]+ MB\. ') $(if ($row) { $row.Current.Name } else { 'not found in 20 s' })

    # Scroll the card to the top of the window and photograph it.
    $byId = New-Object System.Windows.Automation.PropertyCondition($AE::AutomationIdProperty, 'DataHeader')
    $canScroll = New-Object System.Windows.Automation.PropertyCondition($AE::IsScrollPatternAvailableProperty, $true)
    $scroll = $win.FindFirst($tree::Descendants, $canScroll).GetCurrentPattern([System.Windows.Automation.ScrollPattern]::Pattern)
    $top = $win.Current.BoundingRectangle.Top
    for ($at = 0; $at -le 100; $at += 1) {
        $scroll.SetScrollPercent([System.Windows.Automation.ScrollPattern]::NoScroll, $at)
        Start-Sleep -Milliseconds 60
        $h = $win.FindFirst($tree::Descendants, $byId)
        if ($h -and -not $h.Current.IsOffscreen -and $h.Current.BoundingRectangle.Top -lt $top + 120) { break }
    }
    Start-Sleep -Seconds 1
    $r = $win.Current.BoundingRectangle
    $bmp = New-Object System.Drawing.Bitmap ([int]$r.Width), ([int]$r.Height)
    # The window's own picture, not the screen's: the runner's Windows 11 has its welcome page on top.
    Add-Type -Namespace Nirapotta -Name Pic -MemberDefinition '[DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr window, IntPtr dc, uint flags);'
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $dc = $g.GetHdc()
    [void][Nirapotta.Pic]::PrintWindow([IntPtr]$win.Current.NativeWindowHandle, $dc, 2)   # PW_RENDERFULLCONTENT
    $g.ReleaseHdc($dc)
    $g.Dispose()
    $bmp.Save($Screenshot, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    Write-Host "Screenshot: $Screenshot"
} finally {
    Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue
    Remove-Item (Join-Path $dir 'settings.json') -ErrorAction SilentlyContinue
}
if ($failed -gt 0) { throw "$failed data list check(s) failed" }
Write-Host 'Data list checks passed.'
