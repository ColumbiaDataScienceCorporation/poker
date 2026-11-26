#!/usr/bin/env bash
# Stops all backend service processes and Docker infrastructure.
# Usage: ./scripts/stop-dev.sh [--infra-only] [--keep-infra]
set -euo pipefail

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
INFRA="$REPO_ROOT/infra/docker"
INFRA_ONLY=false
KEEP_INFRA=false

for arg in "$@"; do
  case $arg in
    --infra-only)  INFRA_ONLY=true ;;
    --keep-infra)  KEEP_INFRA=true ;;
  esac
done

echo "Stopping Poker Platform..."

# Kill .NET service processes by port
if ! $INFRA_ONLY; then
  for port in 5000 5001 5002 5003 5004 5005 5006 5007; do
    pid=$(lsof -ti tcp:$port 2>/dev/null || true)
    if [ -n "$pid" ]; then
      kill "$pid" 2>/dev/null && echo "  ✓ Stopped service on :$port (PID $pid)"
    fi
  done

  # Kill pnpm dev (port 5173)
  pid=$(lsof -ti tcp:5173 2>/dev/null || true)
  if [ -n "$pid" ]; then
    kill "$pid" 2>/dev/null && echo "  ✓ Stopped frontend on :5173"
  fi
fi

# Stop Docker Compose
if ! $KEEP_INFRA; then
  docker compose -f "$INFRA/docker-compose.yml" down 2>&1 | tail -3
  echo "  ✓ Infrastructure stopped"
fi

echo "Done."
