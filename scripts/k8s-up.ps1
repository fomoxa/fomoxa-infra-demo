param(
    [switch]$Build,
    [switch]$SkipClusterCreate
)

$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot

Write-Host "=== Starting Kubernetes cluster (k3d + Agones) for Fomoxa ===" -ForegroundColor Cyan

function Assert-Native {
    param([string]$What)
    if ($LASTEXITCODE -ne 0) { throw "$What failed (exit $LASTEXITCODE)" }
}

# 1. Check the required tools
function Test-Command {
    param([string]$Name, [string]$InstallHint)
    if (-not (Get-Command $Name -ErrorAction SilentlyContinue)) {
        throw "Command '$Name' not found. Install it first: $InstallHint"
    }
}

Test-Command "docker" "Install Docker Desktop on Windows"
Test-Command "kubectl" "winget install Kubernetes.kubectl"
Test-Command "k3d" "winget install k3d.k3d  (or: choco install k3d / scoop install k3d)"
Test-Command "helm" "winget install Helm.Helm  (or: choco install kubernetes-helm / scoop install helm)"

# Check the Docker engine
$ErrorActionPreference = "Continue"
docker info *> $null
$dockerRunning = $LASTEXITCODE -eq 0
$ErrorActionPreference = "Stop"
if (-not $dockerRunning) {
    throw "Docker daemon is not running. Start Docker Desktop."
}

# 2. Create the k3d cluster fomoxa
$clusterName = "fomoxa"
$existingClusters = k3d cluster list -o json | ConvertFrom-Json
$clusterExists = $false
if ($existingClusters) {
    foreach ($c in $existingClusters) {
        if ($c.name -eq $clusterName) {
            $clusterExists = $true
            break
        }
    }
}

if (-not $clusterExists -and -not $SkipClusterCreate) {
    Write-Host "`n1/6 Creating k3d cluster '$clusterName' with port mappings..." -ForegroundColor Yellow
    # Map UDP 7777 (gateway), TCP 9600 and 9643 (backend, plain and TLS), TCP 7350 (Nakama, tests only)
    # Without --api-port, k3d writes host.docker.internal into the kubeconfig on Windows. That name can point to a
    # LAN address that does not accept the connection.
    k3d cluster create $clusterName `
        --api-port "127.0.0.1:6550" `
        --port "7777:7777/udp@loadbalancer" `
        --port "9600:9600@loadbalancer" `
        --port "9643:9643@loadbalancer" `
        --port "7350:7350@loadbalancer" `
        --wait
    Assert-Native "k3d cluster create"
}
else {
    Write-Host "`n1/6 k3d cluster '$clusterName' already exists." -ForegroundColor Green
}

# Use the context of this cluster
kubectl config use-context "k3d-$clusterName" | Out-Null
Assert-Native "kubectl config use-context"
Write-Host "Current context: $((kubectl config current-context).Trim())" -ForegroundColor Green

# 3. Install Agones with Helm
Write-Host "`n2/6 Installing Agones via Helm..." -ForegroundColor Yellow
# Set $env:AGONES_VERSION (for example 1.47.0) to pin the chart version; empty = the newest one.
helm repo add agones https://agones.dev/chart/stable --force-update
if ($LASTEXITCODE -ne 0) { throw "helm repo add agones failed" }
helm repo update agones
if ($LASTEXITCODE -ne 0) { throw "helm repo update agones failed" }

$agonesInstalled = helm list -n agones-system -q
if (-not $agonesInstalled) {
    $versionArgs = @()
    if ($env:AGONES_VERSION) { $versionArgs = @("--version", $env:AGONES_VERSION) }
    # GameServerAllocation is not used, so the allocator and ping are turned off.
    # The allocator is a LoadBalancer on port 443, which collides with the Traefik of k3s on a one-node cluster.
    helm install agones agones/agones @versionArgs `
        --namespace agones-system `
        --create-namespace `
        --set "agones.allocator.install=false" `
        --set "agones.ping.install=false" `
        --wait --timeout 5m
    Assert-Native "helm install agones"
}
else {
    Write-Host "Agones is already installed in agones-system." -ForegroundColor Green
}

# 4. Build the Docker images and import them into k3d
if ($Build) {
    Write-Host "`n3/6 Building Docker images..." -ForegroundColor Yellow
    & "$PSScriptRoot\build-images.ps1"
}

Write-Host "`n4/6 Importing images into k3d cluster..." -ForegroundColor Yellow
k3d image import `
    fomoxa-server:latest `
    fomoxa-directory:latest `
    fomoxa-gateway:latest `
    fomoxa-backend:latest `
    -c $clusterName
Assert-Native "k3d image import"

# 5. Create the namespace and the secrets
Write-Host "`n5/6 Creating namespace and secrets..." -ForegroundColor Yellow
kubectl apply -f "$repoRoot\deploy\k8s\namespace.yaml"
Assert-Native "kubectl apply namespace.yaml"
& "$PSScriptRoot\gen-k8s-secrets.ps1" -Namespace "fomoxa"

# 6. Apply K8s manifests
Write-Host "`n6/6 Apply K8s manifests..." -ForegroundColor Yellow
foreach ($manifest in "postgres", "nakama", "directory", "gateway", "backend", "tls-proxy", "fleet") {
    kubectl apply -f "$repoRoot\deploy\k8s\$manifest.yaml"
    Assert-Native "kubectl apply $manifest.yaml"
}

Write-Host "`nWaiting for services to start..." -ForegroundColor Cyan
foreach ($service in "postgres", "nakama", "directory", "gateway", "backend", "tls-proxy") {
    kubectl rollout status "deployment/$service" -n fomoxa --timeout=300s
    Assert-Native "rollout of $service"
}

Write-Host "Waiting for the game servers..." -ForegroundColor Cyan
$wanted = 1
$usable = 0
for ($attempt = 0; $attempt -lt 90 -and $usable -lt $wanted; $attempt++) {
    if ($attempt -gt 0) { Start-Sleep -Seconds 2 }
    $fleet = kubectl get fleet fomoxa-server -n fomoxa -o json | Out-String | ConvertFrom-Json
    Assert-Native "kubectl get fleet"
    $wanted = [int]$fleet.spec.replicas
    $usable = [int]$fleet.status.readyReplicas + [int]$fleet.status.allocatedReplicas
}

Write-Host "`nChecking GameServers:" -ForegroundColor Cyan
kubectl get gs -n fomoxa
if ($usable -lt $wanted) {
    throw "only $usable of $wanted game servers are ready. See: kubectl get events -n fomoxa --sort-by=.lastTimestamp"
}

Write-Host "`n=== Fomoxa K8s cluster is ready! ===" -ForegroundColor Green

