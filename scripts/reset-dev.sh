#!/usr/bin/env bash
# Resets the development environment: stops services, wipes databases, restarts.
# Usage: ./scripts/reset-dev.sh [--hard]  (--hard also removes Docker volumes)
set -euo pipefail

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
INFRA="$REPO_ROOT/infra/docker"
HARD=false
[ "${1:-}" = "--hard" ] && HARD=true

echo "⚠️  Resetting Poker Platform dev environment..."
[ "$HARD" = true ] && echo "    --hard: Docker volumes will be deleted"

# Stop everything
"$REPO_ROOT/scripts/stop-dev.sh" --keep-infra 2>/dev/null || true

echo ""
echo "Resetting databases..."
docker exec poker_postgres psql -U poker -c "
  DROP DATABASE IF EXISTS poker_auth;
  DROP DATABASE IF EXISTS poker_lobby;
  DROP DATABASE IF EXISTS poker_player;
  DROP DATABASE IF EXISTS poker_payment;
  CREATE DATABASE poker_auth;
  CREATE DATABASE poker_lobby;
  CREATE DATABASE poker_player;
  CREATE DATABASE poker_payment;" 2>&1 | tail -3
echo "  ✓ Databases recreated"

echo "Flushing Redis..."
docker exec poker_redis redis-cli FLUSHALL > /dev/null
echo "  ✓ Redis flushed"

if $HARD; then
  echo "Removing Docker volumes..."
  docker compose -f "$INFRA/docker-compose.yml" down -v
  docker compose -f "$INFRA/docker-compose.yml" up -d --wait
  echo "  ✓ Volumes removed and infrastructure restarted"
fi

rm -f "$REPO_ROOT/.dev-logs"/*.log 2>/dev/null || true
echo "  ✓ Log files cleared"

echo ""
echo "Reset complete. Run './scripts/start-dev.sh' to restart."
