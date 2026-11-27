import { useEffect, useState } from 'react';
import { useParams, useNavigate } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import { lobbyApi } from '../api/client';
import { PokerTable } from '../components/table/PokerTable';
import { useTableStore, type Seat } from '../stores/tableStore';
import { useAuthStore } from '../stores/authStore';

type Mode = 'choosing' | 'player' | 'spectator';

export function TablePage() {
  const { id } = useParams<{ id: string }>();
  const navigate = useNavigate();
  const { userId } = useAuthStore();
  const { setTable, setSeats } = useTableStore();
  const [mode, setMode]       = useState<Mode>('choosing');
  const [buyIn, setBuyIn]     = useState('');
  const [joining, setJoining] = useState(false);
  const [error, setError]     = useState('');

  const { data: table } = useQuery({
    queryKey: ['table', id],
    queryFn:  () => id ? lobbyApi.getTable(id).then(r => r.data) : null,
    enabled:  !!id,
  });

  // Seed seats from lobby data
  useEffect(() => {
    if (!table || !id) return;
    setTable(id);
    const seats: Seat[] = (table.seats ?? []).map((s: any) => ({
      seatNumber: s.seatNumber,
      playerId:   s.playerId ?? undefined,
      displayName: s.displayName ?? undefined,
      stack:      s.stack ?? 0,
      currentBet: 0,
      isFolded:   false,
      isAllIn:    false,
      isDealer:   false,
    }));
    setSeats(seats);
  }, [table, id, setTable, setSeats]);

  if (!id) return <div style={s.err}>Invalid table ID</div>;

  // Find if user already seated
  const alreadySeated = table?.seats?.some((s: any) => s.playerId === userId);
  const freeSeat = table?.seats?.find((s: any) => !s.playerId);

  async function joinAsPlayer() {
    if (!buyIn || !freeSeat) return;
    setJoining(true); setError('');
    try {
      await lobbyApi.joinTable(id!, { buyIn: Math.round(parseFloat(buyIn) * 100), displayName: 'You' });
      setMode('player');
    } catch (e: any) {
      setError(e.response?.data?.error ?? 'Could not join table.');
    } finally { setJoining(false); }
  }

  // Show join dialog first
  if (mode === 'choosing') {
    const min = (table?.minBuyIn ?? 0) / 100;
    const max = (table?.maxBuyIn ?? 0) / 100;
    return (
      <div style={s.overlay}>
        <div style={s.dialog}>
          <div style={s.dialogTitle}>{table?.name ?? 'Table'}</div>
          <div style={s.blinds}>Blinds: ${(table?.smallBlind ?? 0)/100} / ${(table?.bigBlind ?? 0)/100}</div>

          {error && <div style={s.error}>{error}</div>}

          {!alreadySeated && freeSeat && (
            <div style={s.section}>
              <div style={s.sectionTitle}>Join as Player</div>
              <div style={s.note}>Buy-in: ${min} – ${max}</div>
              <input style={s.input} type="number" placeholder={`Amount (${min}–${max})`}
                min={min} max={max} value={buyIn} onChange={e => setBuyIn(e.target.value)} />
              <button style={s.btnGreen} onClick={joinAsPlayer} disabled={joining || !buyIn}>
                {joining ? 'Joining…' : '🃏 Take a Seat'}
              </button>
            </div>
          )}

          <button style={s.btnBlue} onClick={() => setMode('spectator')}>👁 Watch as Spectator</button>
          <button style={s.btnGrey} onClick={() => navigate('/lobby')}>← Back to Lobby</button>
        </div>
      </div>
    );
  }

  return <PokerTable tableId={id} isSpectator={mode === 'spectator'} />;
}

const s = {
  err:         { color: '#fff', padding: 40, textAlign: 'center' as const },
  overlay:     { background: '#0d2137', minHeight: '100vh', display: 'flex', alignItems: 'center', justifyContent: 'center' } as const,
  dialog:      { background: '#1a3a5c', borderRadius: 12, padding: 32, width: 360, display: 'flex', flexDirection: 'column' as const, gap: 12 },
  dialogTitle: { color: '#f1c40f', fontSize: 22, fontWeight: 800, textAlign: 'center' as const },
  blinds:      { color: '#7fb3d3', fontSize: 14, textAlign: 'center' as const },
  error:       { background: '#c0392b', color: '#fff', padding: '10px 14px', borderRadius: 6, fontSize: 13 },
  section:     { background: '#0f2a40', borderRadius: 8, padding: 16, display: 'flex', flexDirection: 'column' as const, gap: 8 },
  sectionTitle:{ color: '#fff', fontWeight: 700, fontSize: 15 },
  note:        { color: '#7fb3d3', fontSize: 12 },
  input:       { background: '#0d2137', border: '1px solid #2a5a8c', borderRadius: 6, padding: '10px 12px', color: '#fff', fontSize: 15 } as const,
  btnGreen:    { padding: '12px 0', background: '#27ae60', border: 'none', borderRadius: 6, fontWeight: 700, color: '#fff', cursor: 'pointer', fontSize: 15 } as const,
  btnBlue:     { padding: '12px 0', background: '#2980b9', border: 'none', borderRadius: 6, fontWeight: 700, color: '#fff', cursor: 'pointer', fontSize: 15 } as const,
  btnGrey:     { padding: '10px 0', background: 'transparent', border: '1px solid #2a5a8c', borderRadius: 6, color: '#7fb3d3', cursor: 'pointer', fontSize: 13 } as const,
};
