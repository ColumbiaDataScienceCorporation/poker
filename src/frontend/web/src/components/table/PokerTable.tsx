import { useNavigate } from 'react-router-dom';
import { useTableStore, type Card } from '../../stores/tableStore';
import { useTableHub } from '../../signalr/useTableHub';
import { BettingControls } from './BettingControls';
import { useAuthStore } from '../../stores/authStore';

// 6-seat positions on an oval table (top-down percentages)
const SEAT_POSITIONS = [
  { top: '5%',  left: '50%',  transform: 'translateX(-50%)' },   // 0 - top centre
  { top: '15%', left: '78%',  transform: 'none' },                // 1 - top right
  { top: '62%', left: '78%',  transform: 'none' },                // 2 - bottom right
  { top: '75%', left: '50%',  transform: 'translateX(-50%)' },   // 3 - bottom centre
  { top: '62%', left: '8%',   transform: 'none' },                // 4 - bottom left
  { top: '15%', left: '8%',   transform: 'none' },                // 5 - top left
];

const SUIT_SYM: Record<string, string> = { Clubs: '♣', Diamonds: '♦', Hearts: '♥', Spades: '♠' };
const SUIT_COL: Record<string, string> = { Diamonds: '#e74c3c', Hearts: '#e74c3c', Clubs: '#1a1a1a', Spades: '#1a1a1a' };

interface Props { tableId: string; isSpectator: boolean }

export function PokerTable({ tableId, isSpectator }: Props) {
  const navigate = useNavigate();
  const { userId } = useAuthStore();
  useTableHub(tableId, isSpectator);

  const { myCards, communityCards, pot, status, seats, actionRequired, dealerSeat,
          handNumber, lastAction, lastResults } = useTableStore();

  const myPlayerId = userId;

  return (
    <div style={s.page}>
      {/* Header bar */}
      <div style={s.header}>
        <button style={s.backBtn} onClick={() => navigate('/lobby')}>← Lobby</button>
        <span style={s.tableInfo}>Hand #{handNumber} · {status}</span>
        {isSpectator && <span style={s.specBadge}>👁 Spectating</span>}
      </div>

      {/* Felt */}
      <div style={s.feltWrap}>
        <div style={s.felt}>
          {/* Seats */}
          {seats.map((seat, i) => {
            const pos   = SEAT_POSITIONS[i] ?? {};
            const isMe  = seat.playerId === myPlayerId;
            const isAct = actionRequired?.playerId === seat.playerId;
            const isDealer = seat.seatNumber === dealerSeat;
            return (
              <div key={i} style={{ ...s.seat, ...pos, ...(isMe ? s.mySeat : {}), ...(isAct ? s.activeSeat : {}) }}>
                {isDealer && <span style={s.dealer}>D</span>}
                <Avatar name={seat.displayName} empty={!seat.playerId} />
                <div style={s.seatName}>{seat.displayName ?? (seat.playerId ? '…' : 'Empty')}</div>
                <div style={s.seatStack}>${((seat.stack ?? 0) / 100).toFixed(0)}</div>
                {seat.currentBet > 0 && !seat.isFolded && (
                  <div style={s.bet}>${(seat.currentBet / 100).toFixed(0)}</div>
                )}
                {seat.isFolded && <div style={s.folded}>FOLDED</div>}
                {seat.isAllIn && <div style={s.allin}>ALL IN</div>}
                {/* Show opponent cards face-down or at showdown */}
                {seat.playerId && !isMe && (
                  <div style={s.cardRow}>
                    {seat.cards
                      ? seat.cards.map((c, ci) => <CardFace key={ci} card={c} />)
                      : [0,1].map(ci => <CardBack key={ci} />)
                    }
                  </div>
                )}
                {/* Show last action label */}
                {lastAction?.playerId === seat.playerId && (
                  <div style={s.actionLabel}>{lastAction?.action}</div>
                )}
              </div>
            );
          })}

          {/* Community cards */}
          <div style={s.community}>
            <div style={s.communityLabel}>{communityCards.length === 0 ? '' : status}</div>
            <div style={s.cardRow}>
              {communityCards.map((c, i) => <CardFace key={i} card={c} large />)}
              {/* Placeholder slots */}
              {Array.from({ length: Math.max(0, 5 - communityCards.length) }).map((_, i) => (
                <CardSlot key={i} />
              ))}
            </div>
          </div>

          {/* Pot */}
          <div style={s.pot}>
            {pot > 0 && <span>🏆 Pot: ${(pot / 100).toFixed(2)}</span>}
          </div>
        </div>
      </div>

      {/* My hole cards + controls */}
      <div style={s.myArea}>
        <div style={s.myCards}>
          {myCards.map((c, i) => <CardFace key={i} card={c} large />)}
        </div>
        {!isSpectator && actionRequired && actionRequired.playerId === myPlayerId && (
          <BettingControls tableId={tableId} />
        )}
        {isSpectator && (
          <div style={s.specInfo}>Watching — click a table with an empty seat to play</div>
        )}
      </div>

      {/* Hand result overlay */}
      {lastResults.length > 0 && status === 'Complete' && (
        <div style={s.results}>
          {lastResults.filter(r => r.isWinner).map((r, i) => {
            const seat = seats.find(s => s.playerId === r.playerId);
            return (
              <div key={i} style={s.resultRow}>
                🏆 {seat?.displayName ?? 'Player'} wins ${(r.netAmount / 100).toFixed(2)}
                {r.handRank && ` (${r.handRank})`}
              </div>
            );
          })}
        </div>
      )}
    </div>
  );
}

