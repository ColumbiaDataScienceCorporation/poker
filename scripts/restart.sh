#!/usr/bin/env bash
# Cleanly shut everything down, clear stale lobby seats, then start fresh in play mode.
# Usage:  ./restart.sh
set -e
cd "$(dirname "$0")/.."  # run from repo root regardless of where the script lives

echo "▶ Stopping all services..."
fuser -k 5000/tcp 5001/tcp 5002/tcp 5003/tcp 5004/tcp 5005/tcp 5006/tcp 5173/tcp 2>/dev/null || true
pkill -f vite 2>/dev/null || true
sleep 1

echo "▶ Clearing stale lobby seats..."
PGPASSWORD=poker_dev_pass psql -U poker -h localhost -d poker_lobby \
  -c 'UPDATE "TableSeats" SET "PlayerId"=NULL,"DisplayName"=NULL,"Stack"=0 WHERE "PlayerId" IS NOT NULL;' \
  2>/dev/null && echo "  DB cleared" || echo "  DB clear skipped (Postgres not running?)"

echo "▶ Starting services in play mode..."
bash start-dev.sh --play > .dev-logs/startup.log 2>&1 &

echo "▶ Waiting for services to become healthy..."
for port in 5002 5003 5006; do
  for i in $(seq 1 30); do
    curl -s "http://localhost:$port/health/live" | grep -q Healthy && break
    sleep 1
  done
  curl -s "http://localhost:$port/health/live" | grep -q Healthy \
    && echo "  :$port OK" \
    || echo "  :$port TIMEOUT — check .dev-logs/startup.log"
done

echo "▶ Starting frontend (Vite)..."
(cd src/frontend/web && nohup pnpm dev --host --port 5173 > /home/jude/poker/.dev-logs/frontend.log 2>&1 & disown)
sleep 4
curl -s -o /dev/null -w "  Frontend :5173 HTTP %{http_code}\n" http://localhost:5173

echo ""
echo "✓ Ready at http://172.31.166.128:5173"
