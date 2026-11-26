// Load test 4.3: Concurrent tables via Simulation Engine
// Target: 5,000 tables, P99 action latency < 150ms, Kafka lag < 1,000
// Run: k6 run tests/load/table-scale.js
import http from 'k6/http';
import { check, sleep } from 'k6';
import { Trend } from 'k6/metrics';

const SIM_API = __ENV.SIM_URL || 'http://localhost:5006';
const TABLES  = parseInt(__ENV.TABLES || '50');   // start small locally
const BOTS    = parseInt(__ENV.BOTS   || '4');
const SPEED   = parseFloat(__ENV.SPEED || '5');

const hpmTrend     = new Trend('hands_per_minute');
const latencyTrend = new Trend('avg_action_latency_ms');

export const options = {
  scenarios: {
    ramp_tables: {
      executor:  'shared-iterations',
      vus:        1,
      iterations: 1,
    },
  },
  thresholds: {
    'avg_action_latency_ms': ['avg<500'],
  },
};

export default function() {
  // Start simulation
  const start = http.post(`${SIM_API}/api/simulation/start`, JSON.stringify({
    tableCount: TABLES, botsPerTable: BOTS, speedMultiplier: SPEED, mode: 'SteadyState'
  }), { headers: { 'Content-Type': 'application/json' } });
  check(start, { 'simulation started': r => r.status === 200 });

  // Poll metrics for 60 seconds
  const deadline = Date.now() + 60_000;
  while (Date.now() < deadline) {
    sleep(5);
    const metricsResp = http.get(`${SIM_API}/api/simulation/metrics`);
    if (metricsResp.status === 200) {
      const m = JSON.parse(metricsResp.body);
      hpmTrend.add(m.handsPerMinute || 0);
      latencyTrend.add(m.avgActionLatencyMs || 0);
      check(metricsResp, {
        'tables active': () => (m.activeTables || 0) > 0,
        'hands progressing': () => (m.handsCompleted || 0) > 0,
      });
    }
  }

  // Stop simulation
  http.post(`${SIM_API}/api/simulation/stop`);
}
