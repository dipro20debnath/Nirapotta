<#
.SYNOPSIS
    Day 23: what Narrator gets from Nirapotta's windows, read through UI Automation (the same
    interface Narrator uses), and whether a Windows contrast theme really recolours the app.

.DESCRIPTION
    Starts the installed app on onboarding or on the main window and checks:
      - every button, box and other control a keyboard can reach has a name Narrator can read;
      - no name is program text (a list item named "CheckView { Icon = ...");
      - no name is only a sign (Narrator would say "multiplication x");
      - the window has headings, so Narrator users can jump between sections.
    With -HighContrast it turns on a Windows contrast theme first and checks the screenshot:
    the app's own teal (#0F766E) must be gone, and the theme's hyperlink colour (which the
    app's high-contrast tokens use for the shield) must be there. The same check without the
    theme is the control: there the teal must be present.

    Writes a screenshot and a list of every element to -Out. Throws on a failed check.
    ASCII only: Windows PowerShell 5.1 reads scripts without a BOM as ANSI.

.EXAMPLE
    ./tests/A11y-Audit.ps1 -Exe "$env:ProgramFiles\Nirapotta\App\Nirapotta.exe" -Window main -PolicyVersion 2026-12-15
#>
param(
    [Parameter(Mandatory = $true)] [string] $Exe,
    [ValidateSet('onboarding', 'main')] [string] $Window = 'main',
    [string] $PolicyVersion = '',
    [switch] $HighContrast,
    [string] $Out = (Join-Path $env:TEMP 'nirapotta-a11y')
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing, System.Windows.Forms
Add-Type -ReferencedAssemblies System.Drawing @'
using System;
using System.Drawing;
using System.Runtime.InteropServices;
public static class NirapottaA11y {
    // Pixels exactly of one RGB colour.
    public static int Count(Bitmap bitmap, int rgb) {
        int n = 0;
        for (int y = 0; y < bitmap.Height; y++)
            for (int x = 0; x < bitmap.Width; x++)
                if ((bitmap.GetPixel(x, y).ToArgb() & 0xFFFFFF) == rgb) n++;
        return n;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct HIGHCONTRAST { public int cbSize; public int dwFlags; public IntPtr lpszDefaultScheme; }
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool SystemParametersInfo(int action, int param, ref HIGHCONTRAST value, int winIni);
    [DllImport("user32.dll")] public static extern int GetSysColor(int index);
    // SPI_SETHIGHCONTRAST, HCF_HIGHCONTRASTON, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE
    public static bool SetHighContrast(bool on, string scheme) {
        var hc = new HIGHCONTRAST();
        hc.cbSize = Marshal.SizeOf(typeof(HIGHCONTRAST));
        hc.dwFlags = on ? 1 : 0;
        hc.lpszDefaultScheme = scheme == null ? IntPtr.Zero : Marshal.StringToHGlobalUni(scheme);
        return SystemParametersInfo(0x0043, hc.cbSize, ref hc, 3);
    }
}
'@

New-Item -ItemType Directory -Force -Path $Out | Out-Null
$tag = $Window + $(if ($HighContrast) { '-highcontrast' } else { '' })
$failures = New-Object System.Collections.Generic.List[string]

# Onboarding or the main window: the app shows the main window once consent to the current policy is stored.
$settingsDir = Join-Path $env:LOCALAPPDATA 'Nirapotta'
New-Item -ItemType Directory -Force -Path $settingsDir | Out-Null
$settingsFile = Join-Path $settingsDir 'settings.json'
if ($Window -eq 'onboarding') {
    Remove-Item $settingsFile -ErrorAction SilentlyContinue
} else {
    if (-not $PolicyVersion) { throw '-PolicyVersion is needed for the main window' }
    $json = '{"language":"bn","simpleMode":false,"onboardingDone":true,"consent":{"granted":true,"policyVersion":"' + $PolicyVersion + '","at":"2026-01-01T00:00:00+00:00"}}'
    [System.IO.File]::WriteAllText($settingsFile, $json, (New-Object System.Text.UTF8Encoding $false))
}

if ($HighContrast) {
    $ok = [NirapottaA11y]::SetHighContrast($true, 'High Contrast Black')
    Start-Sleep -Seconds 3
    if (-not $ok -or -not [System.Windows.Forms.SystemInformation]::HighContrast) {
        # Some runner images cannot switch themes; say so in the run instead of passing quietly.
        Write-Host "::warning::Could not turn on a Windows contrast theme on this machine; contrast check skipped."
        return
    }
}

Get-Process Nirapotta -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Seconds 1
$process = Start-Process -FilePath $Exe -PassThru
try {
    $AE = [System.Windows.Automation.AutomationElement]
    $byProcess = New-Object System.Windows.Automation.PropertyCondition($AE::ProcessIdProperty, $process.Id)
    $win = $null
    for ($i = 0; $i -lt 60 -and -not $win; $i++) {
        Start-Sleep -Milliseconds 500
        $win = $AE::RootElement.FindFirst([System.Windows.Automation.TreeScope]::Children, $byProcess)
    }
    if (-not $win) { throw "No window from Nirapotta.exe (pid $($process.Id)) appeared in UI Automation within 30 seconds" }
    Start-Sleep -Seconds 3   # first layout, the score gauge and the service status

    # The control view is what Narrator walks.
    $elements = $win.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Automation]::ControlViewCondition)
    $headingProperty = [System.Windows.Automation.AutomationProperty]::LookupById(30173)
    $named = @('Button', 'CheckBox', 'RadioButton', 'Edit', 'Hyperlink', 'ComboBox', 'ListItem', 'MenuItem', 'Slider', 'TabItem')
    $rows = New-Object System.Collections.Generic.List[string]
    $walker = [System.Windows.Automation.TreeWalker]::ControlViewWalker
    $headings = 0
    foreach ($e in $elements) {
        $c = $e.Current
        $type = $c.ControlType.ProgrammaticName -replace '^ControlType\.', ''
        $level = $null
        if ($headingProperty) { $level = $e.GetCurrentPropertyValue($headingProperty) }
        $isHeading = $level -ne $null -and "$level" -notmatch '^(None|0|80050)$'
        if ($isHeading) { $headings++ }
        $rows.Add((@($type, $c.Name, $c.IsKeyboardFocusable, $c.IsOffscreen, $(if ($isHeading) { "heading $level" } else { '' })) -join "`t"))
        if ($c.IsOffscreen -or -not $c.IsEnabled) { continue }
        $parent = $walker.GetParent($e)
        $parentType = ''
        if ($parent) { $parentType = $parent.Current.ControlType.ProgrammaticName -replace '^ControlType\.', '' }
        # Inside a scrollbar (page areas, arrow buttons and their glyphs): not reachable by
        # keyboard, and Narrator scrolls the pane itself (scroll pattern), so no names needed.
        $inScrollBar = $false
        for ($a = $parent; $a -and -not $inScrollBar; $a = $walker.GetParent($a)) {
            if ($a.Current.ControlType -eq [System.Windows.Automation.ControlType]::ScrollBar) { $inScrollBar = $true }
        }
        if ($inScrollBar -and -not $c.IsKeyboardFocusable) { continue }
        $interactive = $c.IsKeyboardFocusable -or ($named -contains $type)
        if ($interactive -and [string]::IsNullOrWhiteSpace($c.Name)) {
            $failures.Add("no name: $type (AutomationId '$($c.AutomationId)', class $($c.ClassName))")
        }
        # A C# record's own text ("CheckView { Icon = ..."): a list item whose ToString nobody wrote.
        if ($c.Name -match '^\w+ \{ \w+ = ') {
            $failures.Add("name is program code: $type '$($c.Name.Substring(0, [Math]::Min(40, $c.Name.Length)))'")
        }
        # Only signs or punctuation, no letter or digit in any script.
        if (-not [string]::IsNullOrWhiteSpace($c.Name) -and $c.Name -notmatch '[\p{L}\p{N}]') {
            $codes = ($c.Name.ToCharArray() | ForEach-Object { 'U+{0:X4}' -f [int]$_ }) -join ' '
            $failures.Add("name is only a sign: $codes ($type, class $($c.ClassName), in $parentType '$($parent.Current.Name)' $($parent.Current.AutomationId))")
        }
    }
    if ($headings -eq 0) { $failures.Add('no headings') }
    [System.IO.File]::WriteAllLines((Join-Path $Out "$tag-elements.tsv"), $rows, (New-Object System.Text.UTF8Encoding $true))
    # Also in the log: control type, name (non-ASCII as code points), focusable, off screen, heading.
    foreach ($row in $rows) { Write-Host ("  " + [regex]::Replace($row, '[^\x20-\x7E\t]', { param($m) 'U+{0:X4}' -f [int][char]$m.Value })) }
    Write-Host "$tag`: $($elements.Count) elements in Narrator's view, $headings headings"

    # Screenshot of the window, and the colour check.
    $r = $win.Current.BoundingRectangle
    $bitmap = New-Object System.Drawing.Bitmap ([int]$r.Width), ([int]$r.Height)
    $g = [System.Drawing.Graphics]::FromImage($bitmap)
    $g.CopyFromScreen([int]$r.X, [int]$r.Y, 0, 0, $bitmap.Size)
    $g.Dispose()
    $bitmap.Save((Join-Path $Out "$tag.png"), [System.Drawing.Imaging.ImageFormat]::Png)
    $hot = [NirapottaA11y]::GetSysColor(26)   # COLOR_HOTLIGHT, 0x00BBGGRR
    $hotRgb = (($hot -band 0xFF) -shl 16) -bor ($hot -band 0xFF00) -bor (($hot -shr 16) -band 0xFF)
    $tealCount = [NirapottaA11y]::Count($bitmap, 0x0F766E)
    $hotCount = [NirapottaA11y]::Count($bitmap, $hotRgb)
    $bitmap.Dispose()
    Write-Host ("{0}: {1} pixels of the app's teal, {2} of the system hyperlink colour #{3:X6}" -f $tag, $tealCount, $hotCount, $hotRgb)
    if ($HighContrast) {
        if ($tealCount -gt 20) { $failures.Add("contrast theme on, but the app still draws its own teal ($tealCount pixels)") }
        if ($hotCount -lt 50) { $failures.Add("contrast theme on, but the shield is not in the theme's hyperlink colour ($hotCount pixels)") }
    } elseif ($tealCount -lt 50) {
        $failures.Add("control check: the app's teal should be on screen without a contrast theme ($tealCount pixels)")
    }
} finally {
    Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue
    if ($HighContrast) {
        [void][NirapottaA11y]::SetHighContrast($false, $null)
        Start-Sleep -Seconds 2
    }
}

foreach ($f in $failures) { Write-Host "::error::$tag`: $f" }
if ($failures.Count -gt 0) { throw "$tag`: $($failures.Count) accessibility problem(s)" }
Write-Host "$tag`: passed"
