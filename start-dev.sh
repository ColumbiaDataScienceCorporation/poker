#!/usr/bin/env bash
# Usage:
#   ./start-dev.sh           — benchmark mode: 10 tables, 4 bots, 10× speed
#   ./start-dev.sh --play    — play mode: 5 tables, 2 bots, 1× speed (3 open seats per table)
set -e
cd "$(dirname "$0")"

PLAY_MODE=false
[[ "${1:-}" == "--play" ]] && PLAY_MODE=true

LOGS=".dev-logs"
mkdir -p "$LOGS"
BASE="src/backend"

echo "▶ Starting infrastructure..."
cd infra/docker && docker compose up -d 2>&1 | grep -E "Start|Error" || true
cd - >/dev/null

# Wait for Redis and Kafka
for i in $(seq 1 30); do
  docker exec poker_redis redis-cli ping &>/dev/null && break
  sleep 1
done
echo "  Redis OK"

echo "▶ Starting backend services..."

(cd $BASE/Gateway/PokerPlatform.Gateway/bin/Release/net11.0 &&
  ASPNETCORE_URLS="http://0.0.0.0:5000" ASPNETCORE_ENVIRONMENT=Development \
  nohup ./PokerPlatform.Gateway > /home/jude/poker/$LOGS/gateway.log 2>&1 & disown)

(cd $BASE/Services/Auth/PokerPlatform.Auth.API/bin/Release/net11.0 &&
  ASPNETCORE_URLS="http://0.0.0.0:5001" ASPNETCORE_ENVIRONMENT=Development \
  nohup ./PokerPlatform.Auth.API > /home/jude/poker/$LOGS/auth.log 2>&1 & disown)

(cd $BASE/Services/GameEngine/PokerPlatform.GameEngine.API/bin/Release/net11.0 &&
  ASPNETCORE_URLS="http://0.0.0.0:5002" ASPNETCORE_ENVIRONMENT=Development \
  nohup ./PokerPlatform.GameEngine.API > /home/jude/poker/$LOGS/gameengine.log 2>&1 & disown)

(cd $BASE/Services/Lobby/PokerPlatform.Lobby.API/bin/Release/net11.0 &&
  ASPNETCORE_URLS="http://0.0.0.0:5003" ASPNETCORE_ENVIRONMENT=Development \
  nohup ./PokerPlatform.Lobby.API > /home/jude/poker/$LOGS/lobby.log 2>&1 & disown)

(cd $BASE/Services/Player/PokerPlatform.Player.API/bin/Release/net11.0 &&
  ASPNETCORE_URLS="http://0.0.0.0:5004" ASPNETCORE_ENVIRONMENT=Development \
  nohup ./PokerPlatform.Player.API > /home/jude/poker/$LOGS/player.log 2>&1 & disown)

(cd $BASE/Services/Payment/PokerPlatform.Payment.API/bin/Release/net11.0 &&
  ASPNETCORE_URLS="http://0.0.0.0:5005" ASPNETCORE_ENVIRONMENT=Development \
  nohup ./PokerPlatform.Payment.API > /home/jude/poker/$LOGS/payment.log 2>&1 & disown)

(cd $BASE/Services/Simulation/PokerPlatform.Simulation.Worker/bin/Release/net11.0 &&
  ASPNETCORE_URLS="http://0.0.0.0:5006" ASPNETCORE_ENVIRONMENT=Development \
  nohup ./PokerPlatform.Simulation.Worker > /home/jude/poker/$LOGS/simulation.log 2>&1 & disown)

echo "  Waiting for services to bind..."
sleep 15

# Check all ports
MISSING=""
for port in 5000 5001 5002 5003 5004 5005 5006; do
  ss -tlnp | grep -q ":$port " || MISSING="$MISSING :$port"
done
[ -z "$MISSING" ] && echo "  All services up ✓" || echo "  MISSING ports: $MISSING"

echo "▶ Starting frontend..."
pkill -f vite 2>/dev/null || true
(cd src/frontend/web && nohup pnpm dev --host --port 5173 --bypass-lock > /home/jude/poker/$LOGS/frontend.log 2>&1 & disown)
sleep 3

echo "▶ Clearing stale bot lobby seats..."
PGPASSWORD=poker_dev_pass psql -h localhost -U poker -d poker_lobby \
  -c "UPDATE \"TableSeats\" SET \"PlayerId\"=NULL, \"DisplayName\"=NULL, \"Stack\"=0 WHERE \"DisplayName\" LIKE 'Bot_%';" \
  2>/dev/null | grep UPDATE || echo "  (none)"

echo "▶ Clearing stale Redis leaderboard..."
docker exec poker_redis redis-cli DEL leaderboard:HandsPlayed leaderboard:TotalProfit leaderboard:WinRateBb100 >/dev/null

if $PLAY_MODE; then
  SIM_TABLES=0; SIM_BOTS=0; SIM_SPEED=1
  echo "▶ Starting in PLAY mode (no global bots — use 'Create Practice Table' for bot practice)..."
  sleep 5
  curl -s -X POST http://localhost:5006/api/simulation/start \
    -H "Content-Type: application/json" \
    -d "{\"tableCount\":0,\"botsPerTable\":0,\"speedMultiplier\":1,\"playMode\":true}" | \
    python3 -c "import sys,json; d=json.load(sys.stdin); print('  Simulation (play mode):', d.get('status','ERROR'))"
else
  SIM_TABLES=10; SIM_BOTS=4; SIM_SPEED=10
  echo "▶ Starting simulation in BENCHMARK mode (${SIM_TABLES} tables × ${SIM_BOTS} bots × ${SIM_SPEED}× speed)..."
  sleep 5
  curl -s -X POST http://localhost:5006/api/simulation/start \
    -H "Content-Type: application/json" \
    -d "{\"tableCount\":${SIM_TABLES},\"botsPerTable\":${SIM_BOTS},\"speedMultiplier\":${SIM_SPEED}}" | \
    python3 -c "import sys,json; d=json.load(sys.stdin); print('  Simulation:', d.get('status','ERROR'))"
fi

WSL_IP=$(ip addr show eth0 2>/dev/null | grep "inet " | awk '{print $2}' | cut -d/ -f1)
echo ""
echo "════════════════════════════════════════"
echo "  Caesars Poker running!"
if $PLAY_MODE; then
  echo "  Mode: PLAY (no bots on regular tables — create a Practice Table to play vs bots)"
else
  echo "  Mode: BENCHMARK (10× speed, spectate only)"
fi
echo "  Browser: http://${WSL_IP:-localhost}:5173"
echo "════════════════════════════════════════"
