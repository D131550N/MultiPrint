#!/usr/bin/env bash
# Builds MultiPrint (Release) and creates in dist/:
#   MultiPrint-<versão>-portatil.zip    (always)
#   MultiPrint-<versão>-instalador.exe  (when ISCC points to Inno Setup's ISCC.exe; it runs through Wine)
#
# Example: ISCC="$HOME/inno/ISCC.exe" build/build-release.sh
# The version comes from <Version> in src/MultiPrint/MultiPrint.csproj.
# The first menu of Windows 11 (menu-windows-11) is built only on Windows (build-menu-windows-11.ps1, Visual C++
# and the Windows SDK): it goes in the zip when a Windows build left it in src/MultiPrint/bin/Release.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
CSPROJ="$ROOT/src/MultiPrint/MultiPrint.csproj"
VERSION="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$CSPROJ" | head -n 1)"
OUT="$ROOT/src/MultiPrint/bin/Release"
DIST="$ROOT/dist"

"$ROOT/build/fetch-pdfium.sh"
DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 dotnet build "$CSPROJ" -c Release

mkdir -p "$DIST"
STAGE="$(mktemp -d)"
trap 'rm -rf "$STAGE"' EXIT
APP="$STAGE/MultiPrint"
mkdir -p "$APP"
cp "$OUT/MultiPrint.exe" "$OUT/MultiPrint.exe.config" "$OUT/MultiPrint.Menu.exe" "$OUT/MultiPrint.Menu.exe.config" \
  "$OUT/THIRD-PARTY-NOTICES.txt" "$ROOT/docs/LEIA-ME.txt" "$APP/"
for arch in x86 x64 arm64; do
  mkdir -p "$APP/$arch"
  cp "$OUT/$arch/pdfium.dll" "$APP/$arch/"
done
if [ -f "$OUT/menu-windows-11/MultiPrint.cer" ]; then
  cp -r "$OUT/menu-windows-11" "$APP/"
else
  echo "Sem o menu do Windows 11 (só é compilado no Windows): no Windows 11 o item fica em \"Mostrar mais opções\"."
fi
ZIP="$DIST/MultiPrint-$VERSION-portatil.zip"
rm -f "$ZIP"
(cd "$STAGE" && zip -q -r -X -9 "$ZIP" MultiPrint)
echo "Versão portátil: $ZIP"

if [ -n "${ISCC:-}" ]; then
  (cd "$ROOT/installer" && wine "$ISCC" /Q "/DAppVersion=$VERSION" MultiPrint.iss)
  echo "Instalador: $DIST/MultiPrint-$VERSION-instalador.exe"
else
  echo "Instalador não gerado (defina ISCC com o caminho do ISCC.exe do Inno Setup 6)."
fi
