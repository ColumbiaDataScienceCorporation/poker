import { useTableStore } from '../../stores/tableStore';
import { useTableHub } from '../../signalr/useTableHub';
import { BettingControls } from './BettingControls';

interface PokerTableProps { tableId: string }

const SUIT_SYMBOLS: Record<string, string> = { Clubs: '♣', Diamonds: '♦', Hearts: '♥', Spades: '♠' };
const SUIT_COLORS:  Record<string, string> = { Diamonds: '#e74c3c', Hearts: '#e74c3c', Clubs: '#fff', Spades: '#fff' };

export function PokerTable({ tableId }: PokerTableProps) {
  useTableHub(tableId);
  const { myCards, communityCards, pot, status, actionRequired } = useTableStore();

  return (
    <div style={{ background: '#0d2137', minHeight: '100vh', display: 'flex', flexDirection: 'column', alignItems: 'center', padding: 20 }}>

      {/* Felt */}
      <div style={{ background: '#1a5c3a', borderRadius: '50%', width: 700, height: 350, display: 'flex', flexDirection: 'column', alignItems: 'center', justifyContent: 'center', boxShadow: '0 0 60px rgba(0,0,0,0.6)', position: 'relative', marginBottom: 20 }}>

        {/* Community cards */}
        <div style={{ display: 'flex', gap: 8, marginBottom: 12 }}>
          {communityCards.map((c, i) => (
            <CardDisplay key={i} rank={c.rank} suit={c.suit} />
          ))}
        </div>

        {/* Pot */}
        <div style={{ color: '#f1c40f', fontWeight: 700, fontSize: 18 }}>
          Pot: {formatChips(pot)}
        </div>

        {/* Status badge */}
        <div style={{ position: 'absolute', top: 12, color: '#aaa', fontSize: 13 }}>
          {status} · Hand #{useTableStore.getState().handNumber}
        </div>
      </div>

      {/* My hole cards */}
      <div style={{ display: 'flex', gap: 8, marginBottom: 20 }}>
        {myCards.map((c, i) => <CardDisplay key={i} rank={c.rank} suit={c.suit} faceUp />)}
      </div>

      {/* Controls */}
      {actionRequired && <BettingControls tableId={tableId} />}
    </div>
  );
}

function CardDisplay({ rank, suit, faceUp = false }: { rank: string; suit: string; faceUp?: boolean }) {
  if (!faceUp) {
    return <div style={{ width: 50, height: 70, background: '#1a237e', borderRadius: 6, border: '2px solid #3949ab' }} />;
  }
  return (
    <div style={{ width: 50, height: 70, background: '#fff', borderRadius: 6, border: '1px solid #ccc', display: 'flex', flexDirection: 'column', alignItems: 'center', justifyContent: 'center', color: SUIT_COLORS[suit] ?? '#fff', fontWeight: 700, fontSize: 16, boxShadow: '0 2px 6px rgba(0,0,0,0.3)' }}>
      <div>{rank}</div>
      <div>{SUIT_SYMBOLS[suit] ?? suit}</div>
    </div>
  );
}

function formatChips(cents: number) {
  return cents >= 100 ? `$${(cents / 100).toFixed(2)}` : `${cents}¢`;
}
