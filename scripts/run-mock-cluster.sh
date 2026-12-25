#!/usr/bin/env bash
# Runs the mock cluster for the Unity client: a mock directory (:9500), a mock backend (:9600) and real pods.
# Needs no Docker, Kubernetes, Nakama, Agones or gateway. Only the .NET 8 SDK.
# Extra arguments go to MockCluster, for example: --pods=2 --match-delay=3 --strict-version
set -euo pipefail

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$REPO_ROOT"

if ! command -v dotnet >/dev/null 2>&1; then
    echo "Error: .NET 8 SDK is required (https://dotnet.microsoft.com/download)." >&2
    exit 1
fi

echo "=== Building server pod and MockCluster ==="
dotnet publish MyGame/Server~/MyGame.Server.csproj -c Release -o .mock/server -v q -nologo
dotnet publish tools/MockCluster/MockCluster.csproj -c Release -o .mock/cluster -v q -nologo

echo "=== Running mock cluster (Ctrl+C to stop) ==="
exec dotnet .mock/cluster/MockCluster.dll --server=.mock/server/MyGame.Server.dll "$@"
