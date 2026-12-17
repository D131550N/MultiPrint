# Downloads PDFium (pre-built by bblanchon/pdfium-binaries, published on NuGet as
# bblanchon.PDFium.Win32) into lib\pdfium\{x86,x64,arm64}\pdfium.dll.
#
# Version 123.0.6295 is pinned on purpose: it is the last build whose DLL header still
# declares Windows XP/7-compatible subsystem versions, so it loads on Windows 7 SP1 as
# well as on Windows 8.1, 10 and 11.
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$Version = '123.0.6295'
$Sha256 = 'F96E5CF7C6E1B6B354E6FEA783F2AF1B1CAB9F60785DF3D4FC200F85BAA67DB5'
$Root = Split-Path -Parent $PSScriptRoot
$Dest = [IO.Path]::Combine($Root, 'lib', 'pdfium')
$Url = "https://api.nuget.org/v3-flatcontainer/bblanchon.pdfium.win32/$Version/bblanchon.pdfium.win32.$Version.nupkg"

$versionFile = [IO.Path]::Combine($Dest, 'VERSION')
if ((Test-Path $versionFile) -and ((Get-Content $versionFile -Raw).Trim() -eq $Version) -and
    (Test-Path ([IO.Path]::Combine($Dest, 'x86', 'pdfium.dll'))) -and (Test-Path ([IO.Path]::Combine($Dest, 'x64', 'pdfium.dll'))) -and
    (Test-Path ([IO.Path]::Combine($Dest, 'arm64', 'pdfium.dll')))) {
    Write-Host "PDFium $Version ja esta em $Dest"
    exit 0
}

[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
$tmp = [IO.Path]::Combine([IO.Path]::GetTempPath(), 'pdfium-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tmp | Out-Null
try {
    $zip = [IO.Path]::Combine($tmp, 'pdfium.zip')
    Write-Host "Baixando PDFium $Version..."
    Invoke-WebRequest -Uri $Url -OutFile $zip -UseBasicParsing
    $hash = (Get-FileHash -Algorithm SHA256 $zip).Hash
    if ($hash -ne $Sha256) { throw "Hash SHA-256 inesperado: $hash" }
    Expand-Archive -Path $zip -DestinationPath ([IO.Path]::Combine($tmp, 'pkg'))
    foreach ($arch in 'x86', 'x64', 'arm64') {
        $dir = [IO.Path]::Combine($Dest, $arch)
        New-Item -ItemType Directory -Force -Path $dir | Out-Null
        Copy-Item ([IO.Path]::Combine($tmp, 'pkg', 'runtimes', "win-$arch", 'native', 'pdfium.dll')) ([IO.Path]::Combine($dir, 'pdfium.dll')) -Force
    }
    Set-Content -Path $versionFile -Value $Version
    Write-Host "PDFium $Version copiado para $Dest"
}
finally {
    Remove-Item -Recurse -Force $tmp -ErrorAction SilentlyContinue
}
