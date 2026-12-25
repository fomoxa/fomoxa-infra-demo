# Creates a self-signed TLS certificate for the TLS proxy in front of the backend (port 9643) and prints its SHA-256 fingerprint for the client to pin.
# Uses openssl from PATH, or the one bundled with Git for Windows. In production use a certificate from a public CA.
param(
    [string]$HostName = "fomoxa.local",
    [switch]$Force
)

$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot
$dir = Join-Path $repoRoot "deploy/secrets/tls"
New-Item -ItemType Directory -Force -Path $dir | Out-Null

$openssl = (Get-Command openssl -ErrorAction SilentlyContinue).Source
if (-not $openssl) {
    $git = (Get-Command git -ErrorAction SilentlyContinue).Source
    if ($git) {
        $bundled = Join-Path (Split-Path -Parent (Split-Path -Parent $git)) "usr\bin\openssl.exe"
        if (Test-Path $bundled) { $openssl = $bundled }
    }
}
if (-not $openssl) {
    throw "openssl not found. Install Git for Windows (it includes openssl), or run scripts/gen-tls-cert.sh in WSL."
}

$crt = Join-Path $dir "tls.crt"
$key = Join-Path $dir "tls.key"
if ((Test-Path $crt) -and -not $Force) {
    Write-Host "Certificate already exists at $dir (add -Force to regenerate)."
}
else {
    $ErrorActionPreference = "Continue"
    & $openssl req -x509 -newkey rsa:2048 -nodes -days 730 -keyout $key -out $crt `
        -subj "/CN=$HostName" `
        -addext "subjectAltName=DNS:$HostName,DNS:localhost,IP:127.0.0.1" `
        -addext "extendedKeyUsage=serverAuth" 2>$null
    $ErrorActionPreference = "Stop"
    if ($LASTEXITCODE -ne 0) { throw "openssl failed" }
    Write-Host "Created $crt and $key (CN=$HostName)"
}

$bytes = [Convert]::FromBase64String(((Get-Content $crt -Raw) -replace "-----[A-Z ]+-----", "" -replace "\s", ""))
$sha256 = [Security.Cryptography.SHA256]::Create()
$pin = ([BitConverter]::ToString($sha256.ComputeHash($bytes))) -replace "-", ""
Write-Host "SHA-256 fingerprint (pin): $pin"
Write-Host "Unity client: -backend:127.0.0.1:9643 -tlspin:$pin"
