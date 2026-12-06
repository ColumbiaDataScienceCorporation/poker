import { useEffect, useState } from 'react';
import { useQuery, useMutation, useQueryClient } from '@tanstack/react-query';
import api from '../api/client';

// ── Types ─────────────────────────────────────────────────────────────────────

interface SimMetrics {
  activeTables:       number;
  activeBots:         number;
  handsCompleted:     number;
  handsPerMinute:     number;
  avgActionLatencyMs: number;
}

interface ServiceHealth {
  name: string;
  url:  string;
  port: number;
}

const SERVICES: ServiceHealth[] = [
  { name: 'Auth',       url: '/health/5001', port: 5001 },
  { name: 'GameEngine', url: '/health/5002', port: 5002 },
  { name: 'Lobby',      url: '/health/5003', port: 5003 },
  { name: 'Player',     url: '/health/5004', port: 5004 },
  { name: 'Payment',    url: '/health/5005', port: 5005 },
  { name: 'Simulation', url: '/health/5006', port: 5006 },
];

// ── Admin Dashboard ───────────────────────────────────────────────────────────

const MODE_MAP: Record<string, number> = { SteadyState: 1, Warmup: 0, Spike: 2, Drain: 3, Chaos: 4 };

export function AdminDashboard() {
  const qc = useQueryClient();

  // Simulation config state
  const [simConfig, setSimConfig] = useState({
    tableCount: 20, botsPerTable: 5, speedMultiplier: 1, mode: 'SteadyState',
    fullDayMode: false, fullDayHours: 24,
  });

  // Live metrics polling
  const { data: metrics } = useQuery<SimMetrics>({
    queryKey: ['sim-metrics'],
    queryFn:  () => api.get('/sim/metrics').then(r => r.data), // proxied → :5006
    refetchInterval: 3000,
    retry: false,
  });

  const healthQueries = SERVICES.map(svc => ({
    svc,
    ok: useServiceHealth(svc.url), // proxy rewrites /health/5001 → :500X/health/live
  }));

  // Simulation mutations
  const startSim = useMutation({
    mutationFn: () => api.post('/sim/start', { ...simConfig, mode: MODE_MAP[simConfig.mode] ?? 1 }), // proxied → :5006
    onSuccess:  () => qc.invalidateQueries({ queryKey: ['sim-metrics'] }),
  });
  const stopSim = useMutation({
    mutationFn: () => api.post('/sim/stop'),
    onSuccess:  () => qc.invalidateQueries({ queryKey: ['sim-metrics'] }),
  });
  const switchToSim = useMutation({
    mutationFn: () => api.post('/sim/stop').then(() =>
      api.post('/sim/start', { ...simConfig, mode: MODE_MAP[simConfig.mode] ?? 1, playMode: false })),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['sim-metrics'] }),
  });
  const switchToPlay = useMutation({
    mutationFn: () => api.post('/sim/stop').then(() =>
      api.post('/sim/start', { tableCount: 0, botsPerTable: 0, speedMultiplier: 1, playMode: true })),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['sim-metrics'] }),
  });

  const wallMins = simConfig.fullDayMode
    ? Math.round((simConfig.fullDayHours * 60) / simConfig.speedMultiplier)
    : null;

  const isRunning  = (metrics?.activeTables ?? 0) > 0;
  const isPlayMode = (metrics as any)?.isPlayMode === true;

  return (
    <div style={s.page}>
      <h1 style={s.title}>⚙ Admin Dashboard</h1>

      {/* ── Service Health ─────────────────────────────── */}
      <section style={s.section}>
        <h2 style={s.sectionTitle}>Service Health</h2>
        <div style={s.healthGrid}>
          {healthQueries.map(({ svc, ok }) => (
            <div key={svc.name} style={{ ...s.healthCard, borderColor: ok ? '#27ae60' : '#c0392b' }}>
              <span style={{ color: ok ? '#27ae60' : '#c0392b', fontSize: 18 }}>{ok ? '●' : '●'}</span>
              <span style={s.healthName}>{svc.name}</span>
              <span style={s.healthPort}>:{svc.port}</span>
            </div>
          ))}
        </div>
      </section>

      {/* ── Live Simulation Metrics ────────────────────── */}
      <section style={s.section}>
        <h2 style={s.sectionTitle}>
          Live Metrics
          <span style={{ ...s.badge, background: isRunning ? '#27ae60' : '#555' }}>
            {isRunning ? 'RUNNING' : 'IDLE'}
          </span>
        </h2>
        <div style={s.metricsGrid}>
          <MetricCard label="Active Tables"   value={metrics?.activeTables       ?? 0} />
          <MetricCard label="Active Bots"     value={metrics?.activeBots         ?? 0} />
          <MetricCard label="Hands Completed" value={metrics?.handsCompleted     ?? 0} format="N0" />
          <MetricCard label="Hands / Min"     value={metrics?.handsPerMinute     ?? 0} format="F1" />
          <MetricCard label="Avg Latency"     value={metrics?.avgActionLatencyMs ?? 0} suffix="ms" format="F1" />
        </div>
      </section>

      {/* ── Simulation Controls ────────────────────────── */}
      <section style={s.section}>
        <h2 style={s.sectionTitle}>Simulation Controls</h2>
        <div style={s.controlGrid}>
          <NumberInput label="Tables"           value={simConfig.tableCount}      min={1}  max={5000} onChange={v => setSimConfig(c => ({ ...c, tableCount: v }))} />
          <NumberInput label="Bots / Table"     value={simConfig.botsPerTable}    min={2}  max={9}    onChange={v => setSimConfig(c => ({ ...c, botsPerTable: v }))} />
          <NumberInput label="Speed Multiplier" value={simConfig.speedMultiplier} min={1}  max={100}  onChange={v => setSimConfig(c => ({ ...c, speedMultiplier: v }))} />

          <div style={s.field}>
            <label style={s.label}>Mode</label>
            <select style={s.select} value={simConfig.mode}
              onChange={e => setSimConfig(c => ({ ...c, mode: e.target.value }))}>
              {['SteadyState','Warmup','Spike','Drain','Chaos'].map(m =>
                <option key={m} value={m}>{m}</option>)}
            </select>
          </div>

          <div style={s.field}>
            <label style={s.label}>
              <input type="checkbox" checked={simConfig.fullDayMode}
                onChange={e => setSimConfig(c => ({ ...c, fullDayMode: e.target.checked }))}
                style={{ marginRight: 6 }} />
              Full-Day Mode
            </label>
            {simConfig.fullDayMode && (
              <div style={{ color: '#f1c40f', fontSize: 12, marginTop: 4 }}>
                24h in ~{wallMins} minutes
              </div>
            )}
          </div>
        </div>

        <div style={s.buttonRow}>
          {isPlayMode && (
            <div style={{ color: '#f1c40f', background: 'rgba(241,196,15,0.1)', border: '1px solid #f1c40f',
              borderRadius: 6, padding: '8px 16px', fontSize: 13, flex: 1, textAlign: 'center' as const }}>
              🎮 Play Mode — global simulation controls disabled. Use Practice Tables for bot play.
            </div>
          )}
          {isPlayMode && (
            <button style={{ ...s.btn, background: '#8e44ad' }}
              onClick={() => switchToSim.mutate()} disabled={switchToSim.isPending}>
              {switchToSim.isPending ? 'Switching…' : '🔄 Switch to Simulation Mode'}
            </button>
          )}
          {!isPlayMode && !isRunning && (
            <button style={{ ...s.btn, background: '#27ae60' }}
              onClick={() => startSim.mutate()} disabled={startSim.isPending}>
              {startSim.isPending ? 'Starting…' : '▶ Start Simulation'}
            </button>
          )}
          {!isPlayMode && isRunning && (
            <button style={{ ...s.btn, background: '#c0392b' }}
              onClick={() => stopSim.mutate()} disabled={stopSim.isPending}>
              {stopSim.isPending ? 'Stopping…' : '■ Stop Simulation'}
            </button>
          )}
          {!isPlayMode && isRunning && (
            <button style={{ ...s.btn, background: '#2980b9' }}
              onClick={() => switchToPlay.mutate()} disabled={switchToPlay.isPending}>
              {switchToPlay.isPending ? 'Switching…' : '🎮 Switch to Play Mode'}
            </button>
          )}
        </div>
        {(startSim.isError || stopSim.isError) && (
          <div style={s.error}>⚠ Failed to reach simulation service. Is it running on :5006?</div>
        )}
      </section>

      {/* ── Quick Links ────────────────────────────────── */}
      <section style={s.section}>
        <h2 style={s.sectionTitle}>Observability</h2>
        <div style={s.linkGrid}>
          {[
            { label: 'Grafana',    href: 'http://localhost:3001',  desc: 'Dashboards' },
            { label: 'Prometheus', href: 'http://localhost:9090',  desc: 'Metrics' },
            { label: 'Jaeger',     href: 'http://localhost:16686', desc: 'Traces' },
            { label: 'Kafka UI',   href: 'http://localhost:8090',  desc: 'Topics & Lag' },
            { label: 'MinIO',      href: 'http://localhost:9001',  desc: 'Hand History' },
            { label: 'Vault',      href: 'http://localhost:8200',  desc: 'Secrets' },
          ].map(l => (
            <a key={l.label} href={l.href} target="_blank" rel="noreferrer" style={s.link}>
              <span style={s.linkLabel}>{l.label}</span>
              <span style={s.linkDesc}>{l.desc} ↗</span>
            </a>
          ))}
        </div>
      </section>
    </div>
  );
}

