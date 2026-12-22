# Tests "Imprimir com MultiPrint" through the real Windows shell (used by .github/workflows/menu-de-contexto.yml).
#
# Windows PowerShell 5.1, on a desktop session:
#   tools\tests\menu-de-contexto.ps1 -App src\MultiPrint\bin\Release\MultiPrint.exe -Files C:\teste -Output saida
# (-Files: a folder with at least three PDFs)
#
# Each case starts from no MultiPrint running (or from one open window), invokes the verb on files and checks
# that they arrive in the list. It changes the MultiPrint settings of the current user: meant for build servers.
# On Windows 11 (and Windows Server 2025) it also checks "Imprimir com MultiPrint" in the first menu of the
# Explorer, the one shown by a plain right click: off by default, turned on as Opções does (--windows11-menu) and by
# the invitation of the main window ("Ligar", "Agora não"). The
# session must have a full administrator token, as on build servers: Windows then asks nothing when MultiPrint runs
# itself as administrator to trust the certificate of the menu.
param(
    [Parameter(Mandatory = $true)][string]$App,
    [Parameter(Mandatory = $true)][string]$Files,
    [Parameter(Mandatory = $true)][string]$Output,
    [string]$SmokeTest  # MultiPrint.SmokeTest.exe: also drops the files straight on the COM server, as Explorer would
)

$ErrorActionPreference = 'Stop'
$App = (Resolve-Path $App).Path
$Files = (Resolve-Path $Files).Path
New-Item -ItemType Directory -Force -Path $Output | Out-Null
$Output = (Resolve-Path $Output).Path

function Log([string]$Message) { Write-Host ('[{0:HH:mm:ss}] {1}' -f (Get-Date), $Message) }

function Wait-For([scriptblock]$Condition, [int]$Seconds, [string]$What) {
    $deadline = (Get-Date).AddSeconds($Seconds)
    while ((Get-Date) -lt $deadline) {
        $result = & $Condition
        if ($result) { return $result }
        Start-Sleep -Milliseconds 200
    }
    throw "Tempo esgotado esperando: $What"
}

Add-Type -AssemblyName System.Drawing, System.Windows.Forms, UIAutomationClient, UIAutomationTypes, WindowsBase
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition ([IO.File]::ReadAllText((Join-Path $PSScriptRoot '..\screenshots\Shot.cs')))
[Shot]::Init()

# WinForms shows the buttons of its toolbars (ToolStrip) to MSAA only: UI Automation does not find them here.
Add-Type -AssemblyName Accessibility
Add-Type -ReferencedAssemblies System.Drawing, ([Accessibility.IAccessible].Assembly.Location) -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using Accessibility;

public static class Msaa
{
    [DllImport("oleacc.dll")]
    private static extern int AccessibleObjectFromWindow(IntPtr hwnd, uint objectId, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object accessible);

    [DllImport("oleacc.dll")]
    private static extern int AccessibleChildren(IAccessible container, int start, int count, [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 4)] object[] children, out int obtained);

    private const uint ClientObject = 0xFFFFFFFC; // OBJID_CLIENT

    // Where the element named name is on the screen, at any depth under the window; empty when it is not there.
    public static Rectangle Find(IntPtr window, string name)
    {
        return Walk(Root(window), name, new List<string>(), 0);
    }

    // The names under the window, for the log.
    public static string Names(IntPtr window)
    {
        var names = new List<string>();
        Walk(Root(window), null, names, 0);
        return string.Join(" | ", names.ToArray());
    }

    private static IAccessible Root(IntPtr window)
    {
        Guid iid = new Guid("618736E0-3C3D-11CF-810C-00AA00389B71"); // IAccessible
        object root;
        return AccessibleObjectFromWindow(window, ClientObject, ref iid, out root) == 0 ? root as IAccessible : null;
    }

    private static Rectangle Walk(IAccessible container, string name, List<string> names, int depth)
    {
        if (container == null || depth > 15)
            return Rectangle.Empty;
        int count;
        try { count = container.accChildCount; } catch (Exception) { return Rectangle.Empty; }
        if (count <= 0)
            return Rectangle.Empty;
        var children = new object[count];
        int obtained;
        if (AccessibleChildren(container, 0, count, children, out obtained) < 0)
            return Rectangle.Empty;
        for (int i = 0; i < obtained; i++)
        {
            var child = children[i] as IAccessible;
            IAccessible owner = child ?? container;
            object id = child != null ? (object)0 : children[i]; // CHILDID_SELF, or a simple element of the container
            string text = null;
            try { text = owner.get_accName(id); } catch (Exception) { }
            if (!string.IsNullOrEmpty(text))
                names.Add(text);
            if (name != null && text == name)
            {
                try
                {
                    int x, y, width, height;
                    owner.accLocation(out x, out y, out width, out height, id);
                    return new Rectangle(x, y, width, height);
                }
                catch (Exception) { }
            }
            Rectangle found = Walk(child, name, names, depth + 1);
            if (!found.IsEmpty)
                return found;
        }
        return Rectangle.Empty;
    }
}
'@

$logFile = Join-Path $env:LOCALAPPDATA 'MultiPrint\MultiPrint.log'
$clsid = '{EFF368F1-A3B1-468B-9BAF-F7EF89B413C7}'

function Save-Screen([string]$Name) {
    $size = [Shot]::ScreenSize()
    [Shot]::CaptureScreen((New-Object Drawing.Rectangle 0, 0, $size.Width, $size.Height), (Join-Path $Output "$Name.png"))
}

# The lines the MultiPrint log got since $Offset (its length in bytes before the case).
function New-LogLines([long]$Offset) {
    if (-not (Test-Path $logFile)) { return '(sem log)' }
    $bytes = [IO.File]::ReadAllBytes($logFile)
    if ($Offset -gt $bytes.Length) { $Offset = 0 }
    return [Text.Encoding]::UTF8.GetString($bytes, [int]$Offset, $bytes.Length - [int]$Offset).TrimEnd()
}

function Log-Length { if (Test-Path $logFile) { (Get-Item $logFile).Length } else { 0 } }

