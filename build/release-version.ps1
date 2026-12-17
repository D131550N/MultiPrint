# Prints the version to publish: -Version, or <Version> of src\MultiPrint\MultiPrint.csproj when empty.
# Fails when it is not in the 1.2.3 format or when the tag v<version> already exists on GitHub.
# With -WarnIfPublished it only warns (used by the build of every commit).
param([string]$Version, [switch]$WarnIfPublished)

$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $PSScriptRoot

if ($Version) { $Version = $Version.Trim().TrimStart('v', 'V') }
if (-not $Version) {
    $csproj = [IO.Path]::Combine($Root, 'src', 'MultiPrint', 'MultiPrint.csproj')
    $Version = (Select-Xml -Path $csproj -XPath '//Version').Node.InnerText
}
if ($Version -notmatch '^\d+\.\d+\.\d+$') {
    throw "Versão inválida: '$Version'. Use o formato 1.2.3 (por exemplo 1.0.1)."
}

git -C $Root ls-remote --exit-code --tags origin "refs/tags/v$Version" | Out-Null
$code = $LASTEXITCODE
$global:LASTEXITCODE = 0
if ($code -eq 0) {
    if ($WarnIfPublished) {
        Write-Warning "A versão $Version já foi publicada; aumente a versão antes de publicar outro Release."
    }
    else {
        throw "A versão $Version já foi publicada (a tag v$Version já existe). Informe uma versão nova, por exemplo aumentando o último número."
    }
}
elseif ($code -ne 2) {
    throw "Não foi possível consultar as tags do repositório (git ls-remote terminou com o código $code)."
}

Write-Output $Version
