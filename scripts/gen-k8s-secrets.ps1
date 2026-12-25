param(
    [string]$Namespace = "fomoxa"
)

$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot
$secretRoot = Join-Path $repoRoot "deploy/secrets"

function Publish-Secret {
    param([string]$Name, [string[]]$Source)
    $manifest = kubectl create secret @Source "--namespace=$Namespace" --dry-run=client -o yaml
    if ($LASTEXITCODE -ne 0) { throw "creating the secret $Name failed" }
    $manifest | kubectl apply -f -
    if ($LASTEXITCODE -ne 0) { throw "applying the secret $Name failed" }
}

function Publish-FileSecret {
    param([string]$Name, [System.Collections.Specialized.OrderedDictionary]$Files)
    $source = @("generic", $Name)
    foreach ($key in $Files.Keys) {
        $source += "--from-file=$key=$(Join-Path $secretRoot $Files[$key])"
    }
    Publish-Secret $Name $source
}

# Creates only the keys that are missing.
& (Join-Path $PSScriptRoot "gen-keys.ps1")
if (-not (Test-Path (Join-Path $secretRoot "tls/tls.crt"))) {
    & (Join-Path $PSScriptRoot "gen-tls-cert.ps1")
}

Write-Host "[gen-k8s-secrets] Creating Kubernetes Secrets in namespace '$Namespace'..." -ForegroundColor Cyan

Publish-FileSecret "fomoxa-directory-keys" ([ordered]@{
    backend = "directory/backend"
    pod     = "directory/pod"
    gateway = "directory/gateway"
    admin   = "directory/admin"
    root    = "directory/root"
})

Publish-FileSecret "fomoxa-backend-keys" ([ordered]@{
    backend       = "directory/backend"
    "backend-pod" = "backend-pod"
})

# For the game servers: the key of the directory, and separately the key of the backend.
Publish-FileSecret "fomoxa-pod-key" ([ordered]@{ pod = "directory/pod" })
Publish-FileSecret "fomoxa-backend-pod-key" ([ordered]@{ "backend-pod" = "backend-pod" })

Publish-FileSecret "fomoxa-nakama" ([ordered]@{
    "server-key"       = "nakama/server-key"
    "http-key"         = "nakama/http-key"
    "console-password" = "nakama/console-password"
    "session-key"      = "nakama/session-key"
    "refresh-key"      = "nakama/refresh-key"
    "db-password"      = "nakama/db-password"
})

Publish-Secret "fomoxa-tls" @(
    "tls", "fomoxa-tls",
    "--cert=$(Join-Path $secretRoot 'tls/tls.crt')",
    "--key=$(Join-Path $secretRoot 'tls/tls.key')"
)

Write-Host "[gen-k8s-secrets] Finished creating K8s secrets!" -ForegroundColor Green