function Stop-MultiPrint {
    foreach ($p in @(Get-Process MultiPrint -ErrorAction SilentlyContinue)) {
        if ($p.MainWindowHandle -ne [IntPtr]::Zero) { [Shot]::Close($p.MainWindowHandle) }
        if (-not $p.WaitForExit(10000)) { $p.Kill(); $p.WaitForExit(5000) | Out-Null }
    }
    # MultiPrint.Menu.exe leaves by itself once it has handed the files over.
    foreach ($p in @(Get-Process MultiPrint.Menu -ErrorAction SilentlyContinue)) {
        Log "MultiPrint.Menu.exe ainda aberto (processo $($p.Id)): encerrado"
        $p.Kill(); $p.WaitForExit(5000) | Out-Null
    }
}

function Start-Window {
    $process = Start-Process -FilePath $App -PassThru
    Wait-For { $process.Refresh(); if ($process.MainWindowHandle -ne [IntPtr]::Zero) { $process.MainWindowHandle } } 60 'janela do MultiPrint' | Out-Null
    Start-Sleep -Seconds 2
    return $process
}

# The summary under the list: "3 arquivos · 9 páginas" (or "Nenhum arquivo na lista").
function Get-Summary([IntPtr]$Window) {
    $label = [Shot]::Children($Window) | Where-Object { [Shot]::Text($_) -match '^(\d+ arquivos?|Nenhum arquivo)' } | Select-Object -First 1
    if ($label) { return [Shot]::Text($label) }
    return $null
}

$results = New-Object Collections.Generic.List[string]

# Runs one case: $Invoke makes the shell invoke the verb; $Expected files must reach the list.
function Test-Case([string]$Name, [int]$Expected, [scriptblock]$Invoke, [switch]$AlreadyOpen) {
    Log "==== $Name"
    $offset = Log-Length
    $before = @(Get-Process MultiPrint -ErrorAction SilentlyContinue | ForEach-Object Id)
    $ok = $false
    $detail = ''
    try {
        & $Invoke
        $process = Wait-For {
            Get-Process MultiPrint -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne [IntPtr]::Zero } | Select-Object -First 1
        } 40 'janela do MultiPrint'
        $window = $process.MainWindowHandle
        Log "Janela do processo $($process.Id) (antes: $($before -join ', ')); em primeiro plano: $([Shot]::IsForeground($window))"
        try {
            $summary = Wait-For { $s = Get-Summary $window; if ($s -and $s -match "^$Expected arquivos?\b" -and $s -notmatch 'contando') { $s } } 30 "$Expected arquivo(s) na lista"
            $ok = $true
            $detail = $summary
        } catch {
            $detail = "lista: $(Get-Summary $window)"
        }
        Start-Sleep -Milliseconds 500
        $bounds = [Shot]::Bounds($window)
        [Shot]::CaptureScreen($bounds, (Join-Path $Output "$Name.png"))
        $status = [Shot]::Children($window) | ForEach-Object { [Shot]::Text($_) } | Where-Object { $_ -match 'adicionado|ignorado|Arraste' } | Select-Object -First 1
        if ($status) { $detail += " | status: $status" }
    } catch {
        $detail = $_.Exception.Message
        Save-Screen "$Name-tela"
    }
    $all = @(Get-Process MultiPrint -ErrorAction SilentlyContinue | ForEach-Object Id)
    $menus = @(Get-Process MultiPrint.Menu -ErrorAction SilentlyContinue | ForEach-Object Id)
    Log "Processos do MultiPrint agora: $($all -join ', '); do MultiPrint.Menu: $($menus -join ', ')"
    $script:lastLog = New-LogLines $offset
    Log "Log do MultiPrint:`n$script:lastLog"
    $line = "{0}: {1} ({2})" -f $Name, $(if ($ok) { 'OK' } else { 'FALHOU' }), $detail
    Log $line
    $script:results.Add($line)
    if (-not $AlreadyOpen) { Stop-MultiPrint }
}

# ---------------------------------------------------------------- setup
Log "Windows $([Environment]::OSVersion.Version); sessão $([Diagnostics.Process]::GetCurrentProcess().SessionId); PowerShell $($PSVersionTable.PSVersion) ($([Threading.Thread]::CurrentThread.ApartmentState))"
$iniDir = Join-Path $env:APPDATA 'MultiPrint'
New-Item -ItemType Directory -Force -Path $iniDir | Out-Null
$ini = @('# MultiPrint - configurações do usuário', 'ConfirmPrint=1', 'Update.Check=0',
    'Integration.Pdf=1', 'Integration.Folder=1', 'Integration.SendTo=1')
[IO.File]::WriteAllLines((Join-Path $iniDir 'MultiPrint.ini'), $ini, (New-Object Text.UTF8Encoding $true))

