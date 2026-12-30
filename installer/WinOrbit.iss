; WinOrbit installer (Inno Setup 6). Per-user install: no administrator rights required.
; Build: tools\build-release.ps1  (publishes the app, then compiles this script)

#define AppName "WinOrbit"
#ifndef AppVersion
  #define AppVersion "3.1.0"
#endif
#define AppExe "WinOrbit.exe"
#ifndef PublishDir
  #define PublishDir "..\artifacts\publish\fdd"
#endif

[Setup]
AppId={{7E1C2A9B-5D4F-4C3B-9A61-2F0E8B6D4C10}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=mssatalite
AppPublisherURL=https://github.com/Mahadi-Siraj
AppSupportURL=https://github.com/Mahadi-Siraj/WinOrbit/issues
AppComments=Dynamic Island, widgets and liquid-glass desktop for Windows. Free, open source, no telemetry.
; Same AppId as the earlier "Glasswave" builds, so this upgrades them in place.
DefaultDirName={localappdata}\Programs\{#AppName}
UsePreviousAppDir=no
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
DisableDirPage=auto
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
OutputDir=..\artifacts\installer
OutputBaseFilename=WinOrbit-Setup-{#AppVersion}
SetupIconFile=..\src\WinOrbit\Assets\winorbit.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=no
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a &desktop shortcut"; GroupDescription: "Shortcuts:"; Flags: unchecked
Name: "startup"; Description: "Start WinOrbit when I sign in"; GroupDescription: "Start-up:"

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[InstallDelete]
; Remove the program files and shortcuts of the app's previous name (settings are moved by the app itself).
Type: filesandordirs; Name: "{localappdata}\Programs\Glasswave"
Type: files; Name: "{autoprograms}\Glasswave.lnk"
Type: files; Name: "{autodesktop}\Glasswave.lnk"

[UninstallDelete]
; The file shelf's optional "Send to › WinOrbit shelf" shortcut (Dynamic Island › File shelf), if it was turned on.
Type: files; Name: "{usersendto}\WinOrbit shelf.lnk"

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Registry]
; Same value WinOrbit's own "Start with Windows" switch reads and writes.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "WinOrbit"; ValueData: """{app}\{#AppExe}"" --startup"; Tasks: startup; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueName: "WinOrbit"; Flags: uninsdeletevalue dontcreatekey
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueName: "Glasswave"; Flags: deletevalue dontcreatekey

[Run]
Filename: "{app}\{#AppExe}"; Description: "Launch WinOrbit"; Flags: nowait postinstall skipifsilent

[Code]
const
  DotNetHelp = 'https://dotnet.microsoft.com/download/dotnet/10.0';

function HasDesktopRuntime(const DotnetRoot: String): Boolean;
var
  FindRec: TFindRec;
begin
  Result := FindFirst(DotnetRoot + '\shared\Microsoft.WindowsDesktop.App\10.*', FindRec);
  if Result then FindClose(FindRec);
end;

// The x64 runtime lives in Program Files\dotnet on x64 PCs and in Program Files\dotnet\x64 on Arm64 PCs.
function DesktopRuntimeInstalled(): Boolean;
begin
  Result := HasDesktopRuntime(ExpandConstant('{commonpf64}\dotnet')) or
            HasDesktopRuntime(ExpandConstant('{commonpf64}\dotnet\x64'));
end;

function InitializeSetup(): Boolean;
var
  ErrorCode: Integer;
begin
  Result := True;
  if not DesktopRuntimeInstalled() then
  begin
    if SuppressibleMsgBox('WinOrbit needs the Microsoft .NET 10 Desktop Runtime (x64), which was not found.' + #13#10#13#10 +
              'Open Microsoft''s official download page now? Install the ".NET Desktop Runtime 10" for x64, then run this setup again.' + #13#10#13#10 +
              'Tip: the portable WinOrbit package includes everything and needs no runtime.',
              mbConfirmation, MB_YESNO, IDNO) = IDYES then
      ShellExec('open', DotNetHelp, '', '', SW_SHOWNORMAL, ewNoWait, ErrorCode);
    Result := False;
  end;
end;

// Asks the running copy to close and waits until it has: --quit itself comes back at once, while the other copy may
// still be finishing a recording or saving. A half-removed program can't start (Windows would show an error and setup
// would wait for it), so it isn't asked.
procedure CloseRunningCopy();
var
  ResultCode, Waited: Integer;
begin
  if FileExists(ExpandConstant('{app}\WinOrbit.exe')) and FileExists(ExpandConstant('{app}\WinOrbit.dll')) and
     FileExists(ExpandConstant('{app}\WinOrbit.runtimeconfig.json')) then
    Exec(ExpandConstant('{app}\WinOrbit.exe'), '--quit', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Waited := 0;
  while CheckForMutexes('WinOrbit.SingleInstance.v1') and (Waited < 40000) do
  begin
    Sleep(250);
    Waited := Waited + 250;
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  ResultCode: Integer;
begin
  // Close a running copy before files are replaced (upgrade in place keeps all settings).
  if CurStep = ssInstall then
  begin
    CloseRunningCopy();
    // The same app under its previous name.
    if FileExists(ExpandConstant('{localappdata}\Programs\Glasswave\Glasswave.exe')) then
      Exec(ExpandConstant('{localappdata}\Programs\Glasswave\Glasswave.exe'), '--quit', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  end;
end;

var
  KeepRecoveryData: Boolean;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  DataDir: String;
  ResultCode: Integer;
begin
  if CurUninstallStep = usUninstall then
  begin
    // First, or its files stay behind and it keeps running.
    CloseRunningCopy();
    DataDir := ExpandConstant('{userappdata}\WinOrbit');
    if FileExists(DataDir + '\backups\windows-settings-backup.json') then
      if SuppressibleMsgBox('WinOrbit changed some Windows appearance settings (for example accent colour or taskbar options).' + #13#10#13#10 +
                'Restore them to how they were before WinOrbit?', mbConfirmation, MB_YESNO, IDNO) = IDYES then
      begin
        // Not started, or a non-zero exit code: some original values are still only in the backup, so it has to stay.
        KeepRecoveryData := not Exec(ExpandConstant('{app}\WinOrbit.exe'), '--revert-tweaks', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
        if not KeepRecoveryData then KeepRecoveryData := ResultCode <> 0;
        if KeepRecoveryData then
          SuppressibleMsgBox('Not every Windows setting could be restored. Your WinOrbit data, with the original values, is kept.' + #13#10#13#10 +
                    'To try again, reinstall WinOrbit and use Windows Tweaks > Revert all.', mbError, MB_OK, IDOK);
      end;
  end;
  if CurUninstallStep = usPostUninstall then
  begin
    DataDir := ExpandConstant('{userappdata}\WinOrbit');
    if (not KeepRecoveryData) and DirExists(DataDir) then
      if SuppressibleMsgBox('Also delete your WinOrbit settings, themes, profiles, notes and tasks?' + #13#10#13#10 +
                'Choose No to keep them for a future reinstall. Rainmeter and its skins are never touched.',
                mbConfirmation, MB_YESNO or MB_DEFBUTTON2, IDNO) = IDYES then
        DelTree(DataDir, True, True, True);
  end;
end;
