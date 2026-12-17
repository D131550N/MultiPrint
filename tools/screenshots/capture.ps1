# Takes the README screenshots on a real Windows desktop (used by .github/workflows/screenshots.yml).
#
# Windows PowerShell 5.1:
#   tools\screenshots\capture.ps1 -App src\MultiPrint\bin\Release\MultiPrint.exe -Pdfs C:\Documentos\Manuais -Output capturas
#
# It changes the machine it runs on (display resolution, a printer that discards its jobs, the
# MultiPrint settings of the current user): meant for disposable build servers.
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

Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'Shot.cs')))
[Shot]::Init()

function Save-Window([IntPtr]$Window, [string]$Name) {
    $path = Join-Path $Output "$Name.png"
    $bounds = [Shot]::Bounds($Window)
    [Shot]::CaptureScreen($bounds, $path)
    Log "Captura: $Name.png ($($bounds.Width)x$($bounds.Height))"
}

function Save-Screen([string]$Name) {
    $size = [Shot]::ScreenSize()
    [Shot]::CaptureScreen((New-Object Drawing.Rectangle 0, 0, $size.Width, $size.Height), (Join-Path $Output "$Name.png"))
}

# ---------------------------------------------------------------- screen
Log "Sessão: $([Diagnostics.Process]::GetCurrentProcess().SessionId); tela: $([Shot]::ScreenSize())"
Log "Resoluções: $([Shot]::DisplayModes())"
foreach ($mode in @(@(1920, 1080), @(1680, 1050), @(1600, 900), @(1440, 900), @(1366, 768))) {
    $size = [Shot]::ScreenSize()
    if ($size.Width -ge $mode[0] -and $size.Height -ge $mode[1]) { break }
    $code = [Shot]::SetResolution($mode[0], $mode[1])
    Log "Resolução $($mode[0])x$($mode[1]): código $code"
    if ($code -eq 0) { Start-Sleep -Seconds 2; break }
}
$screen = [Shot]::ScreenSize()
Log "Tela agora: $screen"

# Brazilian number format in the file list ("1,4 MB").
try { Set-Culture pt-BR; Log 'Formato regional: pt-BR' } catch { Log "Set-Culture falhou: $($_.Exception.Message)" }

# ---------------------------------------------------------------- printer that discards its jobs
$port = 'NUL:'
try {
    if (-not (Get-PrinterPort -Name $port -ErrorAction SilentlyContinue)) { Add-PrinterPort -Name $port }
} catch {
    $port = Join-Path $env:TEMP 'multiprint-impressao.prn'
    Log "Porta NUL: indisponível ($($_.Exception.Message)); usando $port"
    if (-not (Get-PrinterPort -Name $port -ErrorAction SilentlyContinue)) { Add-PrinterPort -Name $port }
}
Log "Drivers: $((Get-PrinterDriver | ForEach-Object Name) -join ' | ')"
$chosen = $null
$fallback = $null
foreach ($driver in 'Microsoft PS Class Driver', 'Microsoft PCL6 Class Driver', 'MS Publisher Color Printer', 'Microsoft Print To PDF') {
    $test = 'Teste MultiPrint'
    try {
        if (-not (Get-PrinterDriver -Name $driver -ErrorAction SilentlyContinue)) { Add-PrinterDriver -Name $driver }
        Add-Printer -Name $test -DriverName $driver -PortName $port
        $settings = New-Object Drawing.Printing.PrinterSettings
        $settings.PrinterName = $test
        Log ("Driver {0}: frente e verso={1}, cor={2}, papéis={3}" -f $driver, $settings.CanDuplex, $settings.SupportsColor, $settings.PaperSizes.Count)
        if (-not $fallback) { $fallback = $driver }
        if (-not $chosen -and $settings.CanDuplex -and $settings.SupportsColor) { $chosen = $driver }
    } catch {
        Log "Driver ${driver}: indisponível ($($_.Exception.Message))"
    } finally {
        Remove-Printer -Name $test -ErrorAction SilentlyContinue
    }
}
if (-not $chosen) { $chosen = $fallback }
if (-not $chosen) { throw 'Nenhum driver de impressora disponível.' }
Add-Printer -Name $PrinterName -DriverName $chosen -PortName $port
foreach ($option in @(@{ PaperSize = 'A4' }, @{ DuplexingMode = 'TwoSidedLongEdge' }, @{ Color = $true })) {
    try { Set-PrintConfiguration -PrinterName $PrinterName @option } catch { Log "Set-PrintConfiguration $($option.Keys): $($_.Exception.Message)" }
}
New-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows NT\CurrentVersion\Windows' -Name LegacyDefaultPrinterMode -Value 1 -PropertyType DWord -Force | Out-Null
(New-Object -ComObject WScript.Network).SetDefaultPrinter($PrinterName)
Log "Impressora: $PrinterName ($chosen) | $((Get-Printer | ForEach-Object Name) -join ' | ')"