function Avatar({ name, empty }: { name?: string; empty: boolean }) {
  if (empty) return <div style={{ ...s.avatar, background: '#1a3a5c', border: '1px dashed #2a5a8c' }} />;
  const initials = name?.slice(0, 2).toUpperCase() ?? '??';
  const hue      = name ? (name.charCodeAt(0) * 37) % 360 : 180;
  return (
    <div style={{ ...s.avatar, background: `hsl(${hue}, 50%, 35%)` }}>
      {initials}
    </div>
  );
}

function CardFace({ card, large }: { card: Card; large?: boolean }) {
  const sym = SUIT_SYM[card.suit] ?? card.suit;
  const col = SUIT_COL[card.suit] ?? '#000';
  const sz  = large ? s.cardLarge : s.card;
  return (
    <div style={{ ...sz, color: col }}>
      <div style={{ fontSize: large ? 16 : 12, fontWeight: 700, lineHeight: 1 }}>{card.rank}</div>
      <div style={{ fontSize: large ? 18 : 13, lineHeight: 1 }}>{sym}</div>
    </div>
  );
}

function CardBack() {
  return <div style={{ ...s.card, background: '#1a237e', border: '1px solid #3949ab' }} />;
}

function CardSlot() {
  return <div style={{ ...s.card, background: 'rgba(0,0,0,0.2)', border: '1px dashed rgba(255,255,255,0.1)' }} />;
}

