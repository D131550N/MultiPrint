# Which way of serving the context-menu drop target does Windows activate? (.github/workflows/menu-de-contexto.yml)
#
# Registers a test class served in several ways (see ComServerExperiment.cs), creates it from another process as
# Explorer does, and prints what the server saw, the state of the processes meanwhile and the DCOM events of Windows.
# Then does the same with MultiPrint's own class. Meant for build servers.
#   nativo-sta: served from C (tools/tests/servidor-nativo), the reference that Windows activates
#   manual:     MultiPrint's DropServer, hand-made COM objects in .NET
#   sta:        a .NET class factory (COM-callable wrapper), what MultiPrint up to 1.1.0 did: never activated,
#               DCOM logs event 10010 and the client gives up
param(
    [Parameter(Mandatory = $true)][string]$SmokeTest,
    [Parameter(Mandatory = $true)][string]$App,
    [Parameter(Mandatory = $true)][string]$Files,
    [Parameter(Mandatory = $true)][string]$Output,
    [int]$Seconds = 30,
    [string]$Native  # servidor.exe from tools/tests/servidor-nativo: the same test class served from C, without .NET
)

$ErrorActionPreference = 'Stop'
$SmokeTest = (Resolve-Path $SmokeTest).Path
$App = (Resolve-Path $App).Path
$Files = (Resolve-Path $Files).Path
New-Item -ItemType Directory -Force -Path $Output | Out-Null
$Output = (Resolve-Path $Output).Path

function Log([string]$Message) { Write-Host ('[{0:HH:mm:ss}] {1}' -f (Get-Date), $Message) }

$start = Get-Date
$clsid = '{6B1E6F0E-5A47-4C3B-9C1D-2E1F4A9B7C10}'
$pdfs = @(Get-ChildItem -Path $Files -Filter *.pdf -File | Sort-Object Name | Select-Object -First 2 | ForEach-Object FullName)
$quoted = @($pdfs | ForEach-Object { '"' + $_ + '"' })

function Set-TestServer([string]$CommandLine, [bool]$AppId) {
    foreach ($hive in 'HKCU', 'HKLM') {
        $base = "${hive}:\Software\Classes\CLSID\$clsid"
        New-Item -Path "$base\LocalServer32" -Force | Out-Null
        Set-Item -LiteralPath "$base\LocalServer32" -Value $CommandLine
        if ($AppId) {
            New-ItemProperty -LiteralPath $base -Name AppID -Value $clsid -Force | Out-Null
            New-Item -Path "${hive}:\Software\Classes\AppID\$clsid" -Force | Out-Null
        } else {
            Remove-ItemProperty -LiteralPath $base -Name AppID -ErrorAction SilentlyContinue
        }
    }
}

function Stop-Servers {
    foreach ($p in @(Get-CimInstance Win32_Process -Filter "Name='MultiPrint.SmokeTest.exe' OR Name='MultiPrint.exe' OR Name='servidor.exe'")) {
        Log "  ainda aberto: $($p.ProcessId) $($p.CommandLine)"
        Stop-Process -Id $p.ProcessId -Force -ErrorAction SilentlyContinue
    }
}

# Runs the client without blocking this script and describes the server processes every 3 seconds meanwhile.
function Invoke-Client([string]$Switch) {
    $out = Join-Path $Output ('cliente-' + [guid]::NewGuid().ToString('N') + '.txt')
    $client = Start-Process -FilePath $SmokeTest -ArgumentList (@($Switch, $Seconds) + $quoted) -PassThru -NoNewWindow -RedirectStandardOutput $out
    $deadline = (Get-Date).AddSeconds($Seconds + 20)
    while (-not $client.HasExited -and (Get-Date) -lt $deadline) {
        Start-Sleep -Seconds 3
        foreach ($p in @(Get-CimInstance Win32_Process -Filter "Name='MultiPrint.SmokeTest.exe' OR Name='MultiPrint.exe' OR Name='servidor.exe'")) {
            if ($p.ProcessId -eq $client.Id) { continue }
            $proc = Get-Process -Id $p.ProcessId -ErrorAction SilentlyContinue
            if ($proc) {
                Log ("  servidor {0} (sessão {1}, pai {2}): janela={3} respondendo={4} título='{5}'" -f $p.ProcessId, $p.SessionId,
                    $p.ParentProcessId, $proc.MainWindowHandle, $proc.Responding, $proc.MainWindowTitle)
            }
        }
    }
    if (-not $client.HasExited) { Log '  cliente travado: encerrado'; $client.Kill() }
    Log ('  ' + ((Get-Content $out -ErrorAction SilentlyContinue) -join "`n  "))
}

