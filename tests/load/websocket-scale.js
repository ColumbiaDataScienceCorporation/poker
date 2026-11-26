// Load test 4.2: WebSocket (SignalR) concurrency
// Target: 50,000 concurrent WS connections, P99 delivery < 150ms, reconnect < 3s
// Run: k6 run tests/load/websocket-scale.js
import ws from 'k6/ws';
import { check, sleep } from 'k6';
import { Counter, Trend } from 'k6/metrics';
import http from 'k6/http';

const BASE     = __ENV.BASE_URL      || 'http://localhost:5000';
const HUB_URL  = __ENV.HUB_URL       || 'ws://localhost:5002/hubs/table';
const TARGET   = parseInt(__ENV.VUS  || '500');   // 500 for local dev, 50000 for prod

const msgReceived = new Counter('ws_messages_received');
const connectTime = new Trend('ws_connect_time_ms');

export const options = {
  scenarios: {
    websocket_load: {
      executor:        'ramping-vus',
      startVUs:        10,
      stages: [
        { duration: '30s', target: TARGET },
        { duration: '60s', target: TARGET },
        { duration: '15s', target: 0 },
      ],
    },
  },
  thresholds: {
    'ws_connect_time_ms': ['p(95)<500'],
  },
};

export function setup() {
  const reg = http.post(`${BASE}/api/auth/register`, JSON.stringify({
    username: `wsload_${Date.now()}`, email: `wsload_${Date.now()}@test.com`,
    password: 'Password1!', displayName: 'WS Load'
  }), { headers: { 'Content-Type': 'application/json' } });
  const login = http.post(`${BASE}/api/auth/login`, JSON.stringify({
    email: `wsload_${Date.now()}@test.com`, password: 'Password1!'
  }), { headers: { 'Content-Type': 'application/json' } });
  return login.status === 200 ? { token: JSON.parse(login.body).accessToken } : { token: '' };
}

export default function(data) {
  const tableId = `00000000-0000-0000-0000-${String(__VU).padStart(12, '0')}`;
  const start   = Date.now();

  const res = ws.connect(`${HUB_URL}?access_token=${data.token}`, {}, function(socket) {
    socket.on('open', () => {
      connectTime.add(Date.now() - start);
      socket.send(JSON.stringify({ protocol: 'json', version: 1 }) + String.fromCharCode(30));
      socket.send(JSON.stringify({ type: 1, target: 'JoinTable', arguments: [tableId] }) + String.fromCharCode(30));
    });
    socket.on('message', (data) => { msgReceived.add(1); });
    socket.on('error', (e)    => console.error('WS error:', e));
    socket.setTimeout(() => socket.close(), 90_000);
  });

  check(res, { 'ws connected': r => r && r.status === 101 });
}
