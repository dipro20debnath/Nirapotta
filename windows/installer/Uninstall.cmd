@echo off
rem Double-click to remove Nirapotta. Windows asks for administrator permission.
powershell.exe -NoProfile -ExecutionPolicy Bypass -Command "Start-Process powershell.exe -Verb RunAs -Wait -ArgumentList '-NoProfile','-ExecutionPolicy','Bypass','-NoExit','-File','\"%~dp0Uninstall-Nirapotta.ps1\"'"
