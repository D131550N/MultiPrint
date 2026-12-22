# Takes the README screenshots on a real Windows desktop (used by .github/workflows/screenshots.yml).
#
# Windows PowerShell 5.1, as administrator:
#   tools\screenshots\capture.ps1 -App src\MultiPrint\bin\Release\MultiPrint.exe -Pdfs C:\Documentos\Manuais -Output capturas
# (-Pdfs: the folder made by make-demo-pdfs.py, with the PDFs and the photos)
#
# It changes the machine it runs on (display resolution, regional format, a demo printer that discards
# its jobs, the MultiPrint settings of the current user): meant for disposable build servers.
param(
    [Parameter(Mandatory = $true)][string]$App,
    [Parameter(Mandatory = $true)][string]$Pdfs,
    [Parameter(Mandatory = $true)][string]$Output,
    [string]$PrinterName = 'Impressora do escritório'
)

$ErrorActionPreference = 'Stop'
$App = (Resolve-Path $App).Path
$Pdfs = (Resolve-Path $Pdfs).Path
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
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'Shot.cs')))
[Shot]::Init()

function Save-Window([IntPtr]$Window, [string]$Name) {
    $bounds = [Shot]::Bounds($Window)
    [Shot]::CaptureScreen($bounds, (Join-Path $Output "$Name.png"))
    Log "Captura: $Name.png ($($bounds.Width)x$($bounds.Height))"
}

function Save-Screen([string]$Name) {
    $size = [Shot]::ScreenSize()
    [Shot]::CaptureScreen((New-Object Drawing.Rectangle 0, 0, $size.Width, $size.Height), (Join-Path $Output "$Name.png"))
}

# The completion dialog: a window of MultiPrint titled just "MultiPrint" (the main window has a longer title).
function Find-Completion([int]$ProcessId, [IntPtr]$Main) {
    [Shot]::WindowsOfProcess($ProcessId) | Where-Object { $_ -ne $Main -and [Shot]::Text($_) -eq 'MultiPrint' } | Select-Object -First 1
}

# Another dialog of MultiPrint, by its title.
function Find-Dialog([int]$ProcessId, [string]$Title) {
    [Shot]::WindowsOfProcess($ProcessId) | Where-Object { [Shot]::Text($_) -eq $Title } | Select-Object -First 1
}

function Describe-Dialog([IntPtr]$Dialog) {
    ([Shot]::Children($Dialog) | ForEach-Object { [Shot]::Text($_) } | Where-Object { $_ }) -join ' | '
}

function Find-Element($Root, $Property, $Value) {
    $condition = New-Object Windows.Automation.PropertyCondition $Property, $Value
    return $Root.FindFirst([Windows.Automation.TreeScope]::Descendants, $condition)
}

# ---------------------------------------------------------------- screen
Log "Sessão: $([Diagnostics.Process]::GetCurrentProcess().SessionId); tela: $([Shot]::ScreenSize())"
foreach ($mode in @(@(1920, 1080), @(1680, 1050), @(1600, 900), @(1440, 900), @(1366, 768))) {
    $size = [Shot]::ScreenSize()
    if ($size.Width -ge $mode[0] -and $size.Height -ge $mode[1]) { break }
    $code = [Shot]::SetResolution($mode[0], $mode[1])
    Log "Resolução $($mode[0])x$($mode[1]): código $code"
    if ($code -eq 0) { Start-Sleep -Seconds 2; break }
}
$screen = [Shot]::ScreenSize()
Log "Tela agora: $screen"

# Brazilian number and date format ("1,4 MB", "17/12/2026").
try { Set-Culture pt-BR; Log 'Formato regional: pt-BR' } catch { Log "Set-Culture falhou: $($_.Exception.Message)" }

# ---------------------------------------------------------------- demo printer
# A PostScript driver built from impressora-demo.ppd (color, two-sided, three trays) on top of the
# PostScript core files that come with Windows. Its jobs go to the NUL: port and are discarded.
$port = 'NUL:'
try {
    if (-not (Get-PrinterPort -Name $port -ErrorAction SilentlyContinue)) { Add-PrinterPort -Name $port }
} catch {
    $port = Join-Path $env:TEMP 'multiprint-impressao.prn'
    Log "Porta NUL: indisponível ($($_.Exception.Message)); usando $port"
    if (-not (Get-PrinterPort -Name $port -ErrorAction SilentlyContinue)) { Add-PrinterPort -Name $port }
}

