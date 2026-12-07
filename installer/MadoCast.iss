; MadoCast のインストーラー（内部設計 10 章）。Inno Setup 6 でビルドする。
;   ISCC /DAppVersion=1.0.0 /DSourceDir=..\dist\MadoCast installer\MadoCast.iss
; SourceDir は build.yml が作る dist\MadoCast（MadoCast.exe と engine\）。
; 管理者権限で動くのはインストーラーだけ。MadoCast.exe 自身は管理者権限を求めない。

#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\dist\MadoCast"
#endif

#define AppName "MadoCast"
#define RuleName "MadoCast"
#define Ports "38700-38702"

[Setup]
; 固定の GUID（上書きインストールで同じアプリと認識させる、N-12）。変えないこと
AppId={{36E52545-5350-4BB0-8B7A-217C86850D38}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=Mr.BBD
AppPublisherURL=https://github.com/BBDriver/MadoCast
AppSupportURL=https://github.com/BBDriver/MadoCast/issues
AppCopyright=Copyright (C) 2026 Mr.BBD. GPL-3.0.
VersionInfoVersion={#AppVersion}

PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.22000
DefaultDirName={autopf}\{#AppName}
DisableProgramGroupPage=yes
; ページはようこそ・ライセンス・インストール先・完了の 4 つ（準備完了のページは出さない）
DisableWelcomePage=no
DisableDirPage=auto
DisableReadyPage=yes
LicenseFile=..\LICENSE
CloseApplications=yes
RestartApplications=no
; アンインストールで利用者の AppData を消すため（内部設計 10 章「アンインストール」）
UsedUserAreasWarning=no

WizardStyle=modern
WizardImageFile=..\assets\installer\wizard-100.bmp,..\assets\installer\wizard-200.bmp
WizardSmallImageFile=..\assets\installer\wizard-small-100.bmp,..\assets\installer\wizard-small-200.bmp
SetupIconFile=..\assets\MadoCast.ico
UninstallDisplayIcon={app}\MadoCast.exe
UninstallDisplayName={#AppName}

OutputDir=..\dist
OutputBaseFilename=MadoCast-Setup-{#AppVersion}
Compression=lzma2/ultra64
SolidCompression=yes

[Languages]
Name: "japanese"; MessagesFile: "compiler:Languages\Japanese.isl"

[Messages]
; 外部設計 5 章 S-05 の文言
WelcomeLabel2=MadoCast は iPhone の画面をこのパソコンに映すアプリです。%n%n続けるには「次へ」を押してください。
FinishedLabel=MadoCast のインストールが完了しました。%n%n初めて起動すると Windows からネットワークの確認が出たら、「プライベート」を許可してください。

[InstallDelete]
; 上書きインストールで、前の版にだけあった engine のファイルを残さない
Type: filesandordirs; Name: "{app}\engine"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\MadoCast.exe"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\MadoCast.exe"; Check: WantsDesktopIcon

[Run]
; ファイアウォール: 同じ名前の規則を一度消してから TCP と UDP の 2 本を登録する（上書きインストールでも同じ形になる）
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""{#RuleName}"""; Flags: runhidden; StatusMsg: "ファイアウォールの規則を登録しています…"
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall add rule name=""{#RuleName}"" dir=in action=allow program=""{app}\engine\bin\uxplay.exe"" protocol=TCP localport={#Ports} profile=private enable=yes"; Flags: runhidden; StatusMsg: "ファイアウォールの規則を登録しています…"
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall add rule name=""{#RuleName}"" dir=in action=allow program=""{app}\engine\bin\uxplay.exe"" protocol=UDP localport={#Ports},5353 profile=private enable=yes"; Flags: runhidden; StatusMsg: "ファイアウォールの規則を登録しています…"
; 完了画面の「MadoCast を起動する」（初期値オン）。管理者のまま起動しないよう、インストーラーを起動した利用者の権限で動かす
Filename: "{app}\MadoCast.exe"; Description: "MadoCast を起動する"; Flags: nowait postinstall skipifsilent runasoriginaluser

[UninstallRun]
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""{#RuleName}"""; Flags: runhidden; RunOnceId: "DeleteFirewallRule"

[UninstallDelete]
; 設定とログ。録画フォルダ（利用者のデータ）は残す
Type: filesandordirs; Name: "{userappdata}\MadoCast"
Type: filesandordirs; Name: "{localappdata}\MadoCast"
Type: filesandordirs; Name: "{app}"

[Code]
var
  DesktopCheck: TNewCheckBox;

{ 「デスクトップにアイコンを作る」はインストール先のページに置く（追加タスクのページを増やさないため） }
procedure InitializeWizard;
begin
  DesktopCheck := TNewCheckBox.Create(WizardForm);
  DesktopCheck.Parent := WizardForm.SelectDirPage;
  DesktopCheck.Caption := 'デスクトップにアイコンを作る';
  DesktopCheck.Checked := True;
  DesktopCheck.Left := WizardForm.DirEdit.Left;
  DesktopCheck.Top := WizardForm.DirEdit.Top + WizardForm.DirEdit.Height + ScaleY(16);
  DesktopCheck.Width := WizardForm.SelectDirPage.Width - DesktopCheck.Left;
  DesktopCheck.Height := ScaleY(20);
end;

function WantsDesktopIcon: Boolean;
begin
  Result := DesktopCheck.Checked;
end;
