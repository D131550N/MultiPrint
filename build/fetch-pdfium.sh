#!/usr/bin/env bash
# Downloads PDFium (pre-built by bblanchon/pdfium-binaries, published on NuGet as
# bblanchon.PDFium.Win32) into lib/pdfium/{x86,x64,arm64}/pdfium.dll.
#
# Version 123.0.6295 is pinned on purpose: it is the last build whose DLL header still
# declares Windows XP/7-compatible subsystem versions, so it loads on Windows 7 SP1 as
# well as on Windows 8.1, 10 and 11.
set -euo pipefail

VERSION="123.0.6295"
SHA256="f96e5cf7c6e1b6b354e6fea783f2af1b1cab9f60785df3d4fc200f85baa67db5"
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
DEST="$ROOT/lib/pdfium"
URL="https://api.nuget.org/v3-flatcontainer/bblanchon.pdfium.win32/$VERSION/bblanchon.pdfium.win32.$VERSION.nupkg"

if [ -f "$DEST/VERSION" ] && [ "$(cat "$DEST/VERSION")" = "$VERSION" ] \
   && [ -f "$DEST/x86/pdfium.dll" ] && [ -f "$DEST/x64/pdfium.dll" ] && [ -f "$DEST/arm64/pdfium.dll" ]; then
  echo "PDFium $VERSION já está em $DEST"
  exit 0
fi

TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT

echo "Baixando PDFium $VERSION..."
curl -fsSL --retry 4 -o "$TMP/pdfium.nupkg" "$URL"
echo "$SHA256  $TMP/pdfium.nupkg" | sha256sum -c - >/dev/null
unzip -q "$TMP/pdfium.nupkg" 'runtimes/*' -d "$TMP/pkg"

for arch in x86 x64 arm64; do
  mkdir -p "$DEST/$arch"
  cp "$TMP/pkg/runtimes/win-$arch/native/pdfium.dll" "$DEST/$arch/pdfium.dll"
done
echo "$VERSION" > "$DEST/VERSION"
echo "PDFium $VERSION copiado para $DEST"