$driverName = $null
try {
    $base = 'MS Publisher Color Printer'
    if (-not (Get-PrinterDriver -Name $base -ErrorAction SilentlyContinue)) { Add-PrinterDriver -Name $base }
    $core = Get-PrinterDriver -Name $base
    $dependent = @($core.DependentFiles | Where-Object { $_ })
    Log "Arquivos do PostScript: $($core.Path) | $($core.ConfigFile) | $($core.HelpFile) | $($dependent -join ', ')"
    $driverDir = [Shot]::DriverDirectory()
    foreach ($file in @($core.Path, $core.ConfigFile, $core.HelpFile) + $dependent) {
        if ($file) { Copy-Item -LiteralPath $file -Destination $driverDir -Force }
    }
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'impressora-demo.ppd') -Destination (Join-Path $driverDir 'MPDEMO.PPD') -Force
    $leaf = { param($path) if ($path) { Split-Path $path -Leaf } else { $null } }
    $code = [Shot]::AddDriver('Impressora Laser PS', (& $leaf $core.Path), 'MPDEMO.PPD', (& $leaf $core.ConfigFile),
        (& $leaf $core.HelpFile), [string[]]@($dependent | ForEach-Object { Split-Path $_ -Leaf }))
    if ($code -ne 0) { throw "AddPrinterDriverEx: erro $code" }
    $driverName = 'Impressora Laser PS'
} catch {
    Log "Driver de demonstração: $($_.Exception.Message)"
}
if (-not $driverName) {
    $driverName = 'Microsoft PS Class Driver'
    if (-not (Get-PrinterDriver -Name $driverName -ErrorAction SilentlyContinue)) { Add-PrinterDriver -Name $driverName }
}
Add-Printer -Name $PrinterName -DriverName $driverName -PortName $port
foreach ($option in @(@{ PaperSize = 'A4' }, @{ DuplexingMode = 'TwoSidedLongEdge' }, @{ Color = $true })) {
    try { Set-PrintConfiguration -PrinterName $PrinterName @option } catch { Log "Set-PrintConfiguration $($option.Keys): $($_.Exception.Message)" }
}
New-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows NT\CurrentVersion\Windows' -Name LegacyDefaultPrinterMode -Value 1 -PropertyType DWord -Force | Out-Null
(New-Object -ComObject WScript.Network).SetDefaultPrinter($PrinterName)
$check = New-Object Drawing.Printing.PrinterSettings
$check.PrinterName = $PrinterName
Log ("Impressora: {0} ({1}): frente e verso={2}, cor={3}, papéis={4}, bandejas={5}" -f $PrinterName, $driverName, $check.CanDuplex,
    $check.SupportsColor, $check.PaperSizes.Count, (($check.PaperSources | ForEach-Object SourceName) -join ' / '))

# ---------------------------------------------------------------- MultiPrint settings
$width = 1240
$height = 760
$work = [Windows.Forms.Screen]::PrimaryScreen.WorkingArea
$x = $work.Left + [Math]::Max(0, [int](($work.Width - $width) / 2))
$y = $work.Top + [Math]::Max(0, [int](($work.Height - $height) / 2))
$iniDir = Join-Path $env:APPDATA 'MultiPrint'
New-Item -ItemType Directory -Force -Path $iniDir | Out-Null
$ini = @(
    '# MultiPrint - configurações do usuário',
    "Printer=$PrinterName",
    'ConfirmPrint=1',
    'Update.Check=0',  # no "new version" bar in the pictures
    'Integration.Windows11Menu=0',  # nor the invitation to the first menu of Windows 11 (section 5 turns it on)
    'Collate=1', 'Orientation=0', 'Scale=0', 'JobMode=0', 'Quality=0', 'Annotations=1',
    'Integration.Pdf=1', 'Integration.Folder=1', 'Integration.SendTo=1',
    "Window.Bounds=$x,$y,$width,$height"
)
[IO.File]::WriteAllLines((Join-Path $iniDir 'MultiPrint.ini'), $ini, (New-Object Text.UTF8Encoding $true))

Start-Process -FilePath $App -ArgumentList '--register', '--silent' -Wait
Log 'Menu de contexto registrado.'

# Keeps the mouse away from the windows (no hover effects or tooltips in the pictures).
[Shot]::MouseTo(4, 4)