$elevated = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
$uac = (Get-ItemProperty 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Policies\System' -ErrorAction SilentlyContinue).EnableLUA
Log "Administrador com token completo: $elevated; EnableLUA: $uac; PowerShell de 64 bits: $([Environment]::Is64BitProcess)"

Stop-MultiPrint
# What MultiPrint 1.1.0 and older left behind: the COM server in the 64-bit registry view (seen as is by this
# 64-bit PowerShell), for the user and, with a full administrator token, for the computer. Registering must remove it.
$oldHives = @()
if ([Environment]::Is64BitProcess) { $oldHives = @('HKCU') + $(if ($elevated) { @('HKLM') } else { @() }) }
foreach ($hive in $oldHives) {
    New-Item -Path "${hive}:\Software\Classes\CLSID\$clsid\LocalServer32" -Force | Out-Null
    Set-Item -LiteralPath "${hive}:\Software\Classes\CLSID\$clsid\LocalServer32" -Value ('"' + $App + '"')
    New-ItemProperty -LiteralPath "${hive}:\Software\Classes\CLSID\$clsid" -Name AppID -Value $clsid -Force | Out-Null
    New-ItemProperty -LiteralPath "${hive}:\Software\Classes\CLSID\$clsid" -Name 'MultiPrint.Teste' -Value 'registro da 1.1.0' -Force | Out-Null
}
$offset = Log-Length
Start-Process -FilePath $App -ArgumentList '--register', '--silent' -Wait
Log "Menu de contexto registrado. Log do MultiPrint:`n$(New-LogLines $offset)"
foreach ($key in @("HKCU\Software\Classes\CLSID\$clsid", "HKLM\Software\Classes\CLSID\$clsid")) {
    foreach ($view in '64', '32') {
        $text = (cmd.exe /c "reg query `"$key`" /s /reg:$view 2>&1" | Out-String).Trim()
        Log "reg query $key (registro de $view bits)`n$text"
    }
}
foreach ($key in @('HKCU\Software\Classes\SystemFileAssociations\.pdf\shell\MultiPrint', "HKCU\Software\Classes\AppID\$clsid")) {
    $text = (cmd.exe /c "reg query `"$key`" /s 2>&1" | Out-String).Trim()
    Log "reg query $key`n$text"
}
# The COM server is MultiPrint.Menu.exe (32-bit), in the 32-bit registry view.
$menuExe = Join-Path (Split-Path $App) 'MultiPrint.Menu.exe'
$server = $null
try {
    $classes = [Microsoft.Win32.RegistryKey]::OpenBaseKey([Microsoft.Win32.RegistryHive]::CurrentUser, [Microsoft.Win32.RegistryView]::Registry32)
    $key = $classes.OpenSubKey("Software\Classes\CLSID\$clsid\LocalServer32")
    if ($key) { $server = $key.GetValue('') }
} catch { }
$line = 'servidor-do-menu-32-bits: ' + $(if ($server -and $server.Trim('"') -ieq $menuExe) { "OK ($server)" } else { "FALHOU ($server)" })
Log $line
$results.Add($line)
if ($oldHives) {
    # Gone, or (where both views share the key) replaced by the new registration.
    $left = @($oldHives | Where-Object { (Get-ItemProperty -LiteralPath "${_}:\Software\Classes\CLSID\$clsid" -ErrorAction SilentlyContinue).'MultiPrint.Teste' })
    $line = 'registro-antigo-removido: ' + $(if ($left) { "FALHOU (ainda em $($left -join ', '))" } else { "OK ($($oldHives -join ', '))" })
    Log $line
    $results.Add($line)
}

# Windows 11: the first menu is an option of Opções, off until the user turns it on; --register alone (what the
# installer runs) leaves it off.
$windows11 = [Environment]::OSVersion.Version.Build -ge 22000
function Get-MenuPackage { Get-AppxPackage -Name 'MultiPrint.MenuDoWindows11' }
function Get-MachineCertificates { @(Get-ChildItem Cert:\LocalMachine\TrustedPeople | Where-Object { $_.Subject -eq 'CN=MultiPrint' }) }

# The settings of MultiPrint (key=value lines). The option of the first menu, while never chosen, makes MultiPrint
# offer it in its main window.
$settingsFile = Join-Path $env:APPDATA 'MultiPrint\MultiPrint.ini'
$menuSetting = 'Integration.Windows11Menu'
function Get-Setting([string]$Key) {
    if (-not (Test-Path -LiteralPath $settingsFile)) { return $null }
    foreach ($line in [IO.File]::ReadAllLines($settingsFile, [Text.Encoding]::UTF8)) {
        if ($line.StartsWith("$Key=")) { return $line.Substring($Key.Length + 1) }
    }
    return $null
}

# Forgets a setting, as if it had never been chosen (with MultiPrint closed: it saves all its settings at once).
function Remove-Setting([string]$Key) {
    if (-not (Test-Path -LiteralPath $settingsFile)) { return }
    $lines = @([IO.File]::ReadAllLines($settingsFile, [Text.Encoding]::UTF8) | Where-Object { -not $_.StartsWith("$Key=") })
    [IO.File]::WriteAllLines($settingsFile, [string[]]$lines, (New-Object Text.UTF8Encoding $true))
}

# True while the main window shows the invitation, its button "Ligar" on the screen. The windows of the bar stay,
# hidden, after it closes, so finding the button by its name is not enough.
function Test-Offer([IntPtr]$Window) {
    return @([Shot]::Children($Window) | Where-Object { [Shot]::Text($_) -eq 'Ligar' -and [Shot]::Visible($_) }).Count -gt 0
}

# How many of the two classic verbs (on PDFs, on folders) are hidden from the menus (ProgrammaticAccessOnly).
function Get-HiddenVerbs {
    @('SystemFileAssociations\.pdf\shell\MultiPrint', 'Directory\shell\MultiPrint') | Where-Object {
        $values = Get-ItemProperty -LiteralPath "HKCU:\Software\Classes\$_" -ErrorAction SilentlyContinue
        $values -and ($values.PSObject.Properties.Name -contains 'ProgrammaticAccessOnly')
    } | Measure-Object | Select-Object -ExpandProperty Count
}

function Log-Windows11([string]$When) {
    $p = Get-MenuPackage
    Log ("Menu do Windows 11 ($When): pacote " + $(if ($p) { "$($p.PackageFullName) ($($p.Status))" } else { 'nenhum' }) +
        "; certificados CN=MultiPrint no computador: $((Get-MachineCertificates | ForEach-Object Thumbprint) -join ', ')" +
        "; estado: $((Get-ItemProperty 'HKCU:\Software\MultiPrint' -ErrorAction SilentlyContinue).MenuDoWindows11)" +
        "; itens clássicos escondidos: $(Get-HiddenVerbs) de 2")
}

function Add-Line([string]$Name, [bool]$Ok, [string]$Detail) {
    $line = '{0}: {1} ({2})' -f $Name, $(if ($Ok) { 'OK' } else { 'FALHOU' }), $Detail
    Log $line
    $script:results.Add($line)
}

# Runs MultiPrint.exe with $Arguments and waits: returns its exit code; the lines it logged go to $script:lastLog.
function Invoke-MultiPrint([string[]]$Arguments, [string]$What) {
    $offset = Log-Length
    $process = Start-Process -FilePath $App -ArgumentList $Arguments -Wait -PassThru
    $script:lastLog = New-LogLines $offset
    Log "$What (MultiPrint $($Arguments -join ' '): código $($process.ExitCode)). Log do MultiPrint:`n$script:lastLog"
    return $process.ExitCode
}

if ($windows11) {
    Log-Windows11 'depois do --register'
    Add-Line 'desligado-por-padrao' (-not (Get-MenuPackage) -and (Get-HiddenVerbs) -eq 0) "pacote: $((Get-MenuPackage).PackageFullName); itens clássicos escondidos: $(Get-HiddenVerbs)"
}

$pdfs = @(Get-ChildItem -Path $Files -Filter *.pdf -File | Sort-Object Name | Select-Object -First 3)
if ($pdfs.Count -lt 3) { throw "São necessários 3 PDFs em $Files" }
Log "Arquivos: $(($pdfs | ForEach-Object Name) -join ' | ')"
$shell = New-Object -ComObject Shell.Application
$folder = $shell.Namespace($Files)

# ---------------------------------------------------------------- 0. the COM server alone (no shell in between)
if ($SmokeTest) {
    $SmokeTest = (Resolve-Path $SmokeTest).Path
    Test-Case 'com-direto' 3 {
        Start-Process -FilePath $SmokeTest -ArgumentList (@('--com-drop') + ($pdfs | ForEach-Object { '"' + $_.FullName + '"' })) | Out-Null
    }
}

# ---------------------------------------------------------------- 1. shell verb, one file (shell32 in this process)
# In another PowerShell, so that this script goes on even if the shell waits for MultiPrint.
function Invoke-Shell([string]$Command) {
    Start-Process powershell.exe -ArgumentList '-NoProfile', '-STA', '-Command', ("`$s = New-Object -ComObject Shell.Application; `$f = `$s.Namespace('$Files'); " + $Command) | Out-Null
}

Test-Case 'verbo-um-arquivo' 1 {
    Invoke-Shell "`$f.ParseName('$($pdfs[0].Name)').InvokeVerb('MultiPrint'); Start-Sleep -Seconds 100"
}

# ---------------------------------------------------------------- 2. Explorer window: select three files, right click, click the item
# Selects $Names in an Explorer window of $Folder (the first one focused); returns where the first one is.
function Select-InExplorer([string[]]$Names, [string]$Folder = $Files) {
    $folderName = Split-Path $Folder -Leaf
    $explorer = [Shot]::TopWindows('CabinetWClass') | Where-Object { [Shot]::Text($_) -like "*$folderName*" } | Select-Object -First 1
    if (-not $explorer) {
        Start-Process explorer.exe -ArgumentList "`"$Folder`""
        $explorer = Wait-For { [Shot]::TopWindows('CabinetWClass') | Where-Object { [Shot]::Text($_) -like "*$folderName*" } | Select-Object -First 1 } 30 'Explorador de Arquivos'
        Start-Sleep -Seconds 2
    }
    $screen = [Shot]::ScreenSize()
    [Shot]::Move($explorer, 40, 40, [Math]::Min(1000, $screen.Width - 80), [Math]::Min(640, $screen.Height - 80))
    $view = $null
    foreach ($w in $shell.Windows()) {
        try { if ($w.Document.Folder.Self.Path -eq $Folder) { $view = $w.Document } } catch { }
    }
    if (-not $view) { throw 'Janela do Explorador sem a pasta de teste' }
    try { $view.CurrentViewMode = 4 } catch { }
    $first = $true
    foreach ($name in $Names) {
        # SVSI_SELECT (1), plus SVSI_DESELECTOTHERS (4) and SVSI_FOCUSED (16) for the first one.
        $view.SelectItem($view.Folder.ParseName($name), $(if ($first) { 1 + 4 + 16 } else { 1 }))
        $first = $false
    }
    Log "Selecionados no Explorador: $($view.SelectedItems().Count)"
    [Shot]::Activate($explorer)
    Start-Sleep -Seconds 1
    $root = [Windows.Automation.AutomationElement]::FromHandle($explorer)
    # Not named $condition: inside Wait-For that name is its own parameter (PowerShell scopes are dynamic).
    $byBaseName = New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::NameProperty), ([IO.Path]::GetFileNameWithoutExtension($Names[0]))
    $byName = New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::NameProperty), $Names[0]
    $row = Wait-For {
        $found = $root.FindAll([Windows.Automation.TreeScope]::Descendants, $byBaseName) | Where-Object { $_.Current.ControlType -eq [Windows.Automation.ControlType]::ListItem } | Select-Object -First 1
        if (-not $found) {
            $found = $root.FindAll([Windows.Automation.TreeScope]::Descendants, $byName) | Where-Object { $_.Current.ControlType -eq [Windows.Automation.ControlType]::ListItem } | Select-Object -First 1
        }
        $found
    } 15 'arquivo na lista do Explorador'
    return $row.Current.BoundingRectangle
}

# Shift + right click on $Names (in $Folder) and a click on the item: the classic menu, the one of "Mostrar mais
# opções" on Windows 11. $script:classicCount: how many times the item was there.
function Invoke-ClassicMenu([string[]]$Names, [string]$Folder = $Files, [string]$Picture = 'menu-antes-do-clique') {
    $r = Select-InExplorer $Names $Folder
    [Shot]::ShiftRightClick([int]($r.X + [Math]::Min(120, $r.Width / 3)), [int]($r.Y + $r.Height / 2))
    $menu = Wait-For { [Shot]::TopWindows('#32768') | Select-Object -First 1 } 10 'menu de contexto clássico'
    Start-Sleep -Milliseconds 800
    $items = [Shot]::MenuItems($menu)
    Log "Menu: $items"
    $script:classicCount = ([regex]::Matches($items, 'Imprimir com MultiPrint')).Count
    Log "Itens `"Imprimir com MultiPrint`" no menu clássico: $script:classicCount"
    $entry = [Shot]::MenuItemBounds($menu, 'Imprimir com MultiPrint')
    if ($entry.Width -le 0) { [Shot]::Keys(0, 0x1B); throw 'Item "Imprimir com MultiPrint" não está no menu' }
    Save-Screen $Picture
    [Shot]::LeftClick([int]($entry.X + $entry.Width / 2), [int]($entry.Y + $entry.Height / 2))
}
$explorerCase = { Invoke-ClassicMenu ($pdfs | ForEach-Object Name) }
$script:classicCount = 0
Test-Case 'explorador-tres-arquivos' 3 $explorerCase
Add-Line 'item-uma-vez-no-menu-classico' ($script:classicCount -eq 1) "$script:classicCount vez(es)"

# ---------------------------------------------------------------- 3. the same, with MultiPrint already open (empty)
Stop-MultiPrint
$open = Start-Window
Log "MultiPrint aberto antes: processo $($open.Id)"
Test-Case 'explorador-com-janela-aberta' 3 $explorerCase -AlreadyOpen
Stop-MultiPrint

# ---------------------------------------------------------------- 4. shell verb on three files at once (FolderItems.InvokeVerbEx)
Test-Case 'verbo-tres-arquivos' 3 {
    # SHCONTF_NONFOLDERS (0x40), only the three PDFs.
    Invoke-Shell ("`$i = `$f.Items(); `$i.Filter(0x40, '" + (($pdfs | ForEach-Object Name) -join ';') + "'); `$i.InvokeVerbEx('MultiPrint'); Start-Sleep -Seconds 100")
}

# ---------------------------------------------------------------- 5. many files at once: no command line would hold them
$many = Join-Path (Split-Path $Files) 'Muitos'
New-Item -ItemType Directory -Force -Path $many | Out-Null
foreach ($n in 1..250) { Copy-Item -LiteralPath $pdfs[0].FullName (Join-Path $many ('arquivo com nome comprido para encher a linha de comando {0:000}.pdf' -f $n)) }
Test-Case 'verbo-250-arquivos' 250 {
    Start-Process powershell.exe -ArgumentList '-NoProfile', '-STA', '-Command', ("`$s = New-Object -ComObject Shell.Application; `$i = `$s.Namespace('$many').Items(); `$i.Filter(0x40, '*.pdf'); `$i.InvokeVerbEx('MultiPrint'); Start-Sleep -Seconds 100") | Out-Null
}

# ---------------------------------------------------------------- 6. Windows 11: the first menu (plain right click)
# Its items are XAML (a popup of explorer.exe, maybe inside the window of the folder), found with UI Automation.
$skipClasses = @('Shell_TrayWnd', 'Shell_SecondaryTrayWnd', 'Progman', 'WorkerW')

function Get-TopElements {
    [Windows.Automation.AutomationElement]::RootElement.FindAll([Windows.Automation.TreeScope]::Children, [Windows.Automation.Condition]::TrueCondition) |
        Where-Object { $skipClasses -notcontains $_.Current.ClassName }
}

function Find-FirstMenuItem([string]$Text) {
    $byText = New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::NameProperty), $Text
    foreach ($top in Get-TopElements) {
        $found = $top.FindFirst([Windows.Automation.TreeScope]::Descendants, $byText)
        if ($found) {
            $script:menuWindowClass = $top.Current.ClassName
            return $found
        }
    }
    return $null
}

function Get-FirstMenuItems {
    $isItem = New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::ControlTypeProperty), ([Windows.Automation.ControlType]::MenuItem)
    foreach ($top in Get-TopElements) {
        $top.FindAll([Windows.Automation.TreeScope]::Descendants, $isItem) | ForEach-Object { $_.Current.Name }
    }
}

# Right click on $Names in Explorer, then a click on $Text in the menu that opens.
function Invoke-FirstMenu([string[]]$Names, [string]$Text, [string]$Picture) {
    $r = Select-InExplorer $Names
    [Shot]::RightClick([int]($r.X + [Math]::Min(120, $r.Width / 3)), [int]($r.Y + $r.Height / 2))
    $item = $null
    try {
        $item = Wait-For { Find-FirstMenuItem $Text } 15 "`"$Text`" no primeiro menu"
        Start-Sleep -Milliseconds 800 # the menu finishes opening
    }
    finally {
        $shown = @(Get-FirstMenuItems)
        Log "Primeiro menu ($($script:menuWindowClass)): $($shown -join ' | ')"
        Log "Itens `"$Text`" no primeiro menu: $(@($shown | Where-Object { $_ -eq $Text }).Count)"
        Save-Screen $Picture
        if (-not $item) { [Shot]::Keys(0, 0x1B) }
    }
    $b = $item.Current.BoundingRectangle
    [Shot]::LeftClick([int]($b.X + $b.Width / 2), [int]($b.Y + $b.Height / 2))
}

# Where $Name is on the desktop: its icon in the list of the desktop (under Progman or WorkerW), found with MSAA.
function Find-DesktopIcon([string]$Name) {
    foreach ($class in 'Progman', 'WorkerW') {
        foreach ($top in @([Shot]::TopWindows($class))) {
            foreach ($list in @([Shot]::Children($top) | Where-Object { [Shot]::ClassOf($_) -eq 'SysListView32' })) {
                foreach ($text in @([IO.Path]::GetFileNameWithoutExtension($Name), $Name)) {
                    $r = [Msaa]::Find($list, $text)
                    if (-not $r.IsEmpty) { return $r }
                }
            }
        }
    }
    return $null
}

# Right click on $Name on the desktop, then a click on $Text in the menu that opens. There Explorer waits for the
# command on the thread of the desktop, the same one the command asks to open MultiPrint.
function Invoke-FirstMenuOnDesktop([string]$Name, [string]$Text, [string]$Picture) {
    $script:shell.MinimizeAll()
    Start-Sleep -Seconds 2
    $r = $null
    try {
        $r = Wait-For { Find-DesktopIcon $Name } 20 'arquivo na área de trabalho'
    } catch {
        foreach ($class in 'Progman', 'WorkerW') {
            foreach ($top in @([Shot]::TopWindows($class))) {
                Log "Área de trabalho: $class com $((@([Shot]::Children($top) | ForEach-Object { [Shot]::ClassOf($_) }) | Select-Object -Unique) -join ', ')"
                foreach ($list in @([Shot]::Children($top) | Where-Object { [Shot]::ClassOf($_) -eq 'SysListView32' })) {
                    $n = [Msaa]::Names($list)
                    Log "  ícones (MSAA): $($n.Substring(0, [Math]::Min(400, $n.Length)))"
                }
            }
        }
        throw
    }
    [Shot]::LeftClick([int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height / 3))
    Start-Sleep -Milliseconds 500
    [Shot]::RightClick([int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height / 3))
    $isItem = New-Object Windows.Automation.AndCondition (
        (New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::NameProperty), $Text),
        (New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::ControlTypeProperty), ([Windows.Automation.ControlType]::MenuItem)))
    $item = $null
    try {
        $item = Wait-For {
            foreach ($top in [Windows.Automation.AutomationElement]::RootElement.FindAll([Windows.Automation.TreeScope]::Children, [Windows.Automation.Condition]::TrueCondition)) {
                $found = $top.FindFirst([Windows.Automation.TreeScope]::Descendants, $isItem)
                if ($found) { $script:menuWindowClass = $top.Current.ClassName; return $found }
            }
        } 15 "`"$Text`" no primeiro menu da área de trabalho"
        Start-Sleep -Milliseconds 800
        Log "Primeiro menu da área de trabalho ($($script:menuWindowClass))"
    }
    finally {
        Save-Screen $Picture
        if (-not $item) { [Shot]::Keys(0, 0x1B) }
    }
    $b = $item.Current.BoundingRectangle
    [Shot]::LeftClick([int]($b.X + $b.Width / 2), [int]($b.Y + $b.Height / 2))
}

function Restart-Explorer {
    Stop-Process -Name explorer -Force
    Start-Sleep -Seconds 5
    if (-not (Get-Process explorer -ErrorAction SilentlyContinue)) { Start-Process explorer.exe }
    Wait-For { [Shot]::TopWindows('Shell_TrayWnd') | Select-Object -First 1 } 60 'barra de tarefas' | Out-Null
    Start-Sleep -Seconds 5
    $script:shell = New-Object -ComObject Shell.Application
}

# The first menu opened on $Names; returns its items, with no click on them (then Esc).
function Get-FirstMenu([string[]]$Names, [string]$Picture) {
    $r = Select-InExplorer $Names
    [Shot]::RightClick([int]($r.X + [Math]::Min(120, $r.Width / 3)), [int]($r.Y + $r.Height / 2))
    try {
        Wait-For { Get-FirstMenuItems | Where-Object { $_ -match 'more options|mais opções' } } 15 '"Mostrar mais opções" no primeiro menu' | Out-Null
        Start-Sleep -Milliseconds 800
        $shown = @(Get-FirstMenuItems)
        Log "Primeiro menu ($($script:menuWindowClass)): $($shown -join ' | ')"
        Save-Screen $Picture
        return $shown
    }
    finally {
        [Shot]::Keys(0, 0x1B)
        Start-Sleep -Milliseconds 500
    }
}

# Pictures of the main window and of Opções, with the option of the first menu as it stands.
function Save-Options([string]$Picture) {
    Stop-MultiPrint
    $process = Start-Window
    try {
        Start-Sleep -Seconds 3 # the check of the menu, in the background, may show its notice
        [Shot]::CaptureScreen([Shot]::Bounds($process.MainWindowHandle), (Join-Path $Output "$Picture-janela.png"))
        $window = $process.MainWindowHandle
        $b = Wait-For { $r = [Msaa]::Find($window, 'Opções'); if (-not $r.IsEmpty) { $r } } 10 'botão Opções'
        [Shot]::LeftClick([int]($b.X + $b.Width / 2), [int]($b.Y + $b.Height / 2))
        $dialog = Wait-For { [Shot]::WindowsOfProcess($process.Id) | Where-Object { [Shot]::Text($_) -eq 'Opções do MultiPrint' -and [Shot]::Visible($_) } | Select-Object -First 1 } 10 'Opções do MultiPrint'
        Start-Sleep -Milliseconds 800
        [Shot]::CaptureScreen([Shot]::Bounds($dialog), (Join-Path $Output "$Picture.png"))
        Log "Opções ($Picture): $(([Shot]::Children($dialog) | ForEach-Object { [Shot]::Text($_) } | Where-Object { $_ -match 'Windows 11|permissão|Mostrar mais' }) -join ' | ')"
        [Shot]::Close($dialog)
        Start-Sleep -Seconds 1
    } catch {
        Log "Opções ($Picture): $($_.Exception.Message)"
        $names = [Msaa]::Names($process.MainWindowHandle)
        Log "Nomes na janela (MSAA): $($names.Substring(0, [Math]::Min(800, $names.Length)))"
        Save-Screen "$Picture-tela"
    }
    Stop-MultiPrint
}

# The last start of MultiPrint.exe in $script:lastLog: Explorer opened it, outside the package of the menu.
function Test-OutsidePackage {
    $started = @($script:lastLog -split "`n" | Where-Object { $_ -match 'Iniciado com' })
    $script:lastStart = if ($started) { $started[-1].Trim() } else { '(nenhum início no log)' }
    return $started.Count -gt 0 -and $started[-1] -notmatch 'no pacote' -and $script:lastLog -match 'aberto pelo Explorador'
}

# Closes the windows of File Explorer: the next Select-InExplorer opens a new one.
function Close-FolderWindows {
    foreach ($w in @([Shot]::TopWindows('CabinetWClass'))) { [Shot]::Close($w) }
    Wait-For { -not ([Shot]::TopWindows('CabinetWClass') | Select-Object -First 1) } 15 'janelas do Explorador fechadas' | Out-Null
    Start-Sleep -Seconds 1
}

if ($windows11) {
    Save-Options 'opcoes-menu-desligado'

    # 6a. Turned on as Opções does: MultiPrint runs itself as administrator to trust the certificate of this version
    #     for the computer (here Windows asks nothing), then registers the package for the user.
    $code = Invoke-MultiPrint @('--register', '--silent', '--windows11-menu') 'Primeiro menu ligado como em Opções'
    Log-Windows11 'ligado'
    $p = Get-MenuPackage
    Add-Line 'ligar-pela-opcao' ($code -eq 0 -and $p -and "$($p.Status)" -eq 'Ok' -and (Get-MachineCertificates).Count -eq 1 -and (Get-HiddenVerbs) -eq 2 -and
        $script:lastLog -match 'confiável para o computador') "pacote: $($p.PackageFullName); certificados no computador: $((Get-MachineCertificates).Count); itens clássicos escondidos: $(Get-HiddenVerbs) de 2"
    Save-Options 'opcoes-menu-ligado'

    # 6b. Three files from the first menu, in the window of Explorer opened before the option was turned on. Explorer
    #     opens MultiPrint.exe, outside the package (which would close it).
    $first = $results.Count
    $firstMenuCase = { Invoke-FirstMenu ($pdfs | ForEach-Object Name) 'Imprimir com MultiPrint' 'menu-do-windows-11-aberto' }
    Test-Case 'menu-do-windows-11' 3 $firstMenuCase
    if ($results[$first] -match ': FALHOU') {
        # What Explorer needs to show the command: time, a window opened after the registration, or to start again.
        $results[$first] = $results[$first] -replace ': FALHOU', ': AINDA NÃO'
        $retries = @(
            @{ Name = 'menu-do-windows-11-20-s-depois'; Before = { Start-Sleep -Seconds 20 } },
            @{ Name = 'menu-do-windows-11-janela-nova'; Before = { Close-FolderWindows } },
            @{ Name = 'menu-do-windows-11-explorador-reiniciado'; Before = { Restart-Explorer } }
        )
        foreach ($retry in $retries) {
            Log "Tentando de novo: $($retry.Name)"
            & $retry.Before
            $index = $results.Count
            Test-Case $retry.Name 3 $firstMenuCase
            if ($results[$index] -notmatch ': FALHOU') { break }
            if ($retry -ne $retries[-1]) { $results[$index] = $results[$index] -replace ': FALHOU', ': AINDA NÃO' }
        }
    }
    Add-Line 'fora-do-pacote' (Test-OutsidePackage) $script:lastStart

    $subfolder = @(Get-ChildItem -Path $Files -Directory | Sort-Object Name | Select-Object -First 1)
    if ($subfolder) {
        $inside = @(Get-ChildItem -Path $subfolder[0].FullName -Filter *.pdf -File -Recurse).Count
        Test-Case 'menu-do-windows-11-pasta' $inside { Invoke-FirstMenu @($subfolder[0].Name) 'Imprimir arquivos com MultiPrint' 'menu-do-windows-11-pasta-aberto' }
    }

    # 6b'. A file on the desktop: the command does not hang Explorer, which waits for it there.
    $onDesktop = Join-Path ([Environment]::GetFolderPath('Desktop')) 'MultiPrint na area de trabalho.pdf'
    Copy-Item -LiteralPath $pdfs[0].FullName $onDesktop
    Test-Case 'menu-do-windows-11-area-de-trabalho' 1 { Invoke-FirstMenuOnDesktop (Split-Path $onDesktop -Leaf) 'Imprimir com MultiPrint' 'menu-do-windows-11-area-de-trabalho-aberto' }
    Add-Line 'area-de-trabalho-fora-do-pacote' (Test-OutsidePackage) $script:lastStart
    Remove-Item -LiteralPath $onDesktop -ErrorAction SilentlyContinue

    # 6c. "Mostrar mais opções" (Shift + right click): the item once (the classic one is hidden), and with more than 15
    #     files, past the limit of classic verbs without a DropTarget.
    $twenty = Join-Path (Split-Path $Files) 'Vinte'
    New-Item -ItemType Directory -Force -Path $twenty | Out-Null
    $names = foreach ($n in 1..20) { $name = 'documento {0:00}.pdf' -f $n; Copy-Item -LiteralPath $pdfs[0].FullName (Join-Path $twenty $name); $name }
    $script:classicCount = 0
    Test-Case 'menu-classico-com-o-pacote' 20 { Invoke-ClassicMenu $names $twenty 'menu-classico-com-o-pacote-aberto' }
    Add-Line 'item-uma-vez-com-o-pacote' ($script:classicCount -eq 1) "$script:classicCount vez(es) no menu clássico"

    # 6d. Turned off (Opções) while a MultiPrint opened by the first menu is open: that window stays.
    Test-Case 'menu-do-windows-11-fica-aberto' 3 $firstMenuCase -AlreadyOpen
    $opened = @(Get-Process MultiPrint -ErrorAction SilentlyContinue)
    $code = Invoke-MultiPrint @('--register', '--silent', '--no-windows11-menu') 'Primeiro menu desligado com o MultiPrint aberto'
    Start-Sleep -Seconds 3
    $alive = @($opened | Where-Object { -not $_.HasExited })
    Log-Windows11 'desligado'
    Add-Line 'desligar-com-janela-aberta' ($code -eq 0 -and -not (Get-MenuPackage) -and $opened.Count -gt 0 -and $alive.Count -eq $opened.Count -and (Get-HiddenVerbs) -eq 0) `
        "pacote removido: $(-not (Get-MenuPackage)); MultiPrint abertos antes: $($opened.Count), depois: $($alive.Count); itens clássicos escondidos: $(Get-HiddenVerbs)"
    Stop-MultiPrint

    # 6e. Off: the first menu no longer has the item.
    $absent = $false
    $shown = @()
    try {
        $shown = Get-FirstMenu ($pdfs | ForEach-Object Name) 'menu-do-windows-11-desligado'
        $absent = $shown.Count -gt 0 -and $shown -notcontains 'Imprimir com MultiPrint'
    } catch { Log $_.Exception.Message }
    Add-Line 'desligado-fora-do-primeiro-menu' $absent ($shown -join ' | ')

    # 6f. On again: the certificate of this version is trusted already, so nothing runs as administrator.
    $code = Invoke-MultiPrint @('--register', '--silent', '--windows11-menu') 'Ligado de novo'
    Add-Line 'ligar-de-novo-sem-pedir' ($code -eq 0 -and (Get-MenuPackage) -and $script:lastLog -notmatch 'pedindo a permissão' -and (Get-HiddenVerbs) -eq 2) `
        "pacote: $((Get-MenuPackage).PackageFullName); itens clássicos escondidos: $(Get-HiddenVerbs) de 2"

    # 6g. An update, simulated: another version was registered last, and the certificate of this one is not trusted
    #     yet. The installer (--register) asks nothing; the package registered stays; the classic item shows again.
    $folderOfApp = Split-Path $App
    Get-MachineCertificates | ForEach-Object { Remove-Item -LiteralPath "Cert:\LocalMachine\TrustedPeople\$($_.Thumbprint)" }
    Set-ItemProperty -Path 'HKCU:\Software\MultiPrint' -Name MenuDoWindows11 -Value "1.1.9|$folderOfApp"
    $code = Invoke-MultiPrint @('--register', '--silent') 'Depois de uma atualização (simulada)'
    Log-Windows11 'atualizado, sem a permissão'
    Add-Line 'atualizacao-sem-perguntar' ($code -eq 0 -and (Get-MenuPackage) -and $script:lastLog -notmatch 'pedindo a permissão' -and (Get-HiddenVerbs) -eq 0) `
        "pacote: $((Get-MenuPackage).PackageFullName); itens clássicos escondidos: $(Get-HiddenVerbs)"
    Save-Options 'opcoes-menu-sem-permissao'

    # 6h. The package registered keeps working without its certificate (the one of an earlier version leaves the
    #     computer when the new one is trusted).
    Restart-Explorer
    Test-Case 'pacote-sem-o-certificado' 3 $firstMenuCase

    # 6i. The permission given ("Permitir" in the notice of the main window): trusted, registered again.
    $code = Invoke-MultiPrint @('--register', '--silent', '--windows11-menu') 'Permissão dada depois da atualização'
    Log-Windows11 'permissão dada'
    $state = (Get-ItemProperty 'HKCU:\Software\MultiPrint' -ErrorAction SilentlyContinue).MenuDoWindows11
    Add-Line 'atualizacao-com-permissao' ($code -eq 0 -and (Get-MenuPackage) -and (Get-MachineCertificates).Count -eq 1 -and (Get-HiddenVerbs) -eq 2 -and $state -notlike '1.1.9|*') `
        "estado: $state; certificados no computador: $((Get-MachineCertificates).Count); itens clássicos escondidos: $(Get-HiddenVerbs) de 2"

    # 6j. Uninstalling removes the package.
    $code = Invoke-MultiPrint @('--unregister', '--silent') 'Desinstalado'
    Add-Line 'desinstalar-remove-o-pacote' ($code -eq 0 -and -not (Get-MenuPackage)) "pacote: $((Get-MenuPackage).PackageFullName)"

    # 6k. The invitation of the main window (1.2.1): with the option never chosen, MultiPrint offers the first menu.
    #     "Ligar" goes as the option of Opções: the certificate trusted as administrator (here Windows asks nothing),
    #     the package registered, the option saved, and a message about the windows of Explorer opened afterwards.
    Get-MachineCertificates | ForEach-Object { Remove-Item -LiteralPath "Cert:\LocalMachine\TrustedPeople\$($_.Thumbprint)" }
    Stop-MultiPrint
    Remove-Setting $menuSetting
    $offset = Log-Length
    $ok = $false
    $detail = ''
    $process = Start-Window
    try {
        $window = $process.MainWindowHandle
        $button = Wait-For { $r = [Msaa]::Find($window, 'Ligar'); if (-not $r.IsEmpty) { $r } } 30 'convite do primeiro menu (Ligar)'
        Start-Sleep -Milliseconds 500
        [Shot]::CaptureScreen([Shot]::Bounds($window), (Join-Path $Output 'convite-do-windows-11.png'))
        $offer = [Shot]::Children($window) | ForEach-Object { [Shot]::Text($_) } | Where-Object { $_ -match 'primeiro menu' } | Select-Object -First 1
        [Shot]::LeftClick([int]($button.X + $button.Width / 2), [int]($button.Y + $button.Height / 2))
        $box = Wait-For {
            [Shot]::WindowsOfProcess($process.Id) | Where-Object { [Shot]::ClassOf($_) -eq '#32770' -and [Shot]::Visible($_) } | Select-Object -First 1
        } 90 'mensagem depois de Ligar'
        Start-Sleep -Milliseconds 800
        [Shot]::CaptureScreen([Shot]::Bounds($box), (Join-Path $Output 'convite-ligado.png'))
        $message = ([Shot]::Children($box) | ForEach-Object { [Shot]::Text($_) } | Where-Object { $_ }) -join ' '
        [Shot]::Close($box)
        Start-Sleep -Seconds 1
        $p = Get-MenuPackage
        $closed = -not (Test-Offer $window)
        $ok = $message -match 'Pronto: o MultiPrint está no primeiro menu' -and $p -and "$($p.Status)" -eq 'Ok' -and (Get-MachineCertificates).Count -eq 1 -and
            (Get-Setting $menuSetting) -eq '1' -and (Get-HiddenVerbs) -eq 2 -and $closed
        $detail = "convite: $offer | mensagem: $message | pacote: $($p.PackageFullName) | opção: $(Get-Setting $menuSetting)" +
            " | certificados no computador: $((Get-MachineCertificates).Count) | itens clássicos escondidos: $(Get-HiddenVerbs) de 2 | convite fechado: $closed"
    } catch {
        $detail = $_.Exception.Message
        Save-Screen 'convite-do-windows-11-tela'
    }
    $script:lastLog = New-LogLines $offset
    Log "Log do MultiPrint:`n$script:lastLog"
    Add-Line 'convite-ligar' $ok $detail
    Stop-MultiPrint

    # 6k'. The item in the first menu, in a window of Explorer opened after "Ligar".
    Close-FolderWindows
    Test-Case 'convite-menu-do-windows-11' 3 $firstMenuCase

    # 6l. "Agora não": the option saved as off, nothing registered, and the invitation does not come back.
    $code = Invoke-MultiPrint @('--register', '--silent', '--no-windows11-menu') 'Desligado de novo, para o Agora não'
    Remove-Setting $menuSetting
    $ok = $false
    $detail = ''
    $process = Start-Window
    try {
        $link = Wait-For { $r = [Msaa]::Find($process.MainWindowHandle, 'Agora não'); if (-not $r.IsEmpty) { $r } } 30 'convite do primeiro menu (Agora não)'
        [Shot]::LeftClick([int]($link.X + $link.Width / 2), [int]($link.Y + $link.Height / 2))
        Wait-For { if ((Get-Setting $menuSetting) -eq '0') { $true } } 15 'opção gravada como desligada' | Out-Null
        Stop-MultiPrint
        $process = Start-Window
        Start-Sleep -Seconds 8 # the check of the menu runs in the background
        $again = Test-Offer $process.MainWindowHandle
        $ok = -not $again -and -not (Get-MenuPackage) -and (Get-Setting $menuSetting) -eq '0'
        $detail = "opção: $(Get-Setting $menuSetting) | convite de novo: $again | pacote: $((Get-MenuPackage).PackageFullName)"
    } catch {
        $detail = $_.Exception.Message
        Save-Screen 'convite-agora-nao-tela'
    }
    Add-Line 'convite-agora-nao' $ok $detail
    Stop-MultiPrint
}

Log ("Resultado:`n" + ($results -join "`n"))
if ($results | Where-Object { $_ -match ': FALHOU' }) { exit 1 }
exit 0
