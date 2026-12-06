; Inno Setup 6/7 (https://jrsoftware.org/isinfo.php)
[Setup]
AppId={{B7C2E0A4-5D1F-4E8B-9A36-2F4C7D8E1A90}
AppName=SoundReplay
AppVersion=1.1.0
AppPublisher=SoundReplay
DefaultDirName={autopf}\SoundReplay
DefaultGroupName=SoundReplay
DisableProgramGroupPage=yes
OutputDir=installer_output
OutputBaseFilename=SoundReplay-Setup
Compression=lzma2
SolidCompression=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
UninstallDisplayIcon={app}\SoundReplay.exe
SetupIconFile=app.ico
AppMutex=SoundReplay_SingleInstance
; Язык установщика: всегда спрашивать, по умолчанию выбран первый в списке (English)
ShowLanguageDialog=yes
LanguageDetectionMethod=none

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"

[CustomMessages]
english.AutoStart=Start SoundReplay when Windows starts
russian.AutoStart=Запускать при входе в Windows
english.AppLangTitle=Application language
russian.AppLangTitle=Язык приложения
english.AppLangSub=Choose the language of the SoundReplay interface.
russian.AppLangSub=Выберите язык интерфейса SoundReplay.
english.AppLangDesc=Language of the tray menu and messages:
russian.AppLangDesc=Язык меню в трее и сообщений программы:

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "autostart"; Description: "{cm:AutoStart}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "publish\SoundReplay.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\SoundReplay"; Filename: "{app}\SoundReplay.exe"
Name: "{autodesktop}\SoundReplay"; Filename: "{app}\SoundReplay.exe"; Tasks: desktopicon

[Registry]
; язык приложения (en / ru), выбранный на странице установщика
Root: HKCU; Subkey: "Software\SoundReplay"; ValueType: string; ValueName: "Language"; ValueData: "{code:GetAppLang}"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "SoundReplay"; ValueData: """{app}\SoundReplay.exe"""; Tasks: autostart; Flags: uninsdeletevalue

[Run]
Filename: "{app}\SoundReplay.exe"; Description: "{cm:LaunchProgram,SoundReplay}"; Flags: nowait postinstall skipifsilent

[Code]
var
  AppLangPage: TInputOptionWizardPage;

procedure InitializeWizard;
begin
  AppLangPage := CreateInputOptionPage(wpSelectTasks,
    CustomMessage('AppLangTitle'), CustomMessage('AppLangSub'), CustomMessage('AppLangDesc'),
    True, False);
  AppLangPage.Add('English');
  AppLangPage.Add('Русский');
  { по умолчанию язык приложения = язык, выбранный для установщика }
  if ActiveLanguage = 'russian' then
    AppLangPage.SelectedValueIndex := 1
  else
    AppLangPage.SelectedValueIndex := 0;
end;

function GetAppLang(Param: String): String;
begin
  if AppLangPage.SelectedValueIndex = 1 then
    Result := 'ru'
  else
    Result := 'en';
end;
