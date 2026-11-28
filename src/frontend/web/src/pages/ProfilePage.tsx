import { useParams, useNavigate } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import api from '../api/client';
import { useAuthStore } from '../stores/authStore';

export function ProfilePage() {
  const { id }     = useParams<{ id: string }>();
  const navigate   = useNavigate();
  const { userId } = useAuthStore();
  const profileId  = id ?? userId ?? '';

  const { data: player, isLoading } = useQuery({
    queryKey: ['player', profileId],
    queryFn:  () => api.get(profileId === userId ? '/api/players/me' : `/api/players/${profileId}`).then(r => r.data),
    enabled:  !!profileId,
  });

  const { data: ranks } = useQuery({
    queryKey: ['player-ranks', profileId],
    queryFn:  () => api.get(`/api/leaderboard/player/${profileId}`).then(r => r.data),
    enabled:  !!profileId,
  });

  const { data: txns } = useQuery({
    queryKey: ['player-history', profileId],
    queryFn:  () => api.get('/api/cashier/transactions?limit=10').then(r => r.data),
    enabled:  profileId === userId,
  });

  if (isLoading) return <div style={s.loading}>Loading…</div>;
  if (!player)   return <div style={s.loading}>Player not found.</div>;

  const stats = player.stats ?? ranks;

  return (
    <div style={s.page}>
      {/* Header */}
      <div style={s.header}>
        <div style={s.avatar}>{player.displayName?.[0]?.toUpperCase() ?? '?'}</div>
        <div>
          <div style={s.name}>{player.displayName}</div>
          <div style={s.sub}>{player.countryCode ?? ''} · Joined {new Date(player.createdAt ?? Date.now()).toLocaleDateString()}</div>
          {profileId === userId && (
            <button style={s.editBtn} onClick={() => navigate('/cashier')}>Cashier</button>
          )}
        </div>
      </div>

      {/* Stats grid */}
      <div style={s.statsGrid}>
        <StatCard label="Hands Played" value={stats?.handsPlayed ?? player.stats?.totalHandsPlayed ?? 0} />
        <StatCard label="Win Rate"     value={`${(stats?.winRateBb100 ?? player.stats?.winRateBb100 ?? 0).toFixed(1)} BB/100`} />
        <StatCard label="VPIP"         value={`${(player.stats?.vpip ?? 0).toFixed(1)}%`} />
        <StatCard label="PFR"          value={`${(player.stats?.pfr ?? 0).toFixed(1)}%`} />
      </div>

      {/* Rankings */}
      {ranks?.ranks && (
        <section style={s.section}>
          <h2 style={s.sectionTitle}>Rankings</h2>
          <div style={s.rankGrid}>
            {Object.entries(ranks.ranks).map(([metric, r]: [string, any]) => (
              r.rank && (
                <div key={metric} style={s.rankCard}>
                  <div style={s.rankNum}>{r.rank <= 3 ? ['🥇','🥈','🥉'][r.rank-1] : `#${r.rank}`}</div>
                  <div style={s.rankMetric}>{metric.replace(/([A-Z])/g, ' $1').trim()}</div>
                </div>
              )
            ))}
          </div>
        </section>
      )}

      {/* Recent transactions (own profile only) */}
      {profileId === userId && txns?.items?.length > 0 && (
        <section style={s.section}>
          <h2 style={s.sectionTitle}>Recent Transactions</h2>
          {txns.items.map((t: any) => (
            <div key={t.id} style={s.txnRow}>
              <span style={{ color: '#aaa', fontSize: 12 }}>{new Date(t.createdAt).toLocaleDateString()}</span>
              <span>{t.type}</span>
              <span style={{ color: t.type === 'Deposit' ? '#27ae60' : '#e74c3c', fontWeight: 700 }}>
                {t.type === 'Deposit' ? '+' : '−'}${(t.amount / 100).toFixed(2)}
              </span>
              <span style={{ color: t.status === 'Completed' ? '#27ae60' : '#f1c40f', fontSize: 12 }}>{t.status}</span>
            </div>
          ))}
        </section>
      )}
    </div>
  );
}

function StatCard({ label, value }: { label: string; value: string | number }) {
  return (
    <div style={{ background: '#0f2a40', borderRadius: 8, padding: '14px 18px', textAlign: 'center' as const }}>
      <div style={{ fontSize: 22, fontWeight: 800, color: '#f1c40f' }}>{value}</div>
      <div style={{ fontSize: 12, color: '#7fb3d3', marginTop: 4 }}>{label}</div>
    </div>
  );
}

const s = {
  page:        { background: '#0d2137', minHeight: '100vh', padding: 24, color: '#fff' } as const,
  loading:     { color: '#fff', padding: 40, textAlign: 'center' as const },
  header:      { display: 'flex', gap: 20, alignItems: 'center', marginBottom: 24 } as const,
  avatar:      { width: 72, height: 72, background: '#1a5c8c', borderRadius: '50%', display: 'flex', alignItems: 'center', justifyContent: 'center', fontSize: 32, fontWeight: 800, color: '#f1c40f', flexShrink: 0 } as const,
  name:        { fontSize: 26, fontWeight: 800 } as const,
  sub:         { color: '#7fb3d3', fontSize: 14, marginTop: 4 } as const,
  editBtn:     { marginTop: 8, padding: '6px 16px', background: '#1a3a5c', border: '1px solid #2a5a8c', borderRadius: 6, color: '#f1c40f', cursor: 'pointer', fontSize: 13 } as const,
  statsGrid:   { display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(140px, 1fr))', gap: 12, marginBottom: 24 } as const,
  section:     { background: '#0f2a40', borderRadius: 10, padding: 20, marginBottom: 20 } as const,
  sectionTitle:{ fontSize: 16, fontWeight: 700, marginBottom: 14, color: '#f1c40f' } as const,
  rankGrid:    { display: 'flex', gap: 12, flexWrap: 'wrap' as const },
  rankCard:    { background: '#0d2137', borderRadius: 8, padding: '12px 16px', textAlign: 'center' as const },
  rankNum:     { fontSize: 22, fontWeight: 800 } as const,
  rankMetric:  { fontSize: 11, color: '#7fb3d3', marginTop: 4 } as const,
  txnRow:      { display: 'grid', gridTemplateColumns: '1fr 1fr 1fr 1fr', padding: '10px 0', borderBottom: '1px solid #1a3a5c', fontSize: 14 } as const,
};
