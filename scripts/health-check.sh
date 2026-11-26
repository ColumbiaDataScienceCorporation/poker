#!/usr/bin/env bash
# Checks health of all running services and infrastructure.
# Usage: ./scripts/health-check.sh
set -uo pipefail

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
PASS=0
FAIL=0

check() {
  local name=$1 url=$2
  if curl -sf "$url" -o /dev/null --connect-timeout 3 2>/dev/null; then
    echo "  ✅  $name"
    ((PASS++))
  else
    echo "  ❌  $name  ($url)"
    ((FAIL++))
  fi
}

check_tcp() {
  local name=$1 host=$2 port=$3
  if nc -z -w 3 "$host" "$port" 2>/dev/null; then
    echo "  ✅  $name"
    ((PASS++))
  else
    echo "  ❌  $name  ($host:$port)"
    ((FAIL++))
  fi
}

echo ""
echo "━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━"
echo "  Poker Platform — Health Check"
echo "━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━"

echo ""
echo "Infrastructure:"
check_tcp "PostgreSQL"  localhost 5432
check_tcp "Redis"       localhost 6379
check_tcp "Kafka"       localhost 9092
check_tcp "MinIO"       localhost 9000
check_tcp "Vault"       localhost 8200

echo ""
echo "Backend Services:"
check "API Gateway    :5000" "http://localhost:5000/health/live"
check "Auth Service   :5001" "http://localhost:5001/health/live"
check "Game Engine    :5002" "http://localhost:5002/health/live"
check "Lobby Service  :5003" "http://localhost:5003/health/live"
check "Player Service :5004" "http://localhost:5004/health/live"
check "Payment Service:5005" "http://localhost:5005/health/live"
check "Simulation     :5006" "http://localhost:5006/health/live"

echo ""
echo "Observability:"
check "Kafka UI       :8090" "http://localhost:8090"
check "Jaeger UI      :16686" "http://localhost:16686"
check "Prometheus     :9090" "http://localhost:9090/-/healthy"
check "Grafana        :3000" "http://localhost:3000/api/health"

echo ""
echo "Frontend:"
check "Web Client     :5173" "http://localhost:5173"

echo ""
echo "━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━"
printf "  Results: %d passed, %d failed\n" "$PASS" "$FAIL"
echo "━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━"
[ $FAIL -eq 0 ] && exit 0 || exit 1
