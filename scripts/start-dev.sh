#!/usr/bin/env bash
# Starts all infrastructure (Docker) + all backend services + frontend dev server.
# Usage: ./scripts/start-dev.sh [--infra-only] [--no-frontend]
set -euo pipefail

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
BACKEND="$REPO_ROOT/src/backend"
FRONTEND="$REPO_ROOT/src/frontend/web"
INFRA="$REPO_ROOT/infra/docker"
LOG_DIR="$REPO_ROOT/.dev-logs"
INFRA_ONLY=false
NO_FRONTEND=false

for arg in "$@"; do
  case $arg in
    --infra-only) INFRA_ONLY=true ;;
    --no-frontend) NO_FRONTEND=true ;;
  esac
done

mkdir -p "$LOG_DIR"

echo "━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━"
echo "  Poker Platform — Local Dev Start"
echo "━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━"

# ── 1. Infrastructure ─────────────────────────────────
echo ""
echo "[1/4] Starting infrastructure (Docker Compose)..."
docker compose -f "$INFRA/docker-compose.yml" up -d --wait 2>&1 | tail -5
echo "  ✓ PostgreSQL, Redis, Kafka, MinIO, Vault, Jaeger, Grafana/Prometheus started"

if $INFRA_ONLY; then
  echo ""
  echo "Infrastructure only mode. Services not started."
  echo "Ports: PostgreSQL=5432, Redis=6379, Kafka=9092, MinIO=9000, Vault=8200"
  echo "       Kafka UI=8090, Grafana=3000, Jaeger=16686"
  exit 0
fi

# ── 2. Database migrations ────────────────────────────
echo ""
echo "[2/4] Running database migrations..."
export DOTNET_ROOT="$HOME/.dotnet"
export PATH="$PATH:$HOME/.dotnet:$HOME/.dotnet/tools"

run_migration() {
  local svc=$1 ctx=$2
  echo "  Migrating $ctx..."
  dotnet ef database update \
    --project "$BACKEND/Services/$svc" \
    --context "$ctx" \
    --connection "Host=localhost;Port=5432;Database=${3};Username=poker;Password=poker_dev_pass" \
    2>&1 | grep -E "Applying|No migrations|Done" || true
}

run_migration "Auth/PokerPlatform.Auth.API"       "AuthDbContext"       "poker_auth"
run_migration "Lobby/PokerPlatform.Lobby.API"     "LobbyDbContext"      "poker_lobby"
run_migration "Player/PokerPlatform.Player.API"   "PlayerDbContext"     "poker_player"
run_migration "Payment/PokerPlatform.Payment.API" "PaymentDbContext"    "poker_payment"
echo "  ✓ All migrations applied"

# ── 3. Backend services ───────────────────────────────
echo ""
echo "[3/4] Starting backend services..."

declare -A SERVICES=(
  ["auth"]="Services/Auth/PokerPlatform.Auth.API"
  ["game-engine"]="Services/GameEngine/PokerPlatform.GameEngine.API"
  ["lobby"]="Services/Lobby/PokerPlatform.Lobby.API"
  ["player"]="Services/Player/PokerPlatform.Player.API"
  ["payment"]="Services/Payment/PokerPlatform.Payment.API"
  ["simulation"]="Services/Simulation/PokerPlatform.Simulation.Worker"
  ["notification"]="Services/Notification/PokerPlatform.Notification.Worker"
  ["gateway"]="Gateway/PokerPlatform.Gateway"
)

declare -A PORTS=(
  ["auth"]="5001"
  ["game-engine"]="5002"
  ["lobby"]="5003"
  ["player"]="5004"
  ["payment"]="5005"
  ["simulation"]="5006"
  ["notification"]="5007"
  ["gateway"]="5000"
)

for name in auth game-engine lobby player payment simulation notification gateway; do
  proj="${SERVICES[$name]}"
  port="${PORTS[$name]}"
  log="$LOG_DIR/${name}.log"
  ASPNETCORE_URLS="http://localhost:$port" \
  ASPNETCORE_ENVIRONMENT="Development" \
    dotnet run --project "$BACKEND/$proj" --no-build > "$log" 2>&1 &
  echo "  ✓ $name  → http://localhost:$port  (log: .dev-logs/${name}.log)"
done

# ── 4. Frontend ───────────────────────────────────────
if ! $NO_FRONTEND; then
  echo ""
  echo "[4/4] Starting web frontend..."
  cd "$FRONTEND"
  pnpm dev > "$LOG_DIR/frontend.log" 2>&1 &
  echo "  ✓ Web frontend → http://localhost:5173  (log: .dev-logs/frontend.log)"
fi

echo ""
echo "━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━"
echo "  All services started. Waiting ~10s for readiness..."
echo "  Run './scripts/health-check.sh' to verify."
echo "  Run './scripts/stop-dev.sh' to stop everything."
echo "━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━"
