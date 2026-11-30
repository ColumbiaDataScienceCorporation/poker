import { useState, useEffect } from 'react';
import React from 'react';
import { useTableStore, type ActionType } from '../../stores/tableStore';
import { useAuthStore } from '../../stores/authStore';
import { gameApi } from '../../api/client';

interface Props { tableId: string }

export function BettingControls({ tableId }: Props) {
  const { actionRequired } = useTableStore();
  const { userId } = useAuthStore();
  const [raiseAmt, setRaiseAmt] = useState(0);
  const [secondsLeft, setSecondsLeft] = useState(30);
  const [acting, setActing] = useState(false);

  const isMyTurn = !!actionRequired && !!userId &&
    actionRequired.playerId.toLowerCase() === userId.toLowerCase();

  useEffect(() => {
    if (!isMyTurn || !actionRequired?.timeoutAt) return;
    const tick = () => {
      const secs = Math.max(0, Math.round((new Date(actionRequired.timeoutAt).getTime() - Date.now()) / 1000));
      setSecondsLeft(secs);
    };
    tick();
    const id = setInterval(tick, 500);
    return () => clearInterval(id);
  }, [isMyTurn, actionRequired?.timeoutAt]);

  useEffect(() => {
    if (actionRequired) setRaiseAmt(actionRequired.minRaise);
  }, [actionRequired?.playerId]);

  if (!isMyTurn || !actionRequired) return null;

  const { validActions, callAmount, minRaise, maxRaise } = actionRequired;
  const [actError, setActError] = useState('');
  const pct = Math.min(1, secondsLeft / 30);
  const timerColor = pct > 0.5 ? '#27ae60' : pct > 0.25 ? '#f39c12' : '#c0392b';

  async function act(action: ActionType, amount = 0) {
    if (acting) return;
    setActing(true); setActError('');
    try { await gameApi.postAction(tableId, { actionType: action, amount }); }
    catch (e: any) {
      const msg = e?.response?.data?.error ?? e?.message ?? 'Action failed';
      setActError(msg);
      setTimeout(() => setActError(''), 3000);
    }
    finally { setActing(false); }
  }

  return (
    <div style={wrap}>
      {actError && <div style={errStyle}>{actError}</div>}
      <div style={timerBar}>
        <div style={{ ...timerFill, width: `${pct * 100}%`, background: timerColor }} />
        <span style={timerLabel}>{secondsLeft}s</span>
      </div>
      <div style={btnRow}>
        {validActions.includes('Fold')  && <button style={btn('red')}  disabled={acting} onClick={() => act('Fold')}>Fold</button>}
        {validActions.includes('Check') && <button style={btn('grey')} disabled={acting} onClick={() => act('Check')}>Check</button>}
        {validActions.includes('Call')  && (
          <button style={btn('blue')} disabled={acting} onClick={() => act('Call', callAmount)}>
            Call {fmt(callAmount)}
          </button>
        )}
        {validActions.includes('AllIn') && (
          <button style={btn('gold')} disabled={acting} onClick={() => act('AllIn', maxRaise)}>
            All In {fmt(maxRaise)}
          </button>
        )}
      </div>
      {validActions.includes('Raise') && (
        <div style={raiseRow}>
          <input type="range" min={minRaise} max={maxRaise} value={Math.max(minRaise, Math.min(maxRaise, raiseAmt))}
            onChange={e => setRaiseAmt(Number(e.target.value))}
            style={{ flex: 1, accentColor: '#27ae60' }} />
          <span style={{ color: '#f1c40f', fontWeight: 700, minWidth: 70, textAlign: 'right' as const }}>
            {fmt(Math.max(minRaise, Math.min(maxRaise, raiseAmt)))}
          </span>
          <button style={btn('green')} disabled={acting} onClick={() => act('Raise', Math.max(minRaise, Math.min(maxRaise, raiseAmt)))}>
            Raise
          </button>
        </div>
      )}
    </div>
  );
}

function fmt(cents: number) {
  return cents >= 100 ? `$${(cents / 100).toFixed(2)}` : `${cents}c`;
}

const errStyle: React.CSSProperties = { background: '#c0392b', color: '#fff', padding: '4px 10px', borderRadius: 4, fontSize: 12, textAlign: 'center' };
const wrap:     React.CSSProperties = { display: 'flex', flexDirection: 'column', gap: 8, padding: '12px 16px', background: '#0f2a40', borderRadius: 8, border: '1px solid #1a3a5c' };
const timerBar: React.CSSProperties = { position: 'relative', height: 8, background: '#1a3a5c', borderRadius: 4, overflow: 'hidden' };
const timerFill: React.CSSProperties = { position: 'absolute', left: 0, top: 0, height: '100%', borderRadius: 4, transition: 'width 0.5s linear, background 0.5s' };
const timerLabel: React.CSSProperties = { position: 'absolute', right: 6, top: -1, fontSize: 10, color: '#aaa' };
const btnRow:   React.CSSProperties = { display: 'flex', gap: 8 };
const raiseRow: React.CSSProperties = { display: 'flex', gap: 8, alignItems: 'center' };
const btn = (color: string): React.CSSProperties => ({
  flex: 1, padding: '11px 0', borderRadius: 6, border: 'none', cursor: 'pointer',
  fontWeight: 700, fontSize: 14, color: '#fff',
  background: color === 'red' ? '#c0392b' : color === 'blue' ? '#2980b9' :
              color === 'green' ? '#27ae60' : color === 'gold' ? '#e67e22' : '#555',
});
