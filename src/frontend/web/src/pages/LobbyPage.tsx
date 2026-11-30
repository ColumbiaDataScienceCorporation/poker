import { useQuery } from '@tanstack/react-query';
import { useNavigate } from 'react-router-dom';
import { lobbyApi } from '../api/client';

export function LobbyPage() {
  const navigate = useNavigate();
  const { data, isLoading } = useQuery({
    queryKey: ['lobby-tables'],
    queryFn:  () => lobbyApi.getTables({ availableOnly: false }).then(r => r.data),
    refetchInterval: 2000
  });

  if (isLoading) return <div style={styles.loading}>Loading lobby…</div>;

  return (
    <div style={styles.container}>
      <h1 style={styles.title}>Poker Lobby</h1>
      <div style={styles.grid}>
        {(data ?? []).map((t: any) => (
          <div key={t.id} style={styles.card} onClick={() => navigate(`/table/${t.id}`)}>
            <div style={styles.cardTitle}>{t.name}</div>
            <div style={styles.cardRow}><span>Stakes</span><span>${t.smallBlind / 100}/${t.bigBlind / 100}</span></div>
            <div style={styles.cardRow}><span>Players</span><span>{t.playerCount}/{t.maxSeats}</span></div>
            <div style={styles.cardRow}><span>Buy-in</span><span>${t.minBuyIn / 100}–${t.maxBuyIn / 100}</span></div>
            <div style={styles.cardRow}><span>Type</span><span>{t.tableType ?? 'Ring'}</span></div>
            <button style={styles.joinBtn}>
              {t.playerCount < t.maxSeats ? 'Join' : 'Watch'}
            </button>
          </div>
        ))}
      </div>
    </div>
  );
}

const styles = {
  container: { padding: 24, background: '#0d2137', minHeight: '100vh', color: '#fff' } as const,
  loading:   { color: '#fff', padding: 40, textAlign: 'center' as const },
  title:     { fontSize: 28, fontWeight: 700, marginBottom: 24, color: '#f1c40f' },
  grid:      { display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(240px, 1fr))', gap: 16 } as const,
  card:      { background: '#1a3a5c', borderRadius: 10, padding: 16, cursor: 'pointer', border: '1px solid #2a5a8c' } as const,
  cardTitle: { fontSize: 18, fontWeight: 700, marginBottom: 12, color: '#f1c40f' },
  cardRow:   { display: 'flex', justifyContent: 'space-between', marginBottom: 6, fontSize: 13, color: '#ccc' } as const,
  joinBtn:   { marginTop: 12, width: '100%', padding: '8px 0', background: '#27ae60', border: 'none', borderRadius: 6, color: '#fff', fontWeight: 700, cursor: 'pointer' } as const,
};
