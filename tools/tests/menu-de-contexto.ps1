# Tests "Imprimir com MultiPrint" through the real Windows shell (used by .github/workflows/menu-de-contexto.yml).
#
# Windows PowerShell 5.1, on a desktop session:
#   tools\tests\menu-de-contexto.ps1 -App src\MultiPrint\bin\Release\MultiPrint.exe -Files C:\teste -Output saida
# (-Files: a folder with at least three PDFs)
#
# Each case starts from no MultiPrint running (or from one open window), invokes the verb on files and checks
# that they arrive in the list. It changes the MultiPrint settings of the current user: meant for build servers.
# On Windows 11 (and Windows Server 2025) it also checks "Imprimir com MultiPrint" in the first menu of the
# Explorer, the one shown by a plain right click (the identity package of installer\menu-windows-11).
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
    Log "Log do MultiPrint:`n$(New-LogLines $offset)"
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

# Windows 11: the identity package that puts the item in the first menu, registered by --register.
$windows11 = [Environment]::OSVersion.Version.Build -ge 22000
if ($windows11) {
    $package = Get-AppxPackage -Name 'MultiPrint.MenuDoWindows11'
    Log "Get-AppxPackage MultiPrint.MenuDoWindows11:`n$(($package | Format-List Name, PackageFullName, Status, SignatureKind, InstallLocation, IsDevelopmentMode | Out-String).Trim())"
    $trusted = @(Get-ChildItem Cert:\CurrentUser\TrustedPeople | Where-Object { $_.Subject -eq 'CN=MultiPrint' } | ForEach-Object { "$($_.Thumbprint) (até $($_.NotAfter.ToString('yyyy-MM-dd')))" })
    Log "Certificados CN=MultiPrint em CurrentUser\TrustedPeople: $($trusted -join '; ')"
    Log "Estado gravado: $((Get-ItemProperty 'HKCU:\Software\MultiPrint' -ErrorAction SilentlyContinue).MenuDoWindows11)"
    $line = 'pacote-so-para-o-usuario: ' + $(if ($package -and "$($package.Status)" -eq 'Ok') { "OK ($($package.PackageFullName))" } else { 'FALHOU' })
    Log $line
    $results.Add($line)
    if (-not $package) {
        # Experiment: the signature trusted for the whole computer, as a certificate of a known authority would be.
        $cer = Join-Path (Split-Path $App) 'menu-windows-11\MultiPrint.cer'
        Import-Certificate -FilePath $cer -CertStoreLocation Cert:\LocalMachine\TrustedPeople | Out-Null
        $offset = Log-Length
        Start-Process -FilePath $App -ArgumentList '--register', '--silent' -Wait
        Log "Certificado confiado para o computador (LocalMachine\TrustedPeople) e registrado de novo. Log do MultiPrint:`n$(New-LogLines $offset)"
        $package = Get-AppxPackage -Name 'MultiPrint.MenuDoWindows11'
        $line = 'pacote-com-certificado-no-computador: ' + $(if ($package -and "$($package.Status)" -eq 'Ok') { "OK ($($package.PackageFullName))" } else { 'FALHOU' })
        Log $line
        $results.Add($line)
    }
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
# Selects $Names in an Explorer window of the test folder (the first one focused); returns where the first one is.
function Select-InExplorer([string[]]$Names) {
    $folderName = Split-Path $Files -Leaf
    $explorer = [Shot]::TopWindows('CabinetWClass') | Where-Object { [Shot]::Text($_) -like "*$folderName*" } | Select-Object -First 1
    if (-not $explorer) {
        Start-Process explorer.exe -ArgumentList "`"$Files`""
        $explorer = Wait-For { [Shot]::TopWindows('CabinetWClass') | Where-Object { [Shot]::Text($_) -like "*$folderName*" } | Select-Object -First 1 } 30 'Explorador de Arquivos'
        Start-Sleep -Seconds 2
    }
    $screen = [Shot]::ScreenSize()
    [Shot]::Move($explorer, 40, 40, [Math]::Min(1000, $screen.Width - 80), [Math]::Min(640, $screen.Height - 80))
    $view = $null
    foreach ($w in $shell.Windows()) {
        try { if ($w.Document.Folder.Self.Path -eq $Files) { $view = $w.Document } } catch { }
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

$explorerCase = {
    $r = Select-InExplorer ($pdfs | ForEach-Object Name)
    [Shot]::ShiftRightClick([int]($r.X + [Math]::Min(120, $r.Width / 3)), [int]($r.Y + $r.Height / 2))
    $menu = Wait-For { [Shot]::TopWindows('#32768') | Select-Object -First 1 } 10 'menu de contexto clássico'
    Start-Sleep -Milliseconds 800
    $items = [Shot]::MenuItems($menu)
    Log "Menu: $items"
    # On Windows 11 the item of the identity package may show here as well as the classic one.
    Log "Itens `"Imprimir com MultiPrint`" no menu clássico: $(([regex]::Matches($items, 'Imprimir com MultiPrint')).Count)"
    $entry = [Shot]::MenuItemBounds($menu, 'Imprimir com MultiPrint')
    if ($entry.Width -le 0) { [Shot]::Keys(0, 0x1B); throw 'Item "Imprimir com MultiPrint" não está no menu' }
    Save-Screen 'menu-antes-do-clique'
    [Shot]::LeftClick([int]($entry.X + $entry.Width / 2), [int]($entry.Y + $entry.Height / 2))
}
Test-Case 'explorador-tres-arquivos' 3 $explorerCase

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

function Restart-Explorer {
    Stop-Process -Name explorer -Force
    Start-Sleep -Seconds 5
    if (-not (Get-Process explorer -ErrorAction SilentlyContinue)) { Start-Process explorer.exe }
    Wait-For { [Shot]::TopWindows('Shell_TrayWnd') | Select-Object -First 1 } 60 'barra de tarefas' | Out-Null
    Start-Sleep -Seconds 5
    $script:shell = New-Object -ComObject Shell.Application
}

if ($windows11) {
    $first = $results.Count
    $firstMenuCase = { Invoke-FirstMenu ($pdfs | ForEach-Object Name) 'Imprimir com MultiPrint' 'menu-do-windows-11-aberto' }
    Test-Case 'menu-do-windows-11' 3 $firstMenuCase
    if ($results[$first] -match ': FALHOU') {
        # Explorer may read the packages only when it starts.
        Log 'Reiniciando o Explorador para tentar de novo'
        Restart-Explorer
        Test-Case 'menu-do-windows-11-explorador-reiniciado' 3 $firstMenuCase
        $results[$first] = $results[$first] -replace ': FALHOU', ': SÓ APÓS REINICIAR O EXPLORADOR'
    }
    $subfolder = @(Get-ChildItem -Path $Files -Directory | Sort-Object Name | Select-Object -First 1)
    if ($subfolder) {
        $inside = @(Get-ChildItem -Path $subfolder[0].FullName -Filter *.pdf -File -Recurse).Count
        Test-Case 'menu-do-windows-11-pasta' $inside { Invoke-FirstMenu @($subfolder[0].Name) 'Imprimir arquivos com MultiPrint' 'menu-do-windows-11-pasta-aberto' }
    }

    # Removing the menu (Opções, or uninstalling) while a MultiPrint opened by it is open must not close that window.
    Test-Case 'menu-do-windows-11-fica-aberto' 3 $firstMenuCase -AlreadyOpen
    $opened = @(Get-Process MultiPrint -ErrorAction SilentlyContinue)
    $offset = Log-Length
    Start-Process -FilePath $App -ArgumentList '--unregister', '--silent' -Wait
    Start-Sleep -Seconds 3
    $alive = @($opened | Where-Object { -not $_.HasExited })
    $removed = -not (Get-AppxPackage -Name 'MultiPrint.MenuDoWindows11')
    Log "Menu removido com o MultiPrint aberto. Log do MultiPrint:`n$(New-LogLines $offset)"
    $line = 'remover-com-janela-aberta: ' + $(if ($removed -and $opened.Count -gt 0 -and $alive.Count -eq $opened.Count) { 'OK (pacote removido; o MultiPrint continuou aberto)' }
        else { "FALHOU (pacote removido: $removed; MultiPrint abertos antes: $($opened.Count), depois: $($alive.Count))" })
    Log $line
    $results.Add($line)
    Stop-MultiPrint
    $offset = Log-Length
    Start-Process -FilePath $App -ArgumentList '--register', '--silent' -Wait
    Log "Registrado de novo. Log do MultiPrint:`n$(New-LogLines $offset)"

    # Experiment: the per-user switch that makes a plain right click open the full (classic) menu of Windows 11.
    $switch = 'HKCU:\Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}'
    New-Item -Path "$switch\InprocServer32" -Force | Out-Null
    Set-Item -Path "$switch\InprocServer32" -Value ''
    Restart-Explorer
    Test-Case 'menu-completo-direto' 3 {
        $r = Select-InExplorer ($pdfs | ForEach-Object Name)
        [Shot]::RightClick([int]($r.X + [Math]::Min(120, $r.Width / 3)), [int]($r.Y + $r.Height / 2))
        $menu = Wait-For { [Shot]::TopWindows('#32768') | Select-Object -First 1 } 10 'menu completo com o clique direito simples'
        Start-Sleep -Milliseconds 800
        $items = [Shot]::MenuItems($menu)
        Log "Menu: $items"
        $entry = [Shot]::MenuItemBounds($menu, 'Imprimir com MultiPrint')
        Save-Screen 'menu-completo-direto-aberto'
        if ($entry.Width -le 0) { [Shot]::Keys(0, 0x1B); throw 'Item "Imprimir com MultiPrint" não está no menu' }
        [Shot]::LeftClick([int]($entry.X + $entry.Width / 2), [int]($entry.Y + $entry.Height / 2))
    }
    Remove-Item -Path $switch -Recurse -Force
    Restart-Explorer
}

Log ("Resultado:`n" + ($results -join "`n"))
if ($results | Where-Object { $_ -match ': FALHOU' }) { exit 1 }
exit 0
