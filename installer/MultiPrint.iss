; Instalador do MultiPrint (Inno Setup 6.3 ou mais novo).
;
; Compilar:  ISCC.exe /DAppVersion=1.2.1 installer\MultiPrint.iss
; Os arquivos vêm de src\MultiPrint\bin\Release (dotnet build -c Release) ou da pasta passada em /DSourceDir=...
;
; - Instala sem pedir senha de administrador (só para o usuário atual) ou, se escolhido, para todos os usuários.
; - Windows 7 SP1, 8.1, 10 e 11 (x86, x64 e ARM64): o mesmo MultiPrint.exe roda em todos (em 64 bits onde o Windows é de 64 bits).
;   O MultiPrint.Menu.exe (o mesmo programa, em 32 bits) só atende o menu do botão direito e passa os arquivos ao MultiPrint.exe.
; - Adiciona "Imprimir com MultiPrint" ao menu do botão direito dos PDFs, imagens e documentos (e, opcionalmente, das pastas e do "Enviar para").
;   No Windows 11 o item pode ir também para o primeiro menu, antes de "Mostrar mais opções" (pasta menu-windows-11):
;   é uma opção do MultiPrint, que pede a permissão de administrador; o instalador não faz isso (veja
;   src\MultiPrint\Shell\Windows11Menu.cs).

#ifndef AppVersion
  #define AppVersion "1.2.1"
#endif
#ifndef SourceDir
  #define SourceDir "..\src\MultiPrint\bin\Release"
#endif

[Setup]
AppId={{98547E20-F3E8-4EA9-B447-AEFFBCE7A8AD}
AppName=MultiPrint
AppVersion={#AppVersion}
AppVerName=MultiPrint {#AppVersion}
AppPublisher=MultiPrint
AppComments=Impressão de vários arquivos de uma só vez
VersionInfoVersion={#AppVersion}
VersionInfoDescription=Instalador do MultiPrint
DefaultDirName={autopf}\MultiPrint
DefaultGroupName=MultiPrint
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=6.1sp1
OutputDir=..\dist
OutputBaseFilename=MultiPrint-{#AppVersion}-instalador
SetupIconFile=..\src\MultiPrint\Resources\MultiPrint.ico
UninstallDisplayIcon={app}\MultiPrint.exe
UninstallDisplayName=MultiPrint
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no
ShowLanguageDialog=no

[Languages]
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Tasks]
Name: "foldermenu"; Description: "Adicionar ""Imprimir arquivos com MultiPrint"" ao menu das pastas"; GroupDescription: "Menu do botão direito:"
Name: "sendto"; Description: "Adicionar o MultiPrint ao menu ""Enviar para"""; GroupDescription: "Menu do botão direito:"
Name: "desktopicon"; Description: "Criar um atalho na Área de Trabalho"; GroupDescription: "Atalhos:"

[Files]
Source: "{#SourceDir}\MultiPrint.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\MultiPrint.exe.config"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\MultiPrint.Menu.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\MultiPrint.Menu.exe.config"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\x86\pdfium.dll"; DestDir: "{app}\x86"; Flags: ignoreversion
Source: "{#SourceDir}\x64\pdfium.dll"; DestDir: "{app}\x64"; Flags: ignoreversion
Source: "{#SourceDir}\arm64\pdfium.dll"; DestDir: "{app}\arm64"; Flags: ignoreversion
Source: "{#SourceDir}\menu-windows-11\*"; DestDir: "{app}\menu-windows-11"; Flags: ignoreversion recursesubdirs createallsubdirs skipifsourcedoesntexist
Source: "{#SourceDir}\THIRD-PARTY-NOTICES.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\docs\LEIA-ME.txt"; DestDir: "{app}"; Flags: ignoreversion isreadme

[Icons]
Name: "{autoprograms}\MultiPrint"; Filename: "{app}\MultiPrint.exe"; Comment: "Imprimir vários arquivos de uma só vez"
Name: "{autodesktop}\MultiPrint"; Filename: "{app}\MultiPrint.exe"; Comment: "Imprimir vários arquivos de uma só vez"; Tasks: desktopicon

[Run]
Filename: "{app}\MultiPrint.exe"; Parameters: "--register --silent {code:RegisterOptions}"; StatusMsg: "Adicionando o MultiPrint ao menu do botão direito..."; Flags: runhidden waituntilterminated
Filename: "{app}\MultiPrint.exe"; Description: "Abrir o MultiPrint agora"; Flags: nowait postinstall skipifsilent runasoriginaluser

[UninstallRun]
Filename: "{app}\MultiPrint.exe"; Parameters: "--unregister --silent {code:ScopeOption}"; Flags: runhidden waituntilterminated; RunOnceId: "RemoveShellMenu"

[Code]
function ScopeOption(Param: String): String;
begin
  if IsAdminInstallMode then
    Result := '--all-users'
  else
    Result := '';
end;

function RegisterOptions(Param: String): String;
begin
  Result := ScopeOption('');
  if not WizardIsTaskSelected('foldermenu') then
    Result := Result + ' --no-folders';
  if not WizardIsTaskSelected('sendto') then
    Result := Result + ' --no-sendto';
end;