// ── Sub-components ────────────────────────────────────────────────────────────

function MetricCard({ label, value, format = 'N0', suffix = '' }:
  { label: string; value: number; format?: string; suffix?: string }) {
  const formatted = format === 'F1' ? value.toFixed(1) : value.toLocaleString();
  return (
    <div style={s.metricCard}>
      <div style={s.metricValue}>{formatted}{suffix}</div>
      <div style={s.metricLabel}>{label}</div>
    </div>
  );
}

function NumberInput({ label, value, min, max, onChange }:
  { label: string; value: number; min: number; max: number; onChange: (v: number) => void }) {
  return (
    <div style={s.field}>
      <label style={s.label}>{label}</label>
      <input style={s.input} type="number" min={min} max={max} value={value}
        onChange={e => onChange(Number(e.target.value))} />
    </div>
  );
}

function useServiceHealth(url: string): boolean {
  const [ok, setOk] = useState(false);
  useEffect(() => {
    // Use fetch with relative URL so Vite proxy routes it through WSL2
    const relUrl = url.replace(/^https?:\/\/localhost:\d+/, '');
    const check = () => fetch(relUrl, { signal: AbortSignal.timeout(2000) })
      .then(r => setOk(r.ok)).catch(() => setOk(false));
    check();
    const id = setInterval(check, 10_000);
    return () => clearInterval(id);
  }, [url]);
  return ok;
}

