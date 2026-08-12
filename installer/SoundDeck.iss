#define MyAppName "SoundDeck"
#define MyAppVersion "1.3.0"
#define MyAppPublisher "SoundDeck"
#define MyAppExeName "SoundDeck.exe"

[Setup]
AppId={{A8D15969-7CD0-4FC6-9826-B31591C1BB63}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
OutputDir=output
OutputBaseFilename=SoundDeck-Setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=admin
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
UninstallDisplayIcon={app}\{#MyAppExeName}
SetupIconFile=..\src\SoundDeck\Assets\Brand\SoundDeck.ico
InfoBeforeFile=VB-CABLE-NOTICE-ru.txt

[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"

[Tasks]
Name: "vbcable"; Description: "Установить виртуальный микрофон VB-CABLE (рекомендуется)"; GroupDescription: "Передача звука друзьям:"; Flags: checkedonce
Name: "desktopicon"; Description: "Создать ярлык на рабочем столе"; GroupDescription: "Дополнительные значки:"

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "third-party\VBCABLE\*"; DestDir: "{tmp}\SoundDeck-VBCABLE"; Flags: ignoreversion recursesubdirs createallsubdirs deleteafterinstall; Tasks: vbcable

[Dirs]
Name: "{userdocs}\SoundDeck\Звуки"

[Icons]
Name: "{group}\SoundDeck"; Filename: "{app}\{#MyAppExeName}"
Name: "{group}\Папка звуков"; Filename: "{sys}\explorer.exe"; Parameters: """{userdocs}\SoundDeck\Звуки"""
Name: "{autodesktop}\SoundDeck"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{tmp}\SoundDeck-VBCABLE\VBCABLE_Setup_x64.exe"; Parameters: "-i -h"; StatusMsg: "Устанавливается подписанный виртуальный микрофон VB-CABLE…"; Flags: waituntilterminated; Tasks: vbcable
Filename: "{app}\{#MyAppExeName}"; Description: "Запустить SoundDeck"; Flags: nowait postinstall skipifsilent; Check: not WizardIsTaskSelected('vbcable')

[Registry]
Root: HKLM; Subkey: "Software\Microsoft\Windows\CurrentVersion\RunOnce"; ValueType: string; ValueName: "SoundDeckFirstRun"; ValueData: """{app}\{#MyAppExeName}"""; Flags: uninsdeletevalue; Tasks: vbcable

[Code]
function NeedRestart(): Boolean;
begin
  Result := WizardIsTaskSelected('vbcable');
end;
