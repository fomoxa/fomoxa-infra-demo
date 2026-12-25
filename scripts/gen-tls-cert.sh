#!/usr/bin/env bash
# Creates a self-signed TLS certificate for the TLS proxy in front of the backend (port 9643) and prints its SHA-256 fingerprint for the client to pin.
# In production use a certificate from a public CA (cert-manager / Let's Encrypt) in its place;
# the client then needs no pin (leave Tls Pin Sha256 empty).
#   TLS_HOST=game.example.com ./scripts/gen-tls-cert.sh
set -euo pipefail

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
DIR="$REPO_ROOT/deploy/secrets/tls"
HOST="${TLS_HOST:-fomoxa.local}"
mkdir -p "$DIR"

if [[ -f "$DIR/tls.crt" && "${1:-}" != "-f" ]]; then
    echo "Certificate already exists at $DIR (add -f to regenerate)."
else
    openssl req -x509 -newkey rsa:2048 -nodes -days 730 \
        -keyout "$DIR/tls.key" -out "$DIR/tls.crt" \
        -subj "/CN=$HOST" \
        -addext "subjectAltName=DNS:$HOST,DNS:localhost,IP:127.0.0.1" \
        -addext "extendedKeyUsage=serverAuth" 2>/dev/null
    chmod 600 "$DIR/tls.key"
    echo "Created $DIR/tls.crt and tls.key (CN=$HOST)"
fi

PIN="$(openssl x509 -in "$DIR/tls.crt" -outform DER | openssl dgst -sha256 -hex | awk '{print toupper($NF)}')"
echo "SHA-256 fingerprint (pin): $PIN"
echo "Unity client: -backend:127.0.0.1:9643 -tlspin:$PIN"