# ---------------------------------------------------------------- 1. empty window
$process = Start-Process -FilePath $App -PassThru
$window = Wait-For { $process.Refresh(); if ($process.MainWindowHandle -ne [IntPtr]::Zero) { $process.MainWindowHandle } } 60 'janela do MultiPrint'
Wait-For { [Shot]::Children($window) | Where-Object { [Shot]::Text($_) -match '^(Colorida|Preto e branco), ' } } 30 'impressora carregada' | Out-Null
Start-Sleep -Seconds 1
[Shot]::Activate($window)
[Shot]::MouseTo(4, 4)
Start-Sleep -Milliseconds 800
Log "Controles:`n$([Shot]::Describe($window))"
Save-Window $window 'janela-vazia'

# ---------------------------------------------------------------- 2. files in the list
$files = Get-ChildItem -Path $Pdfs -File | Where-Object { $_.Extension -in '.pdf', '.jpg', '.png' } | Sort-Object Name | ForEach-Object { '"' + $_.FullName + '"' }
Start-Process -FilePath $App -ArgumentList $files -Wait
$summary = Wait-For { [Shot]::Children($window) | Where-Object { $t = [Shot]::Text($_); $t -match 'arquivos' -and $t -match 'páginas' -and $t -notmatch 'contando' } | Select-Object -First 1 } 60 'contagem de páginas'
Log "Resumo: $([Shot]::Text($summary))"
Start-Sleep -Seconds 1
[Shot]::Activate($window)
[Shot]::MouseTo(4, 4)
Start-Sleep -Milliseconds 800
Save-Window $window 'janela-com-arquivos'

# ---------------------------------------------------------------- 2b. settings of one file (Alt+Enter on the last photo)
$list = [Shot]::FindChildByClass($window, 'SysListView32')
$listBounds = [Shot]::Bounds($list)
try {
    [Shot]::LeftClick($listBounds.X + 120, $listBounds.Bottom - 40)  # empty area: focus, nothing selected
    Start-Sleep -Milliseconds 300
    [Shot]::Keys(0, 0x23)  # End: the last file
    Start-Sleep -Milliseconds 300
    [Shot]::Keys(0x12, 0x0D)  # Alt+Enter
    $settings = Wait-For { Find-Dialog $process.Id 'Ajustes do arquivo' } 15 'ajustes do arquivo'
    Start-Sleep -Seconds 2  # the preview is drawn in the background
    Log "Ajustes: $(Describe-Dialog $settings)"
    [Shot]::MouseTo(4, 4)
    Save-Window $settings 'ajustes-do-arquivo'
    [Shot]::Click([Shot]::FindChild($settings, 'Cancelar'))
    Start-Sleep -Milliseconds 500
} catch {
    Log "Ajustes do arquivo: $($_.Exception.Message)"
    Save-Screen 'debug-ajustes'
}
[Shot]::LeftClick($listBounds.X + 120, $listBounds.Bottom - 40)  # clears the selection again
[Shot]::MouseTo(4, 4)
Start-Sleep -Milliseconds 300

# ---------------------------------------------------------------- 3. confirmation and printing
[Shot]::Click([Shot]::FindChild($window, 'Imprimir'))
$confirm = Wait-For { Find-Dialog $process.Id 'Confirmar impressão' } 30 'confirmação da impressão'
Log "Confirmação: $(Describe-Dialog $confirm)"
[Shot]::MouseTo(4, 4)
Start-Sleep -Seconds 1
Save-Window $confirm 'confirmacao'
[Shot]::Click([Shot]::FindChild($confirm, 'Imprimir'))

# The progress bar and the "Cancelar" button get a window handle only when they are first shown.
$captured = $false
$bar = [IntPtr]::Zero
$deadline = (Get-Date).AddSeconds(180)
while ((Get-Date) -lt $deadline) {
    if ($bar -eq [IntPtr]::Zero) { $bar = [Shot]::FindChildByClass($window, 'msctls_progress32') }
    if ($bar -ne [IntPtr]::Zero -and [Shot]::Visible($bar) -and [Shot]::ProgressPosition($bar) -ge 520) {
        Start-Sleep -Milliseconds 400
        Save-Window $window 'imprimindo'
        $captured = $true
        break
    }
    if (Find-Completion $process.Id $window) { break }
    Start-Sleep -Milliseconds 50
}
Log "Progresso na captura: $(if ($bar -ne [IntPtr]::Zero) { [Shot]::ProgressPosition($bar) }) (capturado=$captured)"
if (-not $captured) { Save-Screen 'debug-impressao' }

