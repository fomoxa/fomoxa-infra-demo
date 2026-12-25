#!/usr/bin/env bash
set -uo pipefail

echo "=== Stopping Fomoxa cluster processes ==="

PATTERNS=(
    '(^|/)fomoxa-directory( |$)'
    '(^|/)fomoxa-gateway( |$)'
    '^[^ ]*dotnet [^ ]*MockCluster\.dll'
    '^[^ ]*dotnet [^ ]*MyGame\.Server\.dll'
    '^[^ ]*dotnet [^ ]*MyGame\.Backend\.dll'
    '(^|/)MyGame\.Server( |$)'
    '(^|/)MyGame\.Backend( |$)'
)

for pattern in "${PATTERNS[@]}"; do
    for pid in $(pgrep -f -- "$pattern"); do
        echo "Stopping $(ps -o args= -p "$pid" | cut -c1-100)"
        kill -9 "$pid" 2>/dev/null || true
    done
done

# On a Windows host (interop)
if command -v taskkill.exe >/dev/null 2>&1; then
    for exe in "fomoxa-directory.exe" "fomoxa-gateway.exe" "MyGame.Server.exe" "MyGame.Backend.exe" "MyGame.exe"; do
        taskkill.exe /f /im "$exe" 2>/dev/null || true
    done
fi

echo "All processes stopped."

