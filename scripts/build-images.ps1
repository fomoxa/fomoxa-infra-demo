param(
    [string]$Tag = "latest",
    [switch]$NoCache
)

$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
Set-Location $repoRoot

if (-not (Test-Path (Join-Path $repoRoot "gateway"))) {
    Write-Host "gateway/ does not exist, cloning fomoxa/gateway (tag 0.2.1)..."
    git clone --depth 1 -b 0.2.1 https://github.com/fomoxa/gateway.git (Join-Path $repoRoot "gateway")
    if ($LASTEXITCODE -ne 0) { throw "git clone gateway failed" }
}

$cacheFlag = if ($NoCache) { @("--no-cache") } else { @() }

Write-Host "1/4 building fomoxa-server:$Tag"
docker build -f deploy/Dockerfile.server -t "fomoxa-server:$Tag" @cacheFlag .
if ($LASTEXITCODE -ne 0) { throw "build fomoxa-server failed" }

Write-Host "2/4 building fomoxa-directory:$Tag"
docker build -f deploy/Dockerfile.directory -t "fomoxa-directory:$Tag" @cacheFlag .
if ($LASTEXITCODE -ne 0) { throw "build fomoxa-directory failed" }

Write-Host "3/4 building fomoxa-gateway:$Tag"
docker build -f deploy/Dockerfile.gateway -t "fomoxa-gateway:$Tag" @cacheFlag .
if ($LASTEXITCODE -ne 0) { throw "build fomoxa-gateway failed" }

Write-Host "4/4 building fomoxa-backend:$Tag"
docker build -f MyGame.Backend/Dockerfile -t "fomoxa-backend:$Tag" @cacheFlag MyGame.Backend
if ($LASTEXITCODE -ne 0) { throw "build fomoxa-backend failed" }

Write-Host "OK: all 4 images built successfully with tag '$Tag'"