# The end of the job: the completion dialog ("Impressão enviada", files and pages, next steps).
$dialog = Wait-For { Find-Completion $process.Id $window } 600 'tela de conclusão'
Log "Conclusão: $(Describe-Dialog $dialog)"
[Shot]::MouseTo(4, 4)
Start-Sleep -Seconds 1
Save-Window $dialog 'concluido'
[Shot]::Click([Shot]::FindChild($dialog, 'OK'))
Start-Sleep -Seconds 1

# ---------------------------------------------------------------- 4. About (F1)
try {
    [Shot]::Activate($window)
    Start-Sleep -Milliseconds 500
    [Shot]::Keys(0, 0x70)  # F1
    $about = Wait-For { Find-Dialog $process.Id 'Sobre o MultiPrint' } 15 'janela Sobre'
    Log "Sobre: $(Describe-Dialog $about)"
    [Shot]::MouseTo(4, 4)
    Start-Sleep -Seconds 1
    Save-Window $about 'sobre'
    [Shot]::Click([Shot]::FindChild($about, 'OK'))
    Start-Sleep -Seconds 1
} catch {
    Log "Sobre: $($_.Exception.Message)"
    Save-Screen 'debug-sobre'
}

# ---------------------------------------------------------------- 4b. "Doe um café"
try {
    [Shot]::Activate($window)
    Start-Sleep -Milliseconds 500
    [Shot]::Click([Shot]::FindChild($window, 'Doe um café'))
    $donation = Wait-For { Find-Dialog $process.Id 'Doe um café' } 15 'janela Doe um café'
    Log "Doe um café: $(Describe-Dialog $donation)"
    [Shot]::MouseTo(4, 4)
    Start-Sleep -Seconds 1
    Save-Window $donation 'doacao'
    [Shot]::Click([Shot]::FindChild($donation, 'Fechar'))
    Start-Sleep -Seconds 1
} catch {
    Log "Doe um café: $($_.Exception.Message)"
    Save-Screen 'debug-doacao'
}

[Shot]::Close($window)
if (-not $process.WaitForExit(15000)) { Save-Screen 'debug-fechar'; $process.Kill() }

# ---------------------------------------------------------------- 5. Explorer context menu
# On Windows 11 the first menu, with the command that Opções > "Mostrar esses itens logo no primeiro menu do Windows 11"
# puts there (turned on here as --register --windows11-menu does; on this server Windows asks nothing). Explorer shows
# it only in the windows it opens afterwards, so it is turned on first. Elsewhere, or if the command does not show up,
# the classic menu ("Mostrar mais opções").
$firstMenu = $false
if ([Environment]::OSVersion.Version.Build -ge 22000 -and (Test-Path (Join-Path (Split-Path $App) 'menu-windows-11'))) {
    $setup = Start-Process -FilePath $App -ArgumentList '--register', '--silent', '--windows11-menu' -Wait -PassThru
    Log "Primeiro menu do Windows 11 ligado: código $($setup.ExitCode)"
    $firstMenu = $setup.ExitCode -eq 0
}

# The item named $Text of the first menu (XAML, found with UI Automation), or null.
function Find-FirstMenuItem([string]$Text) {
    $condition = New-Object Windows.Automation.AndCondition (
        (New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::NameProperty), $Text),
        (New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::ControlTypeProperty), ([Windows.Automation.ControlType]::MenuItem)))
    foreach ($top in [Windows.Automation.AutomationElement]::RootElement.FindAll([Windows.Automation.TreeScope]::Children, [Windows.Automation.Condition]::TrueCondition)) {
        $found = $top.FindFirst([Windows.Automation.TreeScope]::Descendants, $condition)
        if ($found) { return $found }
    }
    return $null
}

# Where the first menu of $Item is: its nearest ancestor that is a menu (or the item, if there is none).
function Get-MenuArea($Item) {
    $walker = [Windows.Automation.TreeWalker]::ControlViewWalker
    $node = $Item
    $r = $Item.Current.BoundingRectangle
    while ($node) {
        if ($node.Current.ControlType -eq [Windows.Automation.ControlType]::Menu -and -not $node.Current.BoundingRectangle.IsEmpty) {
            $r = $node.Current.BoundingRectangle
            break
        }
        $node = $walker.GetParent($node)
    }
    return New-Object Drawing.Rectangle ([int]$r.X), ([int]$r.Y), ([int]$r.Width), ([int]$r.Height)
}

