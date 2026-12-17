# Builds MultiPrint (Release) and creates in dist\:
#   MultiPrint-<versão>-portatil.zip    (always)
#   MultiPrint-<versão>-instalador.exe  (when Inno Setup 6 is installed, or -Iscc points to ISCC.exe)
#
# Needs the .NET SDK (6 or newer): https://dotnet.microsoft.com/download
# Example: powershell -ExecutionPolicy Bypass -File build\build-release.ps1
param([string]$Iscc)

$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $PSScriptRoot
$Csproj = Join-Path $Root 'src\MultiPrint\MultiPrint.csproj'
$Version = (Select-Xml -Path $Csproj -XPath '//Version').Node.InnerText
$Out = Join-Path $Root 'src\MultiPrint\bin\Release'
$Dist = Join-Path $Root 'dist'

& (Join-Path $PSScriptRoot 'fetch-pdfium.ps1')
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
dotnet build $Csproj -c Release
if ($LASTEXITCODE -ne 0) { throw 'Falha na compilação.' }

New-Item -ItemType Directory -Force -Path $Dist | Out-Null
$stage = Join-Path ([IO.Path]::GetTempPath()) ('multiprint-' + [Guid]::NewGuid().ToString('N'))
$app = Join-Path $stage 'MultiPrint'
try {
    New-Item -ItemType Directory -Force -Path $app | Out-Null
    foreach ($file in 'MultiPrint.exe', 'MultiPrint.exe.config', 'THIRD-PARTY-NOTICES.txt') {
        Copy-Item (Join-Path $Out $file) $app
    }
    Copy-Item (Join-Path $Root 'docs\LEIA-ME.txt') $app
    foreach ($arch in 'x86', 'x64', 'arm64') {
        New-Item -ItemType Directory -Force -Path (Join-Path $app $arch) | Out-Null
        Copy-Item (Join-Path $Out "$arch\pdfium.dll") (Join-Path $app $arch)
    }

    $zip = Join-Path $Dist "MultiPrint-$Version-portatil.zip"
    if (Test-Path $zip) { Remove-Item $zip }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::CreateFromDirectory($app, $zip, [IO.Compression.CompressionLevel]::Optimal, $true)
    Write-Host "Versão portátil: $zip"
}
finally {
    Remove-Item -Recurse -Force $stage -ErrorAction SilentlyContinue
}

if (-not $Iscc) {
    $candidates = @(
        (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'),
        (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe'),
        (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe')
    )
    $Iscc = $candidates | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
}
if ($Iscc) {
    & $Iscc /Q "/DAppVersion=$Version" (Join-Path $Root 'installer\MultiPrint.iss')
    if ($LASTEXITCODE -ne 0) { throw 'Falha ao gerar o instalador.' }
    Write-Host "Instalador: $(Join-Path $Dist "MultiPrint-$Version-instalador.exe")"
}
else {
    Write-Host 'Instalador não gerado: instale o Inno Setup 6 (https://jrsoftware.org/isdl.php) ou informe -Iscc.'
}
