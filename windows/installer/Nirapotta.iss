; Nirapotta for Windows: the setup program (Inno Setup 6 or 7).
;
; Built by windows/release/Build-Nirapotta.ps1 from a published folder (app\, service\):
;   ISCC /DAppVersion=0.1.0-beta.1 /DFileVersion=0.1.0 /DArch=x64 /DPayload=<folder> /DOutputDir=<folder> Nirapotta.iss
;
; It does what Install-Nirapotta.ps1 does, without PowerShell (a setup program that starts
; hidden PowerShell looks like malware to antivirus heuristics, and some PCs block scripts):
; copies the app and service to Program Files, registers the service (LocalSystem, automatic,
; restart on failure), Start menu entry, tray at sign-in, and an entry in Settings > Apps for
; uninstalling. Same folders and names as the script, so it also updates a script install.
; Part of Nirapotta, GPL-3.0.

#ifndef AppVersion
  #define AppVersion "0.0.0-dev"
#endif
#ifndef FileVersion
  #define FileVersion "0.0.0"
#endif
#ifndef Arch
  #define Arch "x64"
#endif
#ifndef Payload
  #define Payload "..\..\dist\Nirapotta"
#endif
#ifndef OutputDir
  #define OutputDir "..\..\dist-setup"
#endif
#if Arch == "arm64"
  #define Allowed "arm64"
#else
  ; Only real x64 Windows: an ARM PC should take the native ARM64 setup instead.
  #define Allowed "x64os"
#endif

