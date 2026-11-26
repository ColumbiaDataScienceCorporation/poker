// Load test A: Full-Day Simulation (24h compressed)
// Run: k6 run tests/load/full-day-simulation.js --env SPEED=24
// Prerequisite: stack running (./scripts/start-dev.sh), tables seeded
import http from 'k6/http';
import { check, sleep } from 'k6';
import { Counter, Trend, Gauge } from 'k6/metrics';

const SIM_API = __ENV.SIM_URL  || 'http://localhost:5006';
const TABLES  = parseInt(__ENV.TABLES || '50');
const BOTS    = parseInt(__ENV.BOTS   || '5');
const SPEED   = parseFloat(__ENV.SPEED || '24');   // 24× = 24h in 60 min

const integrityViolations = new Counter('integrity_violations');
const handsGauge          = new Gauge('hands_completed');
const latencyGauge        = new Gauge('avg_latency_ms');

export const options = {
  scenarios: {
    full_day: {
      executor:  'shared-iterations',
      vus:        1,
      iterations: 1,
      maxDuration: `${Math.ceil(24 * 60 / SPEED) + 5}m`,
    },
  },
  thresholds: {
    'integrity_violations': ['count==0'],
    'avg_latency_ms':       ['value<500'],
  },
};

export default function() {
  const startResp = http.post(`${SIM_API}/api/simulation/start`, JSON.stringify({
    tableCount: TABLES, botsPerTable: BOTS, speedMultiplier: SPEED,
    mode: 'SteadyState', fullDayMode: true, fullDayHours: 24,
  }), { headers: { 'Content-Type': 'application/json' } });

  check(startResp, { 'simulation started': r => r.status === 200 });
  if (startResp.status !== 200) return;

  const wallMs  = (24 * 60 * 60 * 1000) / SPEED;
  const endTime = Date.now() + wallMs;

  console.log(`Full-day simulation: ${TABLES} tables, ${SPEED}×, running for ~${Math.round(wallMs / 60000)} min`);

  while (Date.now() < endTime) {
    sleep(10);  // poll every 10s
    const m = http.get(`${SIM_API}/api/simulation/metrics`);
    if (m.status !== 200) continue;

    const metrics = JSON.parse(m.body);
    handsGauge.add(metrics.handsCompleted   || 0);
    latencyGauge.add(metrics.avgActionLatencyMs || 0);

    // Any integrity violation logged = test failure
    if (metrics.integrityViolations && metrics.integrityViolations > 0)
      integrityViolations.add(metrics.integrityViolations);

    check(m, {
      'tables active':          () => (metrics.activeTables || 0) > 0,
      'latency under threshold':() => (metrics.avgActionLatencyMs || 0) < 500,
    });
  }

  // Stop and verify final metrics
  http.post(`${SIM_API}/api/simulation/stop`);
  const finalMetrics = JSON.parse(http.get(`${SIM_API}/api/simulation/metrics`).body || '{}');
  const minExpected  = TABLES * 10; // at least 10 hands per table

  check(null, {
    'minimum hands completed': () => (finalMetrics.handsCompleted || 0) >= minExpected,
    'no integrity violations': () => (finalMetrics.integrityViolations || 0) === 0,
  });

  console.log(`Full-day complete. Hands: ${finalMetrics.handsCompleted}, Latency: ${finalMetrics.avgActionLatencyMs}ms`);
}