// ── Styles ────────────────────────────────────────────────────────────────────
const s: Record<string, React.CSSProperties> = {
  page:         { background: '#071520', minHeight: '100vh', display: 'flex', flexDirection: 'column', color: '#fff', userSelect: 'none' },
  header:       { display: 'flex', alignItems: 'center', gap: 12, padding: '8px 16px', background: '#0a1929', borderBottom: '1px solid #1a3a5c' },
  backBtn:      { background: 'transparent', border: '1px solid #2a5a8c', color: '#7fb3d3', padding: '4px 12px', borderRadius: 4, cursor: 'pointer', fontSize: 12 },
  tableInfo:    { flex: 1, textAlign: 'center', color: '#7fb3d3', fontSize: 13 },
  specBadge:    { background: '#1a3a5c', padding: '3px 10px', borderRadius: 4, fontSize: 12, color: '#f1c40f' },
  feltWrap:     { flex: 1, display: 'flex', alignItems: 'center', justifyContent: 'center', padding: '12px 8px 0' },
  felt:         { position: 'relative', width: '100%', maxWidth: 680, height: 380, background: 'radial-gradient(ellipse at center, #1a6b3a 0%, #145530 70%, #0f3e22 100%)', borderRadius: '50%', border: '8px solid #3d2b1f', boxShadow: '0 0 60px rgba(0,0,0,0.8), inset 0 0 40px rgba(0,0,0,0.3)' },
  seat:         { position: 'absolute', display: 'flex', flexDirection: 'column', alignItems: 'center', gap: 2, minWidth: 70 },
  mySeat:       { filter: 'drop-shadow(0 0 8px rgba(241,196,15,0.6))' },
  activeSeat:   { filter: 'drop-shadow(0 0 10px rgba(39,174,96,0.9))' },
  avatar:       { width: 44, height: 44, borderRadius: '50%', display: 'flex', alignItems: 'center', justifyContent: 'center', fontSize: 14, fontWeight: 700, border: '2px solid rgba(255,255,255,0.2)' },
  seatName:     { fontSize: 11, maxWidth: 70, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap', textAlign: 'center' },
  seatStack:    { fontSize: 11, color: '#f1c40f', fontWeight: 700 },
  bet:          { position: 'absolute', top: -18, background: '#f1c40f', color: '#000', borderRadius: 4, padding: '1px 5px', fontSize: 10, fontWeight: 700 },
  dealer:       { position: 'absolute', top: -8, right: -8, background: '#fff', color: '#000', borderRadius: '50%', width: 18, height: 18, fontSize: 11, fontWeight: 900, display: 'flex', alignItems: 'center', justifyContent: 'center', zIndex: 10 },
  folded:       { fontSize: 9, color: '#c0392b', fontWeight: 700 },
  allin:        { fontSize: 9, color: '#e74c3c', fontWeight: 700 },
  cardRow:      { display: 'flex', gap: 2, marginTop: 2 },
  actionLabel:  { fontSize: 10, color: '#27ae60', fontWeight: 700, textTransform: 'uppercase' },
  community:    { position: 'absolute', top: '35%', left: '50%', transform: 'translate(-50%, -50%)', display: 'flex', flexDirection: 'column', alignItems: 'center', gap: 4 },
  communityLabel:{ fontSize: 10, color: 'rgba(255,255,255,0.5)', textTransform: 'uppercase', letterSpacing: 1 },
  pot:          { position: 'absolute', top: '62%', left: '50%', transform: 'translateX(-50%)', color: '#f1c40f', fontWeight: 700, fontSize: 15, whiteSpace: 'nowrap' },
  myArea:       { display: 'flex', flexDirection: 'column', alignItems: 'center', gap: 8, padding: '12px 16px 20px', background: '#0a1929', borderTop: '1px solid #1a3a5c' },
  myCards:      { display: 'flex', gap: 8 },
  card:         { background: '#fff', borderRadius: 6, border: '1px solid #ccc', width: 36, height: 50, display: 'flex', flexDirection: 'column', alignItems: 'center', justifyContent: 'center', boxShadow: '0 2px 4px rgba(0,0,0,0.5)' },
  cardLarge:    { background: '#fff', borderRadius: 8, border: '1px solid #ccc', width: 48, height: 68, display: 'flex', flexDirection: 'column', alignItems: 'center', justifyContent: 'center', boxShadow: '0 3px 8px rgba(0,0,0,0.6)' },
  specInfo:     { color: '#7fb3d3', fontSize: 13, padding: '8px 20px', background: '#0f2a40', borderRadius: 6 },
  results:      { position: 'fixed', top: '20%', left: '50%', transform: 'translateX(-50%)', background: 'rgba(0,0,0,0.9)', borderRadius: 10, padding: 20, border: '1px solid #f1c40f', zIndex: 100 },
  resultRow:    { color: '#f1c40f', fontWeight: 700, fontSize: 16, textAlign: 'center', marginBottom: 6 },
};
