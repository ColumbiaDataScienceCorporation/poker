import { useQuery } from '@tanstack/react-query';
import { useNavigate } from 'react-router-dom';
import api from '../api/client';

type Metric = 'WinRateBb100' | 'TotalProfit' | 'HandsPlayed';

export function LeaderboardPage() {
  const navigate = useNavigate();
  const [metric, setMetric] = React.useState<Metric>('WinRateBb100');

  const { data, isLoading } = useQuery({
    queryKey:        ['leaderboard', metric],
    queryFn:         () => api.get(`/api/leaderboard?metric=${metric}&limit=50`).then(r => r.data),
    refetchInterval: 30_000
  });

  return (
    <div style={s.container}>
      <h1 style={s.title}>♠ Player Rankings</h1>

      <div style={s.tabs}>
        {(['WinRateBb100', 'TotalProfit', 'HandsPlayed'] as Metric[]).map(m => (
          <button key={m} style={{ ...s.tab, ...(metric === m ? s.tabActive : {}) }}
            onClick={() => setMetric(m)}>
            {m === 'WinRateBb100' ? 'Win Rate' : m === 'TotalProfit' ? 'Total Profit' : 'Hands Played'}
          </button>
        ))}
      </div>

      {isLoading ? <div style={s.loading}>Loading…</div> : (
        <table style={s.table}>
          <thead>
            <tr>
              <th style={s.th}>#</th>
              <th style={s.th}>Player</th>
              <th style={s.th}>{metric === 'WinRateBb100' ? 'BB/100' : metric === 'TotalProfit' ? 'Profit' : 'Hands'}</th>
            </tr>
          </thead>
          <tbody>
            {(data?.entries ?? []).map((e: any) => (
              <tr key={e.playerId} style={s.row}
                  onClick={() => navigate(`/profile/${e.playerId}`)}>
                <td style={s.td}>
                  <span style={{ ...s.rank, ...(e.rank <= 3 ? s.topRank : {}) }}>
                    {e.rank <= 3 ? ['🥇','🥈','🥉'][e.rank - 1] : e.rank}
                  </span>
                </td>
                <td style={s.td}>{e.displayName}</td>
                <td style={{ ...s.td, ...s.score }}>{e.score}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </div>
  );
}

import React from 'react';

const s = {
  container: { background: '#0d2137', minHeight: '100vh', padding: 24, color: '#fff' } as const,
  title:     { color: '#f1c40f', fontSize: 28, fontWeight: 800, marginBottom: 24 } as const,
  tabs:      { display: 'flex', gap: 8, marginBottom: 24 } as const,
  tab:       { padding: '8px 20px', borderRadius: 6, border: '1px solid #2a5a8c', background: 'transparent', color: '#aaa', cursor: 'pointer', fontSize: 14 } as const,
  tabActive: { background: '#1a3a5c', color: '#f1c40f', borderColor: '#f1c40f' } as const,
  table:     { width: '100%', borderCollapse: 'collapse' as const },
  th:        { textAlign: 'left' as const, padding: '10px 16px', borderBottom: '1px solid #1a3a5c', color: '#7fb3d3', fontSize: 13 },
  row:       { cursor: 'pointer', borderBottom: '1px solid #0d2137' },
  td:        { padding: '12px 16px', fontSize: 15 } as const,
  score:     { color: '#27ae60', fontWeight: 700 } as const,
  rank:      { fontWeight: 700, fontSize: 15 } as const,
  topRank:   { fontSize: 20 } as const,
  loading:   { color: '#aaa', padding: 40, textAlign: 'center' as const },
};
