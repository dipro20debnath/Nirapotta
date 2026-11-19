Nirapotta for Windows (test build)
==================================

Prefer a normal installer? Nirapotta-Setup-<version>-x64.exe (or -arm64.exe) from the
same release does the same, adds Nirapotta to Settings > Apps and updates this one.

Install
  1. Unzip this folder anywhere (for example Downloads\Nirapotta).
  2. Double-click Install.cmd and choose "Yes" when Windows asks for permission.
  3. Open "Nirapotta" from the Start menu.

Check that it works
  Open PowerShell and run:
    powershell -ExecutionPolicy Bypass -File "C:\Program Files\Nirapotta\Test-Nirapotta.ps1"

Remove
  Double-click Uninstall.cmd. Recorded events stay in C:\ProgramData\Nirapotta
  unless you run Uninstall-Nirapotta.ps1 -RemoveData.

This is an unsigned test build, so Windows SmartScreen may show
"Windows protected your PC". Click "More info", then "Run anyway".

Licence: GNU GPL v3.0. Source: https://github.com/dipro20debnath/Nirapotta