try {
    Start-Process explorer.exe -ArgumentList "`"$Pdfs`""
    $folderName = Split-Path $Pdfs -Leaf
    $explorer = Wait-For { [Shot]::TopWindows('CabinetWClass') | Where-Object { [Shot]::Text($_) -like "*$folderName*" } | Select-Object -First 1 } 30 'Explorador de Arquivos'
    [Shot]::Move($explorer, [int](($screen.Width - 980) / 2), [int](($screen.Height - 620) / 2), 980, 620)
    Start-Sleep -Seconds 2
    $shell = New-Object -ComObject Shell.Application
    $view = $null
    foreach ($w in $shell.Windows()) {
        try { if ($w.Document.Folder.Self.Path -eq $Pdfs) { $view = $w.Document } } catch { }
    }
    if ($view) {
        try { $view.CurrentViewMode = 4 } catch { Log "Modo detalhes: $($_.Exception.Message)" }
        $first = $true
        foreach ($item in $view.Folder.Items()) {
            # SVSI_SELECT (1), plus SVSI_DESELECTOTHERS (4) and SVSI_FOCUSED (16) for the first one.
            $view.SelectItem($item, $(if ($first) { 1 + 4 + 16 } else { 1 }))
            $first = $false
        }
        Log "Itens selecionados: $($view.SelectedItems().Count)"
    }
    [Shot]::Activate($explorer)
    Start-Sleep -Seconds 1

    $root = [Windows.Automation.AutomationElement]::FromHandle($explorer)
    $row = Wait-For { Find-Element $root ([Windows.Automation.AutomationElement]::ControlTypeProperty) ([Windows.Automation.ControlType]::ListItem) } 15 'arquivo na lista do Explorador'
    $r = $row.Current.BoundingRectangle
    Log "Primeiro arquivo: $($row.Current.Name) em $r"
    # Right click beside the names (on the date), so the menu leaves the file names visible.
    $x = [int]($r.X + [Math]::Min(300, $r.Width / 2))
    $y = [int]($r.Y + $r.Height / 2)
    $item = $null
    if ($firstMenu) {
        [Shot]::RightClick($x, $y)
        try {
            $item = Wait-For { Find-FirstMenuItem 'Imprimir com MultiPrint' } 15 '"Imprimir com MultiPrint" no primeiro menu'
        } catch {
            Log $_.Exception.Message
            Save-Screen 'debug-primeiro-menu'
            [Shot]::Keys(0, 0x1B)  # Esc
            Start-Sleep -Seconds 1
        }
    }
    if ($item) {
        Start-Sleep -Milliseconds 800
        $b = $item.Current.BoundingRectangle
        [Shot]::Hover([int]($b.X + $b.Width / 2), [int]($b.Y + $b.Height / 2))
        Start-Sleep -Milliseconds 700
        $menuArea = Get-MenuArea $item
        Log "Primeiro menu do Windows 11 em $menuArea"
    } else {
        [Shot]::ShiftRightClick($x, $y)
        $menu = Wait-For { [Shot]::TopWindows('#32768') | Select-Object -First 1 } 10 'menu de contexto clássico'
        Start-Sleep -Milliseconds 800
        Log "Menu: $([Shot]::MenuItems($menu))"
        $entry = [Shot]::MenuItemBounds($menu, 'Imprimir com MultiPrint')
        if ($entry.Width -gt 0) {
            [Shot]::Hover([int]($entry.X + $entry.Width / 2), [int]($entry.Y + $entry.Height / 2))
            Start-Sleep -Milliseconds 700
        } else {
            Log 'Item "Imprimir com MultiPrint" não encontrado no menu.'
        }
        $menuArea = [Shot]::Bounds($menu)
    }
    $area = [Drawing.Rectangle]::Union([Shot]::Bounds($explorer), $menuArea)
    [Shot]::CaptureScreen($area, (Join-Path $Output 'menu-de-contexto.png'))
    Log "Captura: menu-de-contexto.png ($area)"
    Save-Screen 'debug-tela-explorer'
    [Shot]::Keys(0, 0x1B)  # Esc
} catch {
    Log "Menu de contexto: $($_.Exception.Message)"
    Save-Screen 'debug-explorer-erro'
}

Log 'Capturas concluídas.'
