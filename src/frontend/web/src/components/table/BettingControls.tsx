import { useTableStore, type ActionType } from '../../stores/tableStore';
import { gameApi } from '../../api/client';

interface BettingControlsProps {
  tableId: string;
}

export function BettingControls({ tableId }: BettingControlsProps) {
  const { actionRequired } = useTableStore();
  if (!actionRequired) return null;

  async function act(action: ActionType, amount = 0) {
    await gameApi.postAction(tableId, { actionType: action, amount });
  }

  const { validActions, callAmount, minRaise, maxRaise } = actionRequired;
  const isMine = true; // parent filters by playerId

  if (!isMine) return null;

  return (
    <div style={{ display: 'flex', gap: 8, padding: 12, background: '#1a1a2e', borderRadius: 8 }}>
      {validActions.includes('Fold')  && <button onClick={() => act('Fold')}  style={btnStyle('red')}>Fold</button>}
      {validActions.includes('Check') && <button onClick={() => act('Check')} style={btnStyle('grey')}>Check</button>}
      {validActions.includes('Call')  && (
        <button onClick={() => act('Call', callAmount)} style={btnStyle('blue')}>
          Call {formatChips(callAmount)}
        </button>
      )}
      {validActions.includes('Raise') && (
        <button onClick={() => act('Raise', minRaise)} style={btnStyle('green')}>
          Raise {formatChips(minRaise)}
        </button>
      )}
      {validActions.includes('AllIn') && (
        <button onClick={() => act('AllIn', maxRaise)} style={btnStyle('gold')}>
          All In {formatChips(maxRaise)}
        </button>
      )}
    </div>
  );
}

const btnStyle = (color: string): React.CSSProperties => ({
  padding: '10px 20px', borderRadius: 6, border: 'none', cursor: 'pointer',
  fontWeight: 700, fontSize: 14,
  background: color === 'red' ? '#c0392b' : color === 'blue' ? '#2980b9' :
              color === 'green' ? '#27ae60' : color === 'gold' ? '#f39c12' : '#555',
  color: '#fff',
});

function formatChips(cents: number) {
  return cents >= 100 ? `$${(cents / 100).toFixed(2)}` : `${cents}¢`;
}
