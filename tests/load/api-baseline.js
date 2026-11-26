// Load test 4.1: Baseline API throughput
// Target: P99 < 150ms, error rate < 0.1%, > 2,000 req/s
// Run: k6 run tests/load/api-baseline.js
import http from 'k6/http';
import { check, sleep } from 'k6';
import { Rate, Trend } from 'k6/metrics';

const errorRate   = new Rate('error_rate');
const loginTrend  = new Trend('login_latency_ms');
const lobbyTrend  = new Trend('lobby_latency_ms');

const BASE = __ENV.BASE_URL || 'http://localhost:5000';

// Pre-register a test user once before the load test
const TEST_EMAIL    = 'loadtest@poker.local';
const TEST_PASSWORD = 'Password1!';
let   accessToken   = '';

export const options = {
  stages: [
    { duration: '30s', target: 100  },  // ramp up
    { duration: '60s', target: 1000 },  // steady state
    { duration: '30s', target: 0    },  // ramp down
  ],
  thresholds: {
    'http_req_duration{scenario:default}': ['p(99)<150'],
    'error_rate': ['rate<0.001'],
  },
};

export function setup() {
  const reg = http.post(`${BASE}/api/auth/register`, JSON.stringify({
    username: 'loadtest', email: TEST_EMAIL, password: TEST_PASSWORD, displayName: 'Load Tester'
  }), { headers: { 'Content-Type': 'application/json' } });

  const login = http.post(`${BASE}/api/auth/login`, JSON.stringify({
    email: TEST_EMAIL, password: TEST_PASSWORD
  }), { headers: { 'Content-Type': 'application/json' } });

  if (login.status === 200) {
    return { token: JSON.parse(login.body).accessToken };
  }
  return { token: '' };
}

export default function(data) {
  const headers = {
    'Content-Type': 'application/json',
    'Authorization': `Bearer ${data.token}`,
  };

  // Login endpoint
  const loginResp = http.post(`${BASE}/api/auth/login`,
    JSON.stringify({ email: TEST_EMAIL, password: TEST_PASSWORD }),
    { headers: { 'Content-Type': 'application/json' } });
  loginTrend.add(loginResp.timings.duration);
  errorRate.add(loginResp.status >= 400);
  check(loginResp, { 'login 200': r => r.status === 200 });

  // Lobby tables
  const lobbyResp = http.get(`${BASE}/api/lobby/tables`, { headers });
  lobbyTrend.add(lobbyResp.timings.duration);
  errorRate.add(lobbyResp.status >= 400);
  check(lobbyResp, { 'lobby 200': r => r.status === 200 });

  sleep(0.1);
}