[Setup]
; Never change AppId: Windows finds an existing installation by it.
AppId={{B42BEF13-DC36-4CB9-ACC2-A6392F0EEC9C}
AppName=Nirapotta
AppVersion={#AppVersion}
AppVerName=Nirapotta {#AppVersion}
AppPublisher=dipro20debnath
AppPublisherURL=https://github.com/dipro20debnath/Nirapotta
AppSupportURL=https://github.com/dipro20debnath/Nirapotta/issues
AppUpdatesURL=https://github.com/dipro20debnath/Nirapotta/releases
AppCopyright=Copyright (C) dipro20debnath. Licensed under GPL-3.0.
VersionInfoVersion={#FileVersion}
VersionInfoProductVersion={#FileVersion}
VersionInfoDescription=Nirapotta setup
; Always Program Files: only administrators can change files there, so a normal user cannot
; replace the service program that runs as LocalSystem (threat model T3).
DefaultDirName={autopf}\Nirapotta
DisableDirPage=yes
UsePreviousAppDir=no
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed={#Allowed}
ArchitecturesInstallIn64BitMode={#Allowed}
MinVersion=10.0
LicenseFile={#Payload}\LICENSE.txt
SetupIconFile=..\src\Nirapotta.App\Assets\Nirapotta.ico
; Drawn by tools/logo.py.
WizardImageFile=wizard-large.bmp
WizardSmallImageFile=wizard-small.bmp
UninstallDisplayIcon={app}\App\Nirapotta.exe
UninstallDisplayName=Nirapotta
OutputDir={#OutputDir}
OutputBaseFilename=Nirapotta-Setup-{#AppVersion}-{#Arch}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
SetupLogging=yes
; Setup stops the app and the service itself (PrepareToInstall), in every user's session.
CloseApplications=no
#ifdef Signed
; Build-Nirapotta.ps1 -SignThumbprint defines the "nirapotta" sign tool: the uninstaller and
; the setup program are signed with the same certificate as the programs.
SignTool=nirapotta
SignedUninstaller=yes
#endif
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
english.AskRemoveData=Also delete the events Nirapotta recorded on this computer, and any files it moved into quarantine with Administrator permission?%n%nরেকর্ড করা ঘটনাগুলো, আর Administrator অনুমতিতে কোয়ারেন্টাইনে রাখা ফাইলগুলোও মুছে ফেলবেন?%n%nChoose No to keep them in C:\ProgramData\Nirapotta (used again if you install Nirapotta later).%nনা দিলে সেগুলো থেকে যাবে, পরে আবার ইনস্টল করলে কাজে লাগবে।
english.ServiceFailed=Nirapotta was installed, but its background service did not start (step: %1, code %2).%n%nনিরাপত্তা ইনস্টল হয়েছে, কিন্তু পেছনের সার্ভিস চালু হয়নি।%n%nRestart the computer, then open Nirapotta. If it still says the service is not running, please report it with the setup log from %3.
english.OpenNow=Open Nirapotta (নিরাপত্তা খুলুন)

[Files]
Source: "{#Payload}\app\*"; DestDir: "{app}\App"; Flags: ignoreversion recursesubdirs
Source: "{#Payload}\service\*"; DestDir: "{app}\Service"; Flags: ignoreversion recursesubdirs
Source: "{#Payload}\Test-Nirapotta.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#Payload}\LICENSE.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{commonprograms}\Nirapotta"; Filename: "{app}\App\Nirapotta.exe"; WorkingDir: "{app}\App"; Comment: "Nirapotta security"

[Registry]
; Tray icon for every user at sign-in; it shows new high-risk alerts as notifications.
Root: HKLM; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "Nirapotta"; ValueData: """{app}\App\Nirapotta.exe"" --tray"; Flags: uninsdeletevalue
; The service creates this event source for its checkpoints; removed on uninstall, never created here.
; Since day 26 it lives in its own write-restricted "Nirapotta" log; the log itself stays (its
; checkpoints and reset mark are what a reinstall compares with). The Application one is from older installs.
Root: HKLM; Subkey: "SYSTEM\CurrentControlSet\Services\EventLog\Nirapotta\Nirapotta"; Flags: dontcreatekey uninsdeletekey
Root: HKLM; Subkey: "SYSTEM\CurrentControlSet\Services\EventLog\Application\Nirapotta"; Flags: dontcreatekey uninsdeletekey

[Run]
; As the signed-in user, not as administrator (decision: the app never runs elevated).
Filename: "{app}\App\Nirapotta.exe"; Description: "{cm:OpenNow}"; Flags: postinstall nowait skipifsilent runasoriginaluser

[InstallDelete]
; Left by an earlier script install (Install-Nirapotta.ps1); setup's own uninstaller replaces it.
Type: files; Name: "{app}\Uninstall-Nirapotta.ps1"

[UninstallDelete]
; After an update of a script install, App and Service were made by the script, not by setup,
; and setup removes only folders it made. Found by CI: two empty folders stayed behind.
Type: dirifempty; Name: "{app}\App"
Type: dirifempty; Name: "{app}\Service"
Type: dirifempty; Name: "{app}"

[Code]
const
  ServiceName = 'NirapottaService';
  ServiceDisplayName = 'Nirapotta Security Monitor';
  ServiceDescription = 'Watches Windows security settings and the security event log for Nirapotta. Everything stays on this computer.';

var
  FailedStep: String;
  FailedCode: Integer;
  RemoveData: Boolean;

{ Runs a program from System32 without a window and returns its exit code (-1 if it did not start). }
function RunSystem(const Exe, Params: String): Integer;
var
  Code: Integer;
begin
  if not Exec(ExpandConstant('{sys}\') + Exe, Params, '', SW_HIDE, ewWaitUntilTerminated, Code) then
    Code := -1;
  Log(Exe + ' ' + Params + ' -> ' + IntToStr(Code));
  Result := Code;
end;

{ Remembers the first step that failed, for the message and the exit code. }
procedure Check(const Step: String; Code: Integer);
begin
  if (Code <> 0) and (FailedStep = '') then
  begin
    FailedStep := Step;
    FailedCode := Code;
  end;
end;

{ A custom message with line breaks, whether or not the compiler already turned %n into them. }
function MessageText(const Name: String): String;
begin
  Result := CustomMessage(Name);
  StringChangeEx(Result, '%n', #13#10, True);
end;

function HasParam(const Name: String): Boolean;
var
  I: Integer;
begin
  Result := False;
  for I := 1 to ParamCount do
    if CompareText(ParamStr(I), Name) = 0 then
      Result := True;
end;

{ The tray app runs in every signed-in user's session, and the service holds its own files. }
procedure StopNirapotta;
begin
  RunSystem('taskkill.exe', '/F /IM Nirapotta.exe');
  RunSystem('net.exe', 'stop ' + ServiceName);
  { Gone as a service, but the process can take a moment to exit. }
  RunSystem('taskkill.exe', '/F /IM Nirapotta.Service.exe');
  Sleep(1000);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  StopNirapotta;
  Result := '';
end;

procedure RegisterService;
var
  Bin: String;
begin
  { sc.exe wants the quoted path quoted once more: binPath= "\"C:\Program Files\...\x.exe\"" }
  Bin := '"\"' + ExpandConstant('{app}\Service\Nirapotta.Service.exe') + '\""';
  if RunSystem('sc.exe', 'query ' + ServiceName) = 0 then
    Check('sc config', RunSystem('sc.exe', 'config ' + ServiceName + ' binPath= ' + Bin + ' start= auto obj= LocalSystem'))
  else
    Check('sc create', RunSystem('sc.exe', 'create ' + ServiceName + ' binPath= ' + Bin + ' start= auto obj= LocalSystem DisplayName= "' + ServiceDisplayName + '"'));
  RunSystem('sc.exe', 'description ' + ServiceName + ' "' + ServiceDescription + '"');
  { Restart after 10 seconds, then after 1 minute (twice); reset the count after a day. }
  Check('sc failure', RunSystem('sc.exe', 'failure ' + ServiceName + ' reset= 86400 actions= restart/10000/restart/60000/restart/60000'));
  { Also when the service stops itself with an error code, not only when it crashes. }
  Check('sc failureflag', RunSystem('sc.exe', 'failureflag ' + ServiceName + ' 1'));
  { net start waits until the service reports that it is running. }
  if FailedStep = '' then
    Check('net start', RunSystem('net.exe', 'start ' + ServiceName));
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep <> ssPostInstall then
    Exit;
  RegisterService;
  if FailedStep <> '' then
    SuppressibleMsgBox(FmtMessage(MessageText('ServiceFailed'), [FailedStep, IntToStr(FailedCode), ExpandConstant('{log}')]), mbError, MB_OK, IDOK);
end;

{ Lets scripts and CI see that the service did not start. }
function GetCustomSetupExitCode: Integer;
begin
  if FailedStep <> '' then
    Result := 10
  else
    Result := 0;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Code: Integer;
begin
  if CurUninstallStep = usUninstall then
  begin
    { Silent uninstall keeps the data unless /REMOVEDATA is given, like the script's -RemoveData. }
    RemoveData := HasParam('/REMOVEDATA');
    if not UninstallSilent then
      RemoveData := MsgBox(MessageText('AskRemoveData'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES;
    StopNirapotta;
    RunSystem('sc.exe', 'delete ' + ServiceName);
    { Before the event source is removed: a later reinstall's fresh log is then not tampering. }
    if RemoveData then
      Exec(ExpandConstant('{app}\Service\Nirapotta.Service.exe'), '--reset-mark', '', SW_HIDE, ewWaitUntilTerminated, Code);
  end
  else if (CurUninstallStep = usPostUninstall) and RemoveData then
    DelTree(ExpandConstant('{commonappdata}\Nirapotta'), True, True, True);
end;
