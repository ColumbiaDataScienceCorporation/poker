#!/usr/bin/env bash
# Runs the full-day simulation (24h compressed) and tails metrics in real time.
# Usage: ./scripts/run-simulation.sh [--speed N] [--tables N] [--bots N] [--mode MODE]
#   --speed    SpeedMultiplier (default 24 → 24h in 60 min)
#   --tables   Number of tables (default 50)
#   --bots     Bots per table (default 5)
#   --mode     SteadyState|Warmup|Spike|Drain|Chaos (default SteadyState)
set -euo pipefail

GATEWAY="http://localhost:5000"
SIM_API="http://localhost:5006"
SPEED=24
TABLES=50
BOTS=5
MODE="SteadyState"
FULL_DAY=true

for i in "$@"; do
  case $i in
    --speed=*)  SPEED="${i#*=}" ;;
    --tables=*) TABLES="${i#*=}" ;;
    --bots=*)   BOTS="${i#*=}" ;;
    --mode=*)   MODE="${i#*=}"; FULL_DAY=false ;;
  esac
done

WALL_MINS=$(python3 -c "print(round(24 * 60 / $SPEED, 1))" 2>/dev/null || echo "?")

echo "━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━"
echo "  Poker Platform — Simulation"
echo "━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━"
echo "  Tables:       $TABLES"
echo "  Bots/table:   $BOTS"
echo "  Speed:        ${SPEED}×"
echo "  Mode:         $MODE"
[ "$FULL_DAY" = true ] && echo "  Wall time:    ~${WALL_MINS} minutes (simulating 24h)"
echo ""

# Start simulation
RESP=$(curl -sf -X POST "$SIM_API/api/simulation/start" \
  -H "Content-Type: application/json" \
  -d "{\"tableCount\":$TABLES,\"botsPerTable\":$BOTS,\"speedMultiplier\":$SPEED,\"mode\":\"$MODE\",\"fullDayMode\":$FULL_DAY,\"fullDayHours\":24}" \
  2>/dev/null) || { echo "❌ Failed to start simulation. Is the Simulation Worker running on :5006?"; exit 1; }

echo "✓ Simulation started"
echo ""
echo "Live metrics (Ctrl+C to stop watching, simulation continues):"
echo "━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━"

# Poll metrics every 5 seconds
trap 'echo ""; echo "Stopped watching. Simulation still running."; echo "  Stop: curl -X POST $SIM_API/api/simulation/stop"; exit 0' INT

while true; do
  METRICS=$(curl -sf "$SIM_API/api/simulation/metrics" 2>/dev/null || echo '{}')
  TABLES_ACTIVE=$(echo "$METRICS" | python3 -c "import sys,json; d=json.load(sys.stdin); print(d.get('activeTables',0))" 2>/dev/null || echo "?")
  BOTS_ACTIVE=$(echo "$METRICS"   | python3 -c "import sys,json; d=json.load(sys.stdin); print(d.get('activeBots',0))" 2>/dev/null || echo "?")
  HANDS=$(echo "$METRICS"         | python3 -c "import sys,json; d=json.load(sys.stdin); print(d.get('handsCompleted',0))" 2>/dev/null || echo "?")
  HPM=$(echo "$METRICS"           | python3 -c "import sys,json; d=json.load(sys.stdin); print(round(d.get('handsPerMinute',0),1))" 2>/dev/null || echo "?")
  LATENCY=$(echo "$METRICS"       | python3 -c "import sys,json; d=json.load(sys.stdin); print(round(d.get('avgActionLatencyMs',0),1))" 2>/dev/null || echo "?")

  printf "\r  Tables: %-6s  Bots: %-6s  Hands: %-8s  HPM: %-8s  Latency: %s ms   " \
    "$TABLES_ACTIVE" "$BOTS_ACTIVE" "$HANDS" "$HPM" "$LATENCY"

  sleep 5
done
