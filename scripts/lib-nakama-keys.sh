#!/usr/bin/env bash
# Load with `source`. Sets DEFAULT_SERVER_KEY / DEFAULT_HTTP_KEY:
#  - Nakama of the k3d cluster (port 7350 is held by a k3d-* container): reads the keys from the secret fomoxa-nakama
#  - Nakama of docker compose (or the secret cannot be read): defaultkey / defaulthttpkey
# To force the default keys: NAKAMA_USE_DEFAULT_KEYS=1
DEFAULT_SERVER_KEY="defaultkey"
DEFAULT_HTTP_KEY="defaulthttpkey"

if [[ "${NAKAMA_USE_DEFAULT_KEYS:-}" != "1" ]] && command -v kubectl >/dev/null 2>&1; then
    owner=""
    if command -v docker >/dev/null 2>&1; then
        owner="$(docker ps --filter publish=7350 --format '{{.Names}}' 2>/dev/null | head -1 || true)"
    fi
    if [[ -z "$owner" || "$owner" == k3d-* ]]; then
        server_key="$(kubectl --request-timeout=5s get secret fomoxa-nakama -n fomoxa -o jsonpath='{.data.server-key}' 2>/dev/null | base64 -d 2>/dev/null || true)"
        http_key="$(kubectl --request-timeout=5s get secret fomoxa-nakama -n fomoxa -o jsonpath='{.data.http-key}' 2>/dev/null | base64 -d 2>/dev/null || true)"
        if [[ -n "$server_key" && -n "$http_key" ]]; then
            DEFAULT_SERVER_KEY="$server_key"
            DEFAULT_HTTP_KEY="$http_key"
            echo "Using the K8s cluster's dedicated Nakama key (secret fomoxa-nakama)."
        fi
    fi
fi
