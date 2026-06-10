#!/bin/bash
# build.sh — Build psst-server for a target platform (Linux/macOS host)
# Usage:
#   ./build.sh              # builds all targets
#   ./build.sh pi           # Raspberry Pi 64-bit (linux-arm64)
#   ./build.sh pi32         # Raspberry Pi 32-bit (linux-arm)
#   ./build.sh linux        # x64 Linux
#   ./build.sh win          # Windows x64

set -e

PROJ="$(dirname "$0")/../src/PsstServer.csproj"
OUT="$(dirname "$0")/../dist"

mkdir -p "$OUT"

build() {
    local rid=$1
    local name=$2
    echo "Building $name ($rid)..."
    dotnet publish "$PROJ" -r "$rid" --self-contained true /p:PublishAot=false -c Release -o "$OUT/$rid"
    tar -czf "$OUT/psst-server-$name.tar.gz" -C "$OUT/$rid" .
    echo "  -> $OUT/psst-server-$name.tar.gz"
}

case "${1:-all}" in
    pi)    build linux-arm64 arm64 ;;
    pi32)  build linux-arm   arm32 ;;
    linux) build linux-x64   linux-x64 ;;
    win)   build win-x64     win-x64 ;;
    all)
        build linux-arm64 arm64
        build linux-arm   arm32
        build linux-x64   linux-x64
        build win-x64     win-x64
        ;;
    *)
        echo "Usage: $0 [pi|pi32|linux|win|all]"
        exit 1
        ;;
esac

echo "Done."
