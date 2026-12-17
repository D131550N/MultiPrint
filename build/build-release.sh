#!/usr/bin/env bash
# Builds MultiPrint (Release) and creates in dist/:
#   MultiPrint-<versão>-portatil.zip    (always)
#   MultiPrint-<versão>-instalador.exe  (when ISCC points to Inno Setup's ISCC.exe; it runs through Wine)
#
# Example: ISCC="$HOME/inno/ISCC.exe" build/build-release.sh
# The version comes from <Version> in src/MultiPrint/MultiPrint.csproj.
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
cp "$OUT/MultiPrint.exe" "$OUT/MultiPrint.exe.config" "$OUT/THIRD-PARTY-NOTICES.txt" "$ROOT/docs/LEIA-ME.txt" "$APP/"
for arch in x86 x64 arm64; do
  mkdir -p "$APP/$arch"
  cp "$OUT/$arch/pdfium.dll" "$APP/$arch/"
done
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