# ---------------------------------------------------------------- MultiPrint settings
$width = 1120
$height = 720
$work = [Windows.Forms.Screen]::PrimaryScreen.WorkingArea
$x = $work.Left + [Math]::Max(0, [int](($work.Width - $width) / 2))
$y = $work.Top + [Math]::Max(0, [int](($work.Height - $height) / 2))
$iniDir = Join-Path $env:APPDATA 'MultiPrint'
New-Item -ItemType Directory -Force -Path $iniDir | Out-Null
$ini = @(
    '# MultiPrint - configurações do usuário',
    "Printer=$PrinterName",
    'ConfirmPrint=0',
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
Log "Janela: $([Shot]::Bounds($window)) primeiro plano=$([Shot]::IsForeground($window))"
Wait-For { [Shot]::Children($window) | Where-Object { [Shot]::Text($_) -match '^(Colorida|Preto e branco), ' } } 30 'impressora carregada' | Out-Null
Start-Sleep -Seconds 1
[Shot]::Activate($window)
[Shot]::MouseTo(4, 4)
Start-Sleep -Milliseconds 800
Log "Controles:`n$([Shot]::Describe($window))"
Save-Screen 'debug-tela-1'
Save-Window $window 'janela-vazia'
[Shot]::CaptureWindow($window, (Join-Path $Output 'debug-printwindow.png')) | Out-Null

# ---------------------------------------------------------------- 2. files in the list
$files = Get-ChildItem -Path $Pdfs -Filter *.pdf | Sort-Object Name | ForEach-Object { '"' + $_.FullName + '"' }
Start-Process -FilePath $App -ArgumentList $files -Wait
$summary = Wait-For { [Shot]::Children($window) | Where-Object { $t = [Shot]::Text($_); $t -match 'arquivos' -and $t -match 'páginas' -and $t -notmatch 'contando' } | Select-Object -First 1 } 60 'contagem de páginas'
Log "Resumo: $([Shot]::Text($summary))"
Start-Sleep -Seconds 1
[Shot]::Activate($window)
[Shot]::MouseTo(4, 4)
Start-Sleep -Milliseconds 800
Save-Window $window 'janela-com-arquivos'

# ---------------------------------------------------------------- 3. printing
$printButton = [Shot]::FindChild($window, 'Imprimir')
$bar = [Shot]::FindChildByClass($window, 'msctls_progress32')
Log "Botão Imprimir: $printButton; barra: $bar"
[Shot]::Click($printButton)
$captured = $false
$deadline = (Get-Date).AddSeconds(120)
while ((Get-Date) -lt $deadline) {
    $position = [Shot]::ProgressPosition($bar)
    if ([Shot]::Visible($bar) -and $position -ge 520) {
        Start-Sleep -Milliseconds 300
        Save-Window $window 'imprimindo'
        $captured = $true
        break
    }
    if ([Shot]::WindowsOfProcess($process.Id) | Where-Object { [Shot]::ClassOf($_) -eq '#32770' }) { break }
    Start-Sleep -Milliseconds 50
}
Log "Progresso na captura: $([Shot]::ProgressPosition($bar)) (capturado=$captured)"
if (-not $captured) { Save-Screen 'debug-impressao' }

# The end of the job shows "Pronto! ... enviados para a impressora".
$message = Wait-For { [Shot]::WindowsOfProcess($process.Id) | Where-Object { [Shot]::ClassOf($_) -eq '#32770' } | Select-Object -First 1 } 300 'mensagem de conclusão'
Log "Mensagem: $(([Shot]::Children($message) | ForEach-Object { [Shot]::Text($_) }) -join ' | ')"
[Shot]::MouseTo(4, 4)
Start-Sleep -Seconds 1
Save-Window $window 'concluido'
[Shot]::Click([Shot]::FindChild($message, 'OK'))
Start-Sleep -Seconds 1
[Shot]::Close($window)
if (-not $process.WaitForExit(15000)) { Save-Screen 'debug-fechar'; $process.Kill() }

# ---------------------------------------------------------------- 4. Explorer context menu
try {
    Start-Process explorer.exe -ArgumentList "`"$Pdfs`""
    $folderName = Split-Path $Pdfs -Leaf
    $explorer = Wait-For { [Shot]::TopWindows('CabinetWClass') | Where-Object { [Shot]::Text($_) -like "*$folderName*" } | Select-Object -First 1 } 30 'Explorador de Arquivos'
    [Shot]::Move($explorer, [int](($screen.Width - 1000) / 2), [int](($screen.Height - 700) / 2), 1000, 700)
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
    } else {
        Log 'Janela do Explorador não encontrada via Shell.Application.'
    }
    [Shot]::Activate($explorer)
    Start-Sleep -Seconds 1
    if (-not $view) { [Shot]::Keys(0x11, 0x41) }  # Ctrl+A
    Start-Sleep -Milliseconds 500
    [Shot]::Keys(0x10, 0x79)  # Shift+F10: the classic context menu
    $menu = Wait-For { [Shot]::TopWindows('#32768') | Select-Object -First 1 } 10 'menu de contexto'
    Start-Sleep -Milliseconds 800
    $a = [Shot]::Bounds($explorer)
    $m = [Shot]::Bounds($menu)
    $area = [Drawing.Rectangle]::Union($a, $m)
    [Shot]::CaptureScreen($area, (Join-Path $Output 'menu-de-contexto.png'))
    Log "Captura: menu-de-contexto.png (Explorador $a, menu $m)"
    Save-Screen 'debug-tela-explorer'
    [Shot]::Keys(0, 0x1B)  # Esc
} catch {
    Log "Menu de contexto: $($_.Exception.Message)"
    Save-Screen 'debug-explorer-erro'
}

Log 'Capturas concluídas.'
