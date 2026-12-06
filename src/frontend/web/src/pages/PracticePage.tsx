import { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { useQueryClient } from '@tanstack/react-query';
import api from '../api/client';

const STAKES = [
  { label: 'Beginner — $0.10/$0.20', bigBlind: 20 },
  { label: 'Low Stakes — $0.25/$0.50', bigBlind: 50 },
  { label: 'Mid Stakes — $0.50/$1.00', bigBlind: 100 },
  { label: 'High Stakes — $1.00/$2.00', bigBlind: 200 },
];

const SPEEDS = [
  { label: '1× (slow)', value: 1 },
  { label: '3×', value: 3 },
  { label: '5× (default)', value: 5 },
  { label: '10×', value: 10 },
  { label: '20×', value: 20 },
];

export function PracticePage() {
  const navigate = useNavigate();
  const qc = useQueryClient();
  const [botCount, setBotCount] = useState(2);
  const [stakeIdx, setStakeIdx] = useState(0);
  const [speed, setSpeed]       = useState(5);
  const [creating, setCreating] = useState(false);
  const [error, setError]       = useState('');

  async function create() {
    setCreating(true); setError('');
    try {
      const { data } = await api.post('/api/lobby/practice/create', {
        bigBlind: STAKES[stakeIdx].bigBlind,
        botCount,
        speedMultiplier: speed,
      });
      qc.invalidateQueries({ queryKey: ['lobby-tables'] });
      navigate(`/table/${data.tableId}`);
    } catch (e: any) {
      setError(e.response?.data?.error ?? 'Could not create practice table.');
    } finally { setCreating(false); }
  }

  return (
    <div style={s.page}>
      <div style={s.card}>
        <h1 style={s.title}>🎯 Practice Table</h1>
        <p style={s.sub}>Create a private table to practice against bots at your own pace.</p>

        {error && <div style={s.error}>{error}</div>}

        <label style={s.label}>Stakes</label>
        <div style={s.stakeGrid}>
          {STAKES.map((st, i) => (
            <button key={i} style={{ ...s.stakeBtn, ...(stakeIdx === i ? s.stakeBtnActive : {}) }}
              onClick={() => setStakeIdx(i)}>
              {st.label}
            </button>
          ))}
        </div>

        <label style={s.label}>Bot speed</label>
        <div style={s.botRow}>
          {SPEEDS.map(sp => (
            <button key={sp.value} style={{ ...s.botBtn, ...(speed === sp.value ? s.botBtnActive : {}) }}
              onClick={() => setSpeed(sp.value)}>
              {sp.label}
            </button>
          ))}
        </div>

        <label style={s.label}>Number of bots</label>
        <div style={s.botRow}>
          {[1, 2, 3, 4].map(n => (
            <button key={n} style={{ ...s.botBtn, ...(botCount === n ? s.botBtnActive : {}) }}
              onClick={() => setBotCount(n)}>
              {n} {n === 1 ? 'bot' : 'bots'}
            </button>
          ))}
        </div>

        <div style={s.info}>
          <div>Buy-in: <strong>${(STAKES[stakeIdx].bigBlind * 100 / 100).toFixed(0)}</strong></div>
          <div>Your stack: <strong>${(STAKES[stakeIdx].bigBlind * 100).toFixed(0)}</strong></div>
          <div>Speed: <strong>{speed}×</strong></div>
        </div>

        <button style={s.createBtn} onClick={create} disabled={creating}>
          {creating ? 'Creating table…' : '▶ Create & Join'}
        </button>
        <button style={s.backBtn} onClick={() => navigate('/lobby')}>← Back to Lobby</button>
      </div>
    </div>
  );
}

const s = {
  page:          { background: '#0d2137', minHeight: '100vh', display: 'flex', alignItems: 'center', justifyContent: 'center' } as const,
  card:          { background: '#1a3a5c', borderRadius: 14, padding: 36, width: 440, display: 'flex', flexDirection: 'column' as const, gap: 14 },
  title:         { color: '#f1c40f', fontSize: 26, fontWeight: 800, margin: 0 },
  sub:           { color: '#7fb3d3', fontSize: 14, margin: 0 },
  error:         { background: '#c0392b', color: '#fff', padding: '10px 14px', borderRadius: 6, fontSize: 13 },
  label:         { color: '#aaa', fontSize: 12, fontWeight: 700, textTransform: 'uppercase' as const, letterSpacing: 1 },
  stakeGrid:     { display: 'flex', flexDirection: 'column' as const, gap: 6 },
  stakeBtn:      { padding: '10px 14px', background: '#0d2137', border: '1px solid #2a5a8c', borderRadius: 6, color: '#ccc', cursor: 'pointer', textAlign: 'left' as const, fontSize: 14 } as const,
  stakeBtnActive:{ background: '#e67e22', borderColor: '#e67e22', color: '#fff', fontWeight: 700 } as const,
  botRow:        { display: 'flex', gap: 8 },
  botBtn:        { flex: 1, padding: '10px 0', background: '#0d2137', border: '1px solid #2a5a8c', borderRadius: 6, color: '#ccc', cursor: 'pointer', fontSize: 14, fontWeight: 700 } as const,
  botBtnActive:  { background: '#e67e22', borderColor: '#e67e22', color: '#fff' } as const,
  info:          { background: 'rgba(0,0,0,0.2)', borderRadius: 6, padding: '10px 14px', display: 'flex', flexDirection: 'column' as const, gap: 4, fontSize: 13, color: '#7fb3d3' },
  createBtn:     { padding: '13px 0', background: '#27ae60', border: 'none', borderRadius: 7, color: '#fff', fontWeight: 800, fontSize: 15, cursor: 'pointer' } as const,
  backBtn:       { padding: '10px 0', background: 'transparent', border: '1px solid #2a5a8c', borderRadius: 7, color: '#7fb3d3', cursor: 'pointer', fontSize: 13 } as const,
};
