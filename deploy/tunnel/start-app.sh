#!/usr/bin/env bash
# The quick tunnel's address is only known once cloudflared is up, and it becomes the OIDC
# issuer, so read it from cloudflared before starting the app.
set -euo pipefail

if [ -z "${Oidc__Authority:-}" ]; then
  host=""
  for _ in $(seq 1 60); do
    host=$( (exec 3<>/dev/tcp/cloudflared/2000 \
      && printf 'GET /quicktunnel HTTP/1.0\r\nHost: cloudflared\r\n\r\n' >&3 \
      && cat <&3) 2>/dev/null | grep -o '"hostname":"[^"]*"' | cut -d'"' -f4 || true)
    [ -n "$host" ] && break
    sleep 2
  done
  if [ -z "$host" ]; then
    echo "Alamat tunnel belum tersedia dari cloudflared; cek: docker compose logs cloudflared" >&2
    exit 1
  fi
  export Oidc__Authority="https://$host"
fi

echo "=============================================================="
echo " SSO bisa dibuka di: $Oidc__Authority"
echo "=============================================================="
exec dotnet Server.dll
