# Builds MultiPrint (Release) and creates in dist\:
#   MultiPrint-<versão>-portatil.zip    (always)
#   MultiPrint-<versão>-instalador.exe  (when Inno Setup 6 is installed, or -Iscc points to ISCC.exe)
#
# Needs the .NET SDK (6 or newer): https://dotnet.microsoft.com/download
# and, for "Imprimir com MultiPrint" in the first menu of Windows 11, Visual Studio (or its Build Tools) with the
# C++ tools and the Windows SDK: see build-menu-windows-11.ps1. -SemMenuWindows11 leaves that menu out.
# Examples:
#   powershell -ExecutionPolicy Bypass -File build\build-release.ps1
#   powershell -ExecutionPolicy Bypass -File build\build-release.ps1 -Version 1.0.1 -Iscc C:\InnoSetup\ISCC.exe
# -Version (format 1.2.3) overrides <Version> of src\MultiPrint\MultiPrint.csproj.
param([string]$Iscc, [string]$Version, [switch]$SemMenuWindows11)

$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $PSScriptRoot
$Csproj = [IO.Path]::Combine($Root, 'src', 'MultiPrint', 'MultiPrint.csproj')
if (-not $Version) { $Version = (Select-Xml -Path $Csproj -XPath '//Version').Node.InnerText }
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "Versão inválida: '$Version' (use o formato 1.2.3)." }
$Out = [IO.Path]::Combine($Root, 'src', 'MultiPrint', 'bin', 'Release')
$Dist = [IO.Path]::Combine($Root, 'dist')

& ([IO.Path]::Combine($PSScriptRoot, 'fetch-pdfium.ps1'))
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
dotnet build $Csproj -c Release "-p:Version=$Version" "-p:FileVersion=$Version.0"
if ($LASTEXITCODE -ne 0) { throw 'Falha na compilação.' }

$menu = [IO.Path]::Combine($Out, 'menu-windows-11')
if ($SemMenuWindows11) {
    # A folder left by an earlier build would be of another version.
    if (Test-Path $menu) { Remove-Item -Recurse -Force $menu }
    Write-Warning 'Sem o menu do Windows 11 (-SemMenuWindows11): no Windows 11 o MultiPrint fica só em "Mostrar mais opções".'
}
else {
    & ([IO.Path]::Combine($PSScriptRoot, 'build-menu-windows-11.ps1')) -Version $Version -Out $Out
}

New-Item -ItemType Directory -Force -Path $Dist | Out-Null
$stage = [IO.Path]::Combine([IO.Path]::GetTempPath(), 'multiprint-' + [Guid]::NewGuid().ToString('N'))
$app = [IO.Path]::Combine($stage, 'MultiPrint')
try {
    New-Item -ItemType Directory -Force -Path $app | Out-Null
    foreach ($file in 'MultiPrint.exe', 'MultiPrint.exe.config', 'MultiPrint.Menu.exe', 'MultiPrint.Menu.exe.config', 'THIRD-PARTY-NOTICES.txt') {
        Copy-Item ([IO.Path]::Combine($Out, $file)) $app
    }
    Copy-Item ([IO.Path]::Combine($Root, 'docs', 'LEIA-ME.txt')) $app
    foreach ($arch in 'x86', 'x64', 'arm64') {
        $archDir = [IO.Path]::Combine($app, $arch)
        New-Item -ItemType Directory -Force -Path $archDir | Out-Null
        Copy-Item ([IO.Path]::Combine($Out, $arch, 'pdfium.dll')) $archDir
    }
    if (Test-Path $menu) { Copy-Item $menu $app -Recurse }

    $zip = [IO.Path]::Combine($Dist, "MultiPrint-$Version-portatil.zip")
    if (Test-Path $zip) { Remove-Item $zip }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::CreateFromDirectory($app, $zip, [IO.Compression.CompressionLevel]::Optimal, $true)
    Write-Host "Versão portátil: $zip"
}
finally {
    Remove-Item -Recurse -Force $stage -ErrorAction SilentlyContinue
}

if (-not $Iscc) {
    $Iscc = @(${env:ProgramFiles(x86)}, $env:ProgramFiles, $(if ($env:LOCALAPPDATA) { [IO.Path]::Combine($env:LOCALAPPDATA, 'Programs') })) |
        Where-Object { $_ } |
        ForEach-Object { [IO.Path]::Combine($_, 'Inno Setup 6', 'ISCC.exe') } |
        Where-Object { Test-Path $_ } |
        Select-Object -First 1
}
if ($Iscc) {
    & $Iscc /Q "/DAppVersion=$Version" ([IO.Path]::Combine($Root, 'installer', 'MultiPrint.iss'))
    if ($LASTEXITCODE -ne 0) { throw 'Falha ao gerar o instalador.' }
    Write-Host "Instalador: $([IO.Path]::Combine($Dist, "MultiPrint-$Version-instalador.exe"))"
}
else {
    Write-Host 'Instalador não gerado: instale o Inno Setup 6 (https://jrsoftware.org/isdl.php) ou informe -Iscc (veja build\get-innosetup.ps1).'
}