// ── Styles ────────────────────────────────────────────────────────────────────

const s = {
  page:        { background: '#0d2137', minHeight: '100vh', padding: 24, color: '#fff' } as const,
  title:       { color: '#f1c40f', fontSize: 28, fontWeight: 800, marginBottom: 24 } as const,
  section:     { background: '#0f2a40', borderRadius: 10, padding: 20, marginBottom: 20, border: '1px solid #1a3a5c' } as const,
  sectionTitle:{ fontSize: 18, fontWeight: 700, marginBottom: 16, display: 'flex', alignItems: 'center', gap: 10 } as const,
  badge:       { fontSize: 11, padding: '3px 8px', borderRadius: 4, fontWeight: 700 } as const,
  healthGrid:  { display: 'flex', flexWrap: 'wrap' as const, gap: 10 },
  healthCard:  { display: 'flex', alignItems: 'center', gap: 8, padding: '8px 14px', borderRadius: 6, border: '1px solid', background: '#0d2137' } as const,
  healthName:  { fontWeight: 600, fontSize: 14 } as const,
  healthPort:  { color: '#7fb3d3', fontSize: 12 } as const,
  metricsGrid: { display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(140px, 1fr))', gap: 12 } as const,
  metricCard:  { background: '#0d2137', borderRadius: 8, padding: '14px 16px', textAlign: 'center' as const },
  metricValue: { fontSize: 26, fontWeight: 800, color: '#f1c40f' } as const,
  metricLabel: { fontSize: 11, color: '#7fb3d3', marginTop: 4 } as const,
  controlGrid: { display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(180px, 1fr))', gap: 12, marginBottom: 16 } as const,
  field:       { display: 'flex', flexDirection: 'column' as const, gap: 4 },
  label:       { fontSize: 12, color: '#7fb3d3' } as const,
  input:       { background: '#0d2137', border: '1px solid #2a5a8c', borderRadius: 6, padding: '8px 10px', color: '#fff', fontSize: 14 } as const,
  select:      { background: '#0d2137', border: '1px solid #2a5a8c', borderRadius: 6, padding: '8px 10px', color: '#fff', fontSize: 14 } as const,
  buttonRow:   { display: 'flex', gap: 12 } as const,
  btn:         { padding: '10px 24px', borderRadius: 6, border: 'none', color: '#fff', fontWeight: 700, fontSize: 14, cursor: 'pointer' } as const,
  error:       { marginTop: 10, color: '#e74c3c', fontSize: 13 } as const,
  linkGrid:    { display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(150px, 1fr))', gap: 10 } as const,
  link:        { background: '#0d2137', borderRadius: 8, padding: '12px 14px', textDecoration: 'none', border: '1px solid #1a3a5c', display: 'flex', flexDirection: 'column' as const, gap: 4 },
  linkLabel:   { color: '#f1c40f', fontWeight: 700, fontSize: 14 } as const,
  linkDesc:    { color: '#7fb3d3', fontSize: 12 } as const,
};
