import { useQuery } from '@tanstack/react-query';
import { useNavigate } from 'react-router-dom';
import api, { lobbyApi } from '../api/client';

export function LobbyPage() {
  const navigate = useNavigate();

  const { data: simMetrics } = useQuery<any>({
    queryKey: ['sim-metrics-lobby'],
    queryFn:  () => api.get('/sim/metrics').then(r => r.data),
    refetchInterval: 5000, retry: false,
  });
  const isPlayMode = simMetrics?.isPlayMode === true;

  const { data, isLoading } = useQuery({
    queryKey: ['lobby-tables'],
    queryFn:  () => lobbyApi.getTables({ availableOnly: false }).then(r => r.data),
    refetchInterval: 2000
  });

  if (isLoading) return <div style={s.loading}>Loading lobby…</div>;

  const tables = data ?? [];
  const realTables     = tables.filter((t: any) => t.tableType !== 'Practice');
  const practiceTables = tables.filter((t: any) => t.tableType === 'Practice');

  return (
    <div style={s.container}>

      {/* Show banner only in simulation mode (global bots running) */}
      {!isPlayMode && (
        <div style={s.simBanner}>
          ⚡ Simulation Mode — tables are populated with bots. Use 🎯 Practice for a personal table.
        </div>
      )}

      {/* Regular tables */}
      <h2 style={s.sectionTitle}>Ring Tables</h2>
      <div style={s.grid}>
        {realTables.map((t: any) => (
          <TableCard key={t.id} t={t} onClick={() => navigate(`/table/${t.id}`)} />
        ))}
        {realTables.length === 0 && <div style={s.empty}>No ring tables available.</div>}
      </div>

      {/* Practice tables */}
      {practiceTables.length > 0 && (
        <>
          <h2 style={{ ...s.sectionTitle, marginTop: 32 }}>Practice Tables</h2>
          <div style={s.grid}>
            {practiceTables.map((t: any) => (
              <TableCard key={t.id} t={t} onClick={() => navigate(`/table/${t.id}`)} practice />
            ))}
          </div>
        </>
      )}
    </div>
  );
}

function TableCard({ t, onClick, practice }: { t: any; onClick: () => void; practice?: boolean }) {
  return (
    <div style={{ ...s.card, ...(practice ? { borderColor: '#f1c40f' } : {}) }} onClick={onClick}>
      <div style={s.cardTitle}>
        {practice && <span style={{ fontSize: 11, color: '#f1c40f', marginRight: 6 }}>🎯</span>}
        {t.name}
      </div>
      <div style={s.cardRow}><span>Stakes</span><span>${t.smallBlind / 100}/${t.bigBlind / 100}</span></div>
      <div style={s.cardRow}><span>Players</span><span>{t.playerCount}/{t.maxSeats}</span></div>
      <div style={s.cardRow}><span>Buy-in</span><span>${t.minBuyIn / 100}–${t.maxBuyIn / 100}</span></div>
      <button style={s.joinBtn}>{t.playerCount < t.maxSeats ? 'Join' : 'Watch'}</button>
    </div>
  );
}

const s = {
  container:    { padding: 24, background: '#0d2137', minHeight: '100vh', color: '#fff' } as const,
  loading:      { color: '#fff', padding: 40, textAlign: 'center' as const },
  title:        { fontSize: 28, fontWeight: 700, color: '#f1c40f', margin: 0 },
  sectionTitle: { fontSize: 18, fontWeight: 700, color: '#7fb3d3', marginBottom: 12 },
  empty:        { color: '#7fb3d3', fontSize: 14 },
  grid:         { display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(240px, 1fr))', gap: 16 } as const,
  card:         { background: '#1a3a5c', borderRadius: 10, padding: 16, cursor: 'pointer', border: '1px solid #2a5a8c' } as const,
  cardTitle:    { fontSize: 18, fontWeight: 700, marginBottom: 12, color: '#f1c40f' },
  cardRow:      { display: 'flex', justifyContent: 'space-between', marginBottom: 6, fontSize: 13, color: '#ccc' } as const,
  joinBtn:      { marginTop: 12, width: '100%', padding: '8px 0', background: '#27ae60', border: 'none', borderRadius: 6, color: '#fff', fontWeight: 700, cursor: 'pointer' } as const,
  practiceBtn:  { padding: '10px 18px', background: '#e67e22', border: 'none', borderRadius: 6, color: '#fff', fontWeight: 700, cursor: 'pointer', fontSize: 14, display: 'block', width: '100%' } as const,
  simBanner:    { background: 'rgba(52,152,219,0.1)', border: '1px solid #2980b9', borderRadius: 6, padding: '10px 16px', marginBottom: 20, color: '#7fb3d3', fontSize: 13 },
  dialogWrap:   { position: 'fixed' as const, inset: 0, background: 'rgba(0,0,0,0.75)', display: 'flex', alignItems: 'center', justifyContent: 'center', zIndex: 500 },
  dialog:       { background: '#1a3a5c', borderRadius: 12, padding: 28, width: 340, display: 'flex', flexDirection: 'column' as const, gap: 8 },
  dialogTitle:  { fontSize: 20, fontWeight: 800, color: '#f1c40f' },
  dialogSub:    { color: '#7fb3d3', fontSize: 13, marginBottom: 8 },
  label:        { color: '#ccc', fontSize: 13 },
  select:       { padding: '8px 10px', background: '#0d2137', border: '1px solid #2a5a8c', borderRadius: 6, color: '#fff', fontSize: 14 } as const,
  countBtn:     { flex: 1, padding: '8px 0', background: '#0d2137', border: '1px solid #2a5a8c', borderRadius: 6, color: '#ccc', cursor: 'pointer', fontWeight: 700, fontSize: 16 } as const,
  countBtnActive: { background: '#e67e22', borderColor: '#e67e22', color: '#fff' } as const,
};
