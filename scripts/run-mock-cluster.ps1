# Runs the mock cluster for the Unity client: a mock directory (:9500), a mock backend (:9600) and real pods.
# Needs no Docker, Kubernetes, Nakama, Agones or gateway. Only the .NET 8 SDK.
# Every argument goes to MockCluster, for example: scripts\run-mock-cluster.ps1 --pods=2 --match-delay=3
param(
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]]$ExtraArgs = @()
)

$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot
Set-Location $repoRoot

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw ".NET 8 SDK is required (https://dotnet.microsoft.com/download)."
}

Write-Host "=== Building server pod and MockCluster ===" -ForegroundColor Cyan
dotnet publish "MyGame/Server~/MyGame.Server.csproj" -c Release -o .mock/server -v q -nologo
if ($LASTEXITCODE -ne 0) { throw "build MyGame.Server failed" }
dotnet publish "tools/MockCluster/MockCluster.csproj" -c Release -o .mock/cluster -v q -nologo
if ($LASTEXITCODE -ne 0) { throw "build MockCluster failed" }

Write-Host "=== Running mock cluster (Ctrl+C to stop) ===" -ForegroundColor Green
dotnet .mock/cluster/MockCluster.dll "--server=.mock/server/MyGame.Server.dll" @ExtraArgs
exit $LASTEXITCODE
