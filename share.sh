#!/usr/bin/env bash
# Shares DocuBeacon on a temporary public link, open only to the email addresses you list.
# The app and the models keep running on this computer. Press Ctrl+C to stop sharing.
#
# Usage: ./share.sh you@example.com friend@example.com
set -euo pipefail
cd "$(dirname "$0")"

port="${PORT:-5290}" # Not 5190, so a shared copy never exposes documents loaded in your own copy.
url="http://127.0.0.1:$port"
ollama="${Ollama__Endpoint:-http://localhost:11434}"

fail() { echo "Error: $*" >&2; exit 1; }

[ $# -gt 0 ] || fail "list who may open the link, for example: ./share.sh you@example.com"
allowed=()
for email in "$@"; do
  case "$email" in
    ?*@?*.?*) allowed+=(--allowed-mail "$email") ;;
    *) fail "\"$email\" is not an email address." ;;
  esac
done

command -v dotnet >/dev/null || fail "the .NET 10 SDK is not installed."
command -v cloudflared >/dev/null || fail "cloudflared is not installed. Run: brew install cloudflared"
# Without this option the link would be open to everyone.
cloudflared tunnel --help | grep -- --allowed-mail >/dev/null || fail "cloudflared is too old. Run: brew upgrade cloudflared"
curl -fsS -m 5 "$ollama/api/tags" >/dev/null 2>&1 || fail "Ollama is not running. Open the Ollama app and try again."
! curl -s -m 2 -o /dev/null "$url" || fail "port $port is already in use."

echo "Building..."
dotnet build DocuBeacon.Api.csproj -c Release --nologo -v quiet

# Production mode keeps Swagger and detailed errors off the shared link.
ASPNETCORE_ENVIRONMENT=Production dotnet bin/Release/net10.0/DocuBeacon.Api.dll --urls "$url" &
app=$!
trap 'kill "$app" 2>/dev/null || true' EXIT

for _ in $(seq 30); do
  curl -fs -m 2 -o /dev/null "$url" && break
  kill -0 "$app" 2>/dev/null || fail "DocuBeacon stopped while starting."
  sleep 1
done
curl -fs -m 2 -o /dev/null "$url" || fail "DocuBeacon did not start."

# On a Mac, stop it from sleeping while the link is up.
if command -v caffeinate >/dev/null; then caffeinate -i -w "$app" & fi

echo "Sharing with: $*"
echo "Look for the https://....trycloudflare.com link below. Press Ctrl+C to stop."
cloudflared tunnel --url "$url" "${allowed[@]}"
