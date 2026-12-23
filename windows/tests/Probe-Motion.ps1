# Temporary (decision 051): films the new animations in the real app. Removed after use. ASCII only.
param([string]$App = "$env:ProgramFiles\Nirapotta\App\Nirapotta.exe", [string]$PolicyVersion, [switch]$DataOnly, [switch]$FixOnly)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing, WindowsBase
Add-Type -ReferencedAssemblies System.Drawing, System.Core -TypeDefinition @'
using System; using System.Collections.Generic; using System.Diagnostics; using System.Drawing; using System.Drawing.Imaging; using System.Runtime.InteropServices; using System.Threading;
public class Rec {
  [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr w, IntPtr dc, uint f);
  [DllImport("user32.dll")] public static extern bool SystemParametersInfo(uint action, uint param, IntPtr value, uint flags);
  volatile bool stop; Thread t; public Stopwatch Clock = new Stopwatch(); public int Taken;
  public List<KeyValuePair<long, Bitmap>> Frames = new List<KeyValuePair<long, Bitmap>>();
  static byte[] Bytes(Bitmap b) { var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb); var a = new byte[d.Stride * b.Height]; Marshal.Copy(d.Scan0, a, 0, a.Length); b.UnlockBits(d); return a; }
  public void Start(IntPtr w, int W, int H, int x, int y, int cw, int ch) {
    t = new Thread(delegate() {
      byte[] last = null; Clock.Start();
      using (var full = new Bitmap(W, H)) while (!stop) {
        long at = Clock.ElapsedMilliseconds;
        using (var g = Graphics.FromImage(full)) { var dc = g.GetHdc(); PrintWindow(w, dc, 2); g.ReleaseHdc(dc); }
        var cut = full.Clone(new Rectangle(x, y, cw, ch), PixelFormat.Format24bppRgb); var now = Bytes(cut); Taken++;
        bool same = last != null && last.Length == now.Length; if (same) for (int i = 0; i < now.Length; i++) if (now[i] != last[i]) { same = false; break; }
        if (same) cut.Dispose(); else { Frames.Add(new KeyValuePair<long, Bitmap>(at, cut)); last = now; }
        int left = (int)(66 - (Clock.ElapsedMilliseconds - at)); if (left > 0) Thread.Sleep(left);
      } }); t.Start(); }
  public void Stop(string dir, string name) { stop = true; t.Join(); foreach (var f in Frames) { f.Value.Save(System.IO.Path.Combine(dir, name + "-" + f.Key.ToString("D5") + ".png"), ImageFormat.Png); f.Value.Dispose(); } }
}
'@
$dir = "$env:RUNNER_TEMP\pics"; New-Item -ItemType Directory -Force $dir | Out-Null
$settings = Join-Path $env:LOCALAPPDATA 'Nirapotta'; New-Item -ItemType Directory -Force $settings | Out-Null
[IO.File]::WriteAllText("$settings\settings.json", '{"language":"bn","simpleMode":false,"onboardingDone":true,"consent":{"granted":true,"policyVersion":"' + $PolicyVersion + '","at":"2026-01-01T00:00:00+00:00"}}')
[void][Rec]::SystemParametersInfo(0x1043, 0, [IntPtr]1, 3)
Get-Process Nirapotta -ErrorAction SilentlyContinue | Stop-Process -Force
if ($FixOnly) {
    foreach ($x in @((Get-MpPreference).ExclusionPath)) { if ($x) { Remove-MpPreference -ExclusionPath $x -ErrorAction SilentlyContinue } }
    Set-MpPreference -DisableRealtimeMonitoring $false -ErrorAction SilentlyContinue; Start-Sleep 4
}
if (-not $DataOnly) { Set-NetFirewallProfile -Profile Domain, Private, Public -Enabled False }
$AE = [System.Windows.Automation.AutomationElement]; $tree = [System.Windows.Automation.TreeScope]
$proc = Start-Process -FilePath $App -PassThru
$byProcess = New-Object System.Windows.Automation.PropertyCondition($AE::ProcessIdProperty, $proc.Id)
$win = $null; for ($i = 0; $i -lt 100 -and -not $win; $i++) { Start-Sleep -Milliseconds 200; $win = $AE::RootElement.FindFirst($tree::Children, $byProcess) }
$handle = [IntPtr]$win.Current.NativeWindowHandle
function By-Id([string]$Id) { $win.FindFirst($tree::Descendants, (New-Object System.Windows.Automation.PropertyCondition($AE::AutomationIdProperty, $Id))) }
function Press($e) { $e.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke() }
function Clip([string]$Name, [double]$Seconds, [int]$Top, [int]$Height, [scriptblock]$Do) {
    $r = $win.Current.BoundingRectangle; $h = [Math]::Min($Height, [int]$r.Height - $Top)
    $rec = New-Object Rec; $rec.Start($handle, [int]$r.Width, [int]$r.Height, 16, $Top, [int]$r.Width - 32, $h)
    Start-Sleep -Milliseconds 200
    try { & $Do } catch { Write-Host "$Name : $_" }
    Start-Sleep -Milliseconds ([int]($Seconds * 1000)); $rec.Stop($dir, $Name)
    Write-Host ("CLIP {0}: {1} looks, {2} different, {3} ms" -f $Name, $rec.Taken, $rec.Frames.Count, $rec.Clock.ElapsedMilliseconds)
}
$scroll = $win.FindFirst($tree::Descendants, (New-Object System.Windows.Automation.PropertyCondition($AE::IsScrollPatternAvailableProperty, $true))).GetCurrentPattern([System.Windows.Automation.ScrollPattern]::Pattern)
function To([double]$At) { $scroll.SetScrollPercent([System.Windows.Automation.ScrollPattern]::NoScroll, $At) }
# Brings an element near the top; returns its distance from the window's top.
function Reach([string]$Id, [int]$Below = 90, [switch]$Quiet) {
    $top = $win.Current.BoundingRectangle.Top
    for ($p = 0.0; $p -le 100; $p += 0.5) { To $p; Start-Sleep -Milliseconds 15; $e = By-Id $Id; if ($e -and $e.Current.BoundingRectangle.Height -gt 0 -and $e.Current.BoundingRectangle.Top -lt $top + $Below) { break } }
    Start-Sleep -Milliseconds 400
    [int]($e.Current.BoundingRectangle.Top - $top)
}
function Say([string]$Id) { $e = By-Id $Id; "$Id = $(if ($e) { $e.Current.Name } else { '-' })" }
function Scan-Done { $b = By-Id 'ScanButton'; for ($i = 0; $i -lt 200 -and -not $b.Current.IsEnabled; $i++) { Start-Sleep -Milliseconds 100 } }
try {
    if ($DataOnly) {
        Start-Sleep 6
        # From far above, so that the bars are first seen inside the clip.
        $y = Reach 'DataToday' 420
        Clip 'bars' 2 60 560 { $v = $scroll.Current.VerticalScrollPercent; To ($v + 6) }
        Clip 'barsweek' 2 60 560 { (By-Id 'DataWeek').GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select() }
        return
    }
    if ($FixOnly) {
        Start-Sleep 4; Press (By-Id 'ScanButton'); Start-Sleep 1; Scan-Done; Start-Sleep 2
        Write-Host (Say 'BandText') (Say 'Gauge') (Say 'ScoreRose')
        Clip 'fix' 2.5 40 520 { Press (By-Id 'FixButton'); Start-Sleep 1; for ($i = 0; $i -lt 300 -and -not (By-Id 'FixButton').Current.IsEnabled; $i++) { Start-Sleep -Milliseconds 100; if (-not (By-Id 'FixButton')) { break } } }
        Write-Host (Say 'BandText') (Say 'Gauge') (Say 'ScoreRose') (Say 'FixMessage')
        $y = Reach 'FixMessage' 300
        Clip 'fixed' 0.2 40 560 { }
        Set-NetFirewallProfile -Profile Domain, Private, Public -Enabled False
        To 0; Press (By-Id 'ScanButton'); Start-Sleep 1; Scan-Done; Start-Sleep 2
        $y = Reach 'FixButton' 300
        Clip 'fixsign' 2.5 40 560 { Press (By-Id 'FixButton'); Start-Sleep 5 }
        Write-Host (Say 'BandText') (Say 'Gauge') (Say 'ScoreRose') (Say 'FixMessage')
        return
    }
    Clip 'open' 3 60 420 { }
    Start-Sleep 5; Scan-Done
    Clip 'scan' 0.5 60 420 { Press (By-Id 'ScanButton'); Start-Sleep -Milliseconds 300; Scan-Done; Start-Sleep 1 }
    Write-Host (Say 'BandText') (Say 'Gauge') (Say 'ScoreRose')
    Set-NetFirewallProfile -Profile Domain, Private, Public -Enabled True
    Clip 'rise' 0.5 60 460 { Press (By-Id 'ScanButton'); Start-Sleep -Milliseconds 300; Scan-Done; Start-Sleep -Milliseconds 1800 }
    Write-Host (Say 'BandText') (Say 'Gauge') (Say 'ScoreRose')

    $y = Reach 'TipTitle' 200
    $next = $win.FindAll($tree::Descendants, (New-Object System.Windows.Automation.PropertyCondition($AE::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)))
    $label = ([xml](Get-Content -Raw -Encoding UTF8 "$PSScriptRoot\..\src\Nirapotta.App\Themes\Strings.bn.xaml")).ResourceDictionary.String
    function Text([string]$Key) { ($label | Where-Object { $_.Key -eq $Key }).'#text' }
    $tip = $next | Where-Object { $_.Current.Name -eq (Text 'Tip_Next') } | Select-Object -First 1
    Clip 'tip' 1 ($y - 50) 260 { Press $tip }

    $y = Reach 'LinkInput' 130
    foreach ($l in @(@('linkdanger', 'https://bkash-bonus.example/login'), @('linkcaution', 'http://bit.ly/abc'), @('linknone', 'https://example.com/'))) {
        (By-Id 'LinkInput').GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($l[1])
        Start-Sleep -Milliseconds 300
        Clip $l[0] 1.4 ($y - 50) 240 { Press (By-Id 'LinkButton') }
        Write-Host (Say 'LinkVerdictText')
    }
    $y = Reach 'PwnedInput' 130
    foreach ($w in @(@('pwned', 'password123'), @('pwnednone', [guid]::NewGuid().ToString()))) {
        (By-Id 'PwnedInput').GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($w[1])
        Clip $w[0] 2.5 ($y - 20) 240 { Press (By-Id 'PwnedButton') }
        Write-Host (Say 'PwnedResult')
    }
    $y = Reach 'CanaryStatus' 200
    Clip 'canary' 2.5 ($y - 60) 200 { Press (By-Id 'CanaryButton') }
    Write-Host (Say 'CanaryStatus')
    $y = Reach 'MythButton' 120
    Clip 'myth' 0.8 ($y - 20) 460 { Press (By-Id 'MythButton'); Start-Sleep 1; Press (By-Id 'MythButton') }
    $y = Reach 'MythButton' 120

    To 0; Start-Sleep 1
    $downloads = Join-Path $env:USERPROFILE 'Downloads'; New-Item -ItemType Directory -Force $downloads | Out-Null
    $exe = Join-Path $downloads 'free-gift.exe'
    Add-Type -OutputType ConsoleApplication -OutputAssembly $exe -TypeDefinition 'public static class P { public static void Main() { System.Threading.Thread.Sleep(300000); } }'
    for ($i = 0; $i -lt 100 -and (By-Id 'WatchText').Current.Name -ne (Text 'Live_Watching'); $i++) { Start-Sleep 2 }
    Write-Host (Say 'WatchText')
    $y = Reach 'BandText' 80
    Clip 'alert' 9 50 580 { Start-Process -FilePath $exe -WindowStyle Hidden }
    Write-Host (Say 'LiveWarningText')
    $y = Reach 'AlertsHeader' 80
    $all = $win.FindAll($tree::Descendants, (New-Object System.Windows.Automation.PropertyCondition($AE::NameProperty, (Text 'Quarantine_Button'))))
    Write-Host "quarantine buttons: $($all.Count)"
    $go = @($all | Where-Object { $_.Current.ControlType -eq [System.Windows.Automation.ControlType]::Button })[0]
    Press $go; Start-Sleep 2
    $dialog = $null
    foreach ($w in $AE::RootElement.FindAll($tree::Subtree, $byProcess)) {
        if ($w.Current.ControlType -eq [System.Windows.Automation.ControlType]::Button -and $w.Current.Name -eq (Text 'Quarantine_Button')) {
            $top = [System.Windows.Automation.TreeWalker]::ControlViewWalker.GetParent($w); while ($top -and $top.Current.ControlType -ne [System.Windows.Automation.ControlType]::Window) { $top = [System.Windows.Automation.TreeWalker]::ControlViewWalker.GetParent($top) }
            if ($top -and $top.Current.NativeWindowHandle -ne [int]$handle) { $dialog = $w; break }
        }
    }
    Clip 'box' 3 50 580 { Press $dialog }
    Write-Host (Say 'QuarantineMessage')
} finally {
    Get-Process Nirapotta -ErrorAction SilentlyContinue | Stop-Process -Force
    Set-NetFirewallProfile -Profile Domain, Private, Public -Enabled True
    foreach ($f in Get-ChildItem "$dir\*.png") {
        $b = [Convert]::ToBase64String([IO.File]::ReadAllBytes($f.FullName))
        for ($i = 0; $i -lt $b.Length; $i += 8000) { [Console]::Out.WriteLine("PNG:" + $f.BaseName + ":" + $b.Substring($i, [Math]::Min(8000, $b.Length - $i))) }
    }
}
