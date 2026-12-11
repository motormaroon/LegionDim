; The version comes from the built EXE (LegionDim.Version in src\Program.cs).
#define AppVersion GetStringFileInfo(SourcePath + "..\LegionDim.exe", "ProductVersion")
#if AppVersion == ""
  #error Build LegionDim.exe first with build.ps1.
#endif
#ifdef InstallerTest
  #define ProductId "LegionDim-Installer-Validation"
  #define ProductName "LegionDim Installer Validation"
  #ifdef CloseTest
    ; Watches the app's real instance lock, to test closing a running copy (see test-installer.ps1).
    #define AppLock "Local\LegionDim-048D-C197"
    #define OutputName "LegionDim-Setup-CloseTest"
  #else
    ; A lock nothing holds: this build never closes a running LegionDim.
    #define AppLock "Local\LegionDim-Installer-Validation"
    #define OutputName "LegionDim-Setup-Test"
  #endif
#else
  #define ProductId "LegionDim-4B0CBC97-3013-41DA-8D67-18FD2EC5EC24"
  #define ProductName "LegionDim"
  #define AppLock "Local\LegionDim-048D-C197"
  #define OutputName "LegionDim-Setup-" + AppVersion
#endif

[Setup]
AppId={#ProductId}
AppName={#ProductName}
AppVersion={#AppVersion}
AppPublisher=LegionDim
; No AppMutex: instead of refusing while LegionDim runs, setup and uninstall ask it to exit
; (LegionDim.exe --exit, the same as its menu's Exit) and refuse only if it is still running.
DefaultDirName={localappdata}\Programs\LegionDim
DefaultGroupName={#ProductName}
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.22000
DisableProgramGroupPage=yes
DisableWelcomePage=no
WizardStyle=modern
SetupIconFile=..\LegionDim.ico
UninstallDisplayIcon={app}\LegionDim.exe
OutputDir=..\dist
OutputBaseFilename={#OutputName}
Compression=lzma2
SolidCompression=yes
CloseApplications=no
RestartApplications=no
UninstallDisplayName={#ProductName}
SetupLogging=yes

[Tasks]
Name: "autostart"; Description: "Start LegionDim when I sign in to Windows"; Flags: unchecked
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: unchecked

[Files]
Source: "..\LegionDim.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#ProductName}\LegionDim"; Filename: "{app}\LegionDim.exe"; WorkingDir: "{app}"
Name: "{autoprograms}\{#ProductName}\Uninstall LegionDim"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#ProductName}"; Filename: "{app}\LegionDim.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\LegionDim.exe"; Description: "Launch LegionDim"; Flags: nowait postinstall skipifsilent

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
  StillRunning = 'LegionDim is still running. Choose Exit (restore normal Fn steps) from its tray menu, then try again.';

var
  WasRunning: Boolean;

function IsRunning: Boolean;
begin
  Result := CheckForMutexes('{#AppLock}');
end;

// Asks the running copy to exit exactly as its menu's Exit does, and waits until it has gone.
// A copy older than --exit ignores the request and stays running: the caller then refuses.
function CloseRunningCopy(const Exe: String): Boolean;
var
  Code: Integer;
begin
  if IsRunning and FileExists(Exe) then
    Exec(Exe, '--exit', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Result := not IsRunning;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  WasRunning := IsRunning;
  if WasRunning then begin
    // Use the new exe: it knows --exit even when the installed one is older.
    ExtractTemporaryFile('LegionDim.exe');
    if not CloseRunningCopy(ExpandConstant('{tmp}\LegionDim.exe')) then
      Result := StillRunning;
  end;
end;

function InitializeUninstall: Boolean;
begin
  Result := CloseRunningCopy(ExpandConstant('{app}\LegionDim.exe'));
  if not Result then
    SuppressibleMsgBox(StillRunning, mbError, MB_OK, IDOK);
end;

function TasksSpecified: Boolean;
var
  I: Integer;
  Argument: String;
begin
  Result := False;
  for I := 1 to ParamCount do begin
    Argument := Uppercase(ParamStr(I));
    if (Pos('/TASKS=', Argument) = 1) or (Pos('/MERGETASKS=', Argument) = 1) then
      Result := True;
  end;
end;

procedure InitializeWizard;
var
  Command: String;
begin
  if not TasksSpecified then begin
    if RegQueryStringValue(HKCU, RunKey, 'LegionDim', Command) and (Trim(Command) <> '') then
      WizardSelectTasks('autostart');
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Code: Integer;
begin
  if CurStep = ssPostInstall then begin
    if WizardIsTaskSelected('autostart') then begin
      if not RegWriteStringValue(HKCU, RunKey, 'LegionDim', '"' + ExpandConstant('{app}\LegionDim.exe') + '"') then
        RaiseException('Could not save the Start with Windows setting.');
    end else
      RegDeleteValue(HKCU, RunKey, 'LegionDim');
    // A silent update closed a running copy: start the new one in its place. (Interactive
    // setup offers "Launch LegionDim" on its last page instead.)
    if WasRunning and WizardSilent then
      Exec(ExpandConstant('{app}\LegionDim.exe'), '', '', SW_SHOWNORMAL, ewNoWait, Code);
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Command: String;
begin
  if CurUninstallStep = usUninstall then begin
    if RegQueryStringValue(HKCU, RunKey, 'LegionDim', Command) then begin
      if CompareText(Trim(Command), '"' + ExpandConstant('{app}\LegionDim.exe') + '"') = 0 then
        RegDeleteValue(HKCU, RunKey, 'LegionDim');
    end;
  end;
end;
