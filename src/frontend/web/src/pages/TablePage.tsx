import { useEffect, useRef, useState } from 'react';
import { useParams, useNavigate } from 'react-router-dom';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { lobbyApi } from '../api/client';
import { PokerTable } from '../components/table/PokerTable';
import { useTableStore, type Seat } from '../stores/tableStore';
import { useAuthStore } from '../stores/authStore';

type Mode = 'choosing' | 'player' | 'spectator';

export function TablePage() {
  const { id } = useParams<{ id: string }>();
  const navigate = useNavigate();
  const { userId, displayName: myDisplayName } = useAuthStore();
  const { setTable, setSeats } = useTableStore();
  const queryClient = useQueryClient();
  const [mode, setMode]       = useState<Mode>('choosing');
  const [buyIn, setBuyIn]     = useState('');
  const [joining, setJoining] = useState(false);
  const [error, setError]     = useState('');
  const [leaving, setLeaving] = useState(false);
  const [confirmLeave, setConfirmLeave] = useState(false);
  // Holds the original pushState so leaveTable can restore it before navigating
  const origPushState = useRef<typeof window.history.pushState | null>(null);

  // Block browser tab close / refresh while seated
  useEffect(() => {
    if (mode !== 'player') return;
    const handler = (e: BeforeUnloadEvent) => { e.preventDefault(); };
    window.addEventListener('beforeunload', handler);
    return () => window.removeEventListener('beforeunload', handler);
  }, [mode]);

  // Intercept ALL in-app navigation (NavBar, back button) while seated
  useEffect(() => {
    if (mode !== 'player') {
      if (origPushState.current) {
        window.history.pushState = origPushState.current;
        origPushState.current = null;
      }
      return;
    }
    // Sentinel entry so the back button pops it rather than leaving the page
    window.history.pushState({ seated: true }, '');
    origPushState.current = window.history.pushState.bind(window.history);
    window.history.pushState = function (...args: Parameters<typeof window.history.pushState>) {
      const nextPath = typeof args[2] === 'string' ? args[2] : (args[2] as URL | null)?.pathname ?? '';
      if (!nextPath.includes(`/table/${id}`)) {
        setConfirmLeave(true);
        return;
      }
      origPushState.current!(...args);
    };
    const popHandler = () => {
      window.history.pushState({ seated: true }, '');
      setConfirmLeave(true);
    };
    window.addEventListener('popstate', popHandler);
    return () => {
      if (origPushState.current) {
        window.history.pushState = origPushState.current;
        origPushState.current = null;
      }
      window.removeEventListener('popstate', popHandler);
    };
  }, [mode, id]);

  async function leaveTable() {
    // Restore native pushState before navigating so the confirmed leave goes through
    if (origPushState.current) {
      window.history.pushState = origPushState.current;
      origPushState.current = null;
    }
    setLeaving(true);
    try { if (id) await lobbyApi.leaveTable(id); } catch { /* ignore */ }
    finally { setLeaving(false); }
    // Remove cached table data so re-entry never auto-skips the join dialog with stale seat info
    if (id) queryClient.removeQueries({ queryKey: ['table', id] });
    setConfirmLeave(false);
    navigate('/lobby');
  }

  // Fallback: intercept any direct navigate('/lobby') call from PokerTable
  function handleLeaveRequest() {
    setConfirmLeave(true);
  }

  const { data: table } = useQuery({
    queryKey: ['table', id],
    queryFn:  () => id ? lobbyApi.getTable(id).then(r => r.data) : null,
    enabled:  !!id,
    staleTime: 0,  // always fetch fresh on mount so stale cache can't auto-seat the user
  });

  // Seed seats from lobby data; auto-enter player mode if already seated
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
    // If already seated from a previous session, skip the join dialog
    if (table.seats?.some((s: any) => s.playerId === userId))
      setMode(m => m === 'choosing' ? 'player' : m);
  }, [table, id, setTable, setSeats, userId]);

  if (!id) return <div style={s.err}>Invalid table ID</div>;

  // Find if user already seated
  const alreadySeated = table?.seats?.some((s: any) => s.playerId === userId);
  const freeSeat = table?.seats?.find((s: any) => !s.playerId);

  async function joinAsPlayer() {
    if (!buyIn || !freeSeat) return;
    setJoining(true); setError('');
    const name = myDisplayName ?? 'Player';
    const buyInCents = Math.round(parseFloat(buyIn) * 100);
    try {
      const { data } = await lobbyApi.joinTable(id!, { buyIn: buyInCents, displayName: name });
      // Immediately seat the user in the store (don't wait for SignalR)
      useTableStore.setState(s => ({
        seats: s.seats.map(seat =>
          seat.seatNumber === (data.seatNumber ?? freeSeat.seatNumber)
            ? { ...seat, playerId: userId ?? undefined, displayName: name, stack: buyInCents }
            : seat
        )
      }));
      await queryClient.invalidateQueries({ queryKey: ['table', id] });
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

  return (
    <>
      <PokerTable tableId={id} isSpectator={mode === 'spectator'}
        tableName={table?.name}
        tableMeta={table ? { sb: table.smallBlind, bb: table.bigBlind, minBuyIn: table.minBuyIn, maxBuyIn: table.maxBuyIn, tableType: table.tableType } : undefined}
        onLeave={mode === 'player' ? handleLeaveRequest : undefined} />
      {confirmLeave && (
        <div style={s.leaveOverlay}>
          <div style={s.dialog}>
            <div style={s.dialogTitle}>Leave Table?</div>
            <div style={{ color: '#7fb3d3', textAlign: 'center', fontSize: 14 }}>
              You are currently seated. Leaving will remove you from the table and forfeit your current hand.
            </div>
            <button style={s.btnRed} disabled={leaving} onClick={leaveTable}>
              {leaving ? 'Leaving…' : '🚪 Yes, Leave Table'}
            </button>
            <button style={s.btnGrey} onClick={() => setConfirmLeave(false)}>
              Stay at Table
            </button>
          </div>
        </div>
      )}
    </>
  );
}

const s = {
  err:         { color: '#fff', padding: 40, textAlign: 'center' as const },
  overlay:     { background: '#0d2137', minHeight: '100vh', display: 'flex', alignItems: 'center', justifyContent: 'center' } as const,
  leaveOverlay: { position: 'fixed' as const, inset: 0, background: 'rgba(0,0,0,0.85)', display: 'flex', alignItems: 'center', justifyContent: 'center', zIndex: 1000 },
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
  btnRed:      { padding: '12px 0', background: '#c0392b', border: 'none', borderRadius: 6, fontWeight: 700, color: '#fff', cursor: 'pointer', fontSize: 15 } as const,
  btnGrey:     { padding: '10px 0', background: 'transparent', border: '1px solid #2a5a8c', borderRadius: 6, color: '#7fb3d3', cursor: 'pointer', fontSize: 13 } as const,
};
