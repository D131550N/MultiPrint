# Writes the description of the GitHub Release: .github\release-template.md filled in with the version,
# the optional "Novidades" text and the SHA-256 of the two files in dist\.
param(
    [Parameter(Mandatory = $true)][string]$Version,
    [string]$Changes,
    [Parameter(Mandatory = $true)][string]$Output
)

$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $PSScriptRoot

$template = [IO.File]::ReadAllText([IO.Path]::Combine($Root, '.github', 'release-template.md'), [Text.Encoding]::UTF8)
$sums = foreach ($name in "MultiPrint-$Version-instalador.exe", "MultiPrint-$Version-portatil.zip") {
    $file = [IO.Path]::Combine($Root, 'dist', $name)
    if (-not (Test-Path $file)) { throw "Arquivo não encontrado: $file" }
    '{0}  {1}' -f (Get-FileHash -Algorithm SHA256 $file).Hash.ToLowerInvariant(), $name
}

$news = ''
if ($Changes -and $Changes.Trim()) { $news = "## Novidades`n`n" + $Changes.Trim() + "`n`n" }

$text = $template.Replace('{{VERSAO}}', $Version).Replace('{{NOVIDADES}}', $news).Replace('{{SHA256}}', ($sums -join "`n"))
[IO.File]::WriteAllText($Output, $text, (New-Object Text.UTF8Encoding($false)))
Write-Host "Descrição do Release gravada em $Output"
