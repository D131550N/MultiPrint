# Downloads Inno Setup 6.4.1 (unpacked, nothing is installed) and prints the path of its ISCC.exe.
# 6.4.1 is the version the installer was built and tested with; its setup program runs on Windows 7 SP1
# and newer. The package (npm "innosetup") is checked against a fixed SHA-256 before use.
#
# Example: $iscc = build\get-innosetup.ps1; build\build-release.ps1 -Iscc $iscc
param([string]$Destination = [IO.Path]::Combine([IO.Path]::GetTempPath(), 'multiprint-innosetup-6.4.1'))

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$Url = 'https://registry.npmjs.org/innosetup/-/innosetup-6.4.1.tgz'
$Sha256 = 'FC36B763A729C8964416552D733F4864AC4A4934D0A6569E20C2FEB4C29B9684'
$iscc = [IO.Path]::Combine($Destination, 'package', 'bin', 'ISCC.exe')

if (-not (Test-Path $iscc)) {
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
    New-Item -ItemType Directory -Force -Path $Destination | Out-Null
    $tgz = [IO.Path]::Combine($Destination, 'innosetup-6.4.1.tgz')
    Write-Host 'Baixando o Inno Setup 6.4.1...'
    Invoke-WebRequest -Uri $Url -OutFile $tgz -UseBasicParsing
    $hash = (Get-FileHash -Algorithm SHA256 $tgz).Hash
    if ($hash -ne $Sha256) { throw "Hash SHA-256 inesperado do Inno Setup: $hash" }

    # Windows' own tar.exe understands C:\ paths (the GNU tar that comes with Git does not).
    $tar = 'tar'
    if ($env:SystemRoot) {
        $systemTar = [IO.Path]::Combine($env:SystemRoot, 'System32', 'tar.exe')
        if (Test-Path $systemTar) { $tar = $systemTar }
    }
    & $tar -xzf $tgz -C $Destination | Out-Host
    if ($LASTEXITCODE -ne 0) { throw 'Falha ao extrair o Inno Setup.' }
    if (-not (Test-Path $iscc)) { throw "ISCC.exe não encontrado em $iscc" }
}

Write-Output $iscc
