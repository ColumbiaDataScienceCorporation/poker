#!/usr/bin/env bash
# Seeds the lobby with ring game tables for local development and testing.
# Usage: ./scripts/seed-tables.sh [--count N] [--token ADMIN_JWT]
set -euo pipefail

GATEWAY="http://localhost:5000"
COUNT=20
TOKEN="${ADMIN_TOKEN:-}"

for i in "$@"; do
  case $i in
    --count=*) COUNT="${i#*=}" ;;
    --token=*) TOKEN="${i#*=}" ;;
  esac
done

if [ -z "$TOKEN" ]; then
  echo "Logging in as admin to get token..."
  RESP=$(curl -sf -X POST "$GATEWAY/api/auth/login" \
    -H "Content-Type: application/json" \
    -d '{"email":"admin@poker.local","password":"Admin1234!"}' 2>/dev/null) || true

  if [ -z "$RESP" ]; then
    echo "  Auth service not running or admin not seeded. Seed admin first:"
    echo "    curl -X POST $GATEWAY/api/auth/register -H 'Content-Type: application/json' \\"
    echo "      -d '{\"username\":\"admin\",\"email\":\"admin@poker.local\",\"password\":\"Admin1234!\",\"displayName\":\"Admin\"}'"
    exit 1
  fi
  TOKEN=$(echo "$RESP" | python3 -c "import sys,json; print(json.load(sys.stdin)['accessToken'])")
fi

echo "Seeding $COUNT tables..."

declare -a BLINDS=("10/20" "25/50" "50/100" "100/200" "250/500" "500/1000")
declare -a NAMES=("Beginner" "Low Stakes" "Mid Stakes" "High Stakes" "VIP" "Nosebleed")

for i in $(seq 1 $COUNT); do
  idx=$(( (i - 1) % 6 ))
  IFS='/' read -r sb bb <<< "${BLINDS[$idx]}"
  name="${NAMES[$idx]} #$i"
  min_buyin=$(( bb * 20 * 100 ))
  max_buyin=$(( bb * 100 * 100 ))

  RESP=$(curl -sf -X POST "$GATEWAY/api/lobby/tables" \
    -H "Content-Type: application/json" \
    -H "Authorization: Bearer $TOKEN" \
    -d "{\"name\":\"$name\",\"tableType\":\"Ring\",\"smallBlind\":$(( sb * 100 )),\"bigBlind\":$(( bb * 100 )),\"minBuyIn\":$min_buyin,\"maxBuyIn\":$max_buyin,\"maxSeats\":6}" \
    2>/dev/null) || { echo "  ⚠ Failed to create table $i"; continue; }

  echo "  ✓ $name  (\$$sb/\$$bb)"
done

echo ""
echo "Done. $COUNT tables created."