Log "Windows $([Environment]::OSVersion.Version); arquivos: $($pdfs -join ' | ')"

# ---------------------------------------------------------------- the test class, served in several ways
$cases = @()
if ($Native) {
    $Native = (Resolve-Path $Native).Path
    $cases += @{ Mode = 'sta'; AppId = $false; Exe = $Native; Name = 'nativo-sta' }
}
$cases += @(
    @{ Mode = 'manual'; AppId = $false },
    @{ Mode = 'sta'; AppId = $false }
)
foreach ($case in $cases) {
    $name = $case.Mode + $(if ($case.AppId) { '-appid' } else { '' })
    if ($case.Name) { $name = $case.Name }
    Log "==== servidor de teste: $name"
    $serverLog = Join-Path $Output "servidor-$name.log"
    if ($case.Exe) {
        Set-TestServer ('"' + $case.Exe + '" ' + $case.Mode + ' "' + $serverLog + '"') $case.AppId
    } else {
        Set-TestServer ('"' + $SmokeTest + '" --com-server ' + $case.Mode + ' "' + $serverLog + '"') $case.AppId
    }
    Invoke-Client '--com-client'
    Start-Sleep -Seconds 1
    Log ("  log do servidor:`n    " + ((Get-Content $serverLog -ErrorAction SilentlyContinue) -join "`n    "))
    Stop-Servers
}
foreach ($hive in 'HKCU', 'HKLM') {
    Remove-Item -LiteralPath "${hive}:\Software\Classes\CLSID\$clsid" -Recurse -Force -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath "${hive}:\Software\Classes\AppID\$clsid" -Recurse -Force -ErrorAction SilentlyContinue
}

# ---------------------------------------------------------------- MultiPrint itself
Log '==== MultiPrint'
Start-Process -FilePath $App -ArgumentList '--register', '--silent' -Wait
$mpLog = Join-Path $env:LOCALAPPDATA 'MultiPrint\MultiPrint.log'
$offset = if (Test-Path $mpLog) { (Get-Item $mpLog).Length } else { 0 }
Invoke-Client '--com-client-multiprint'
Start-Sleep -Seconds 1
if (Test-Path $mpLog) {
    $bytes = [IO.File]::ReadAllBytes($mpLog)
    Log ("  log do MultiPrint:`n    " + ([Text.Encoding]::UTF8.GetString($bytes, [int]$offset, $bytes.Length - [int]$offset).TrimEnd() -replace "`n", "`n    "))
}
Stop-Servers

# ---------------------------------------------------------------- what Windows logged
Log '==== Eventos do Windows'
$events = @(Get-WinEvent -FilterHashtable @{ LogName = 'System'; StartTime = $start } -ErrorAction SilentlyContinue |
    Where-Object { $_.ProviderName -match 'DCOM|DistributedCOM' })
$events += @(Get-WinEvent -FilterHashtable @{ LogName = 'Application'; StartTime = $start; Level = 1, 2 } -ErrorAction SilentlyContinue)
foreach ($e in ($events | Sort-Object TimeCreated)) {
    Log ("{0:HH:mm:ss} {1} {2}: {3}" -f $e.TimeCreated, $e.ProviderName, $e.Id, ($e.Message -replace '\s+', ' '))
}
Log "Eventos: $($events.Count)"
