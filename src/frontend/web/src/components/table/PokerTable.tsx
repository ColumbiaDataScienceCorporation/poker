import { useState, useEffect, useRef, useCallback } from 'react';
import { useNavigate } from 'react-router-dom';
import { useTableStore, type Card } from '../../stores/tableStore';
import { useTableHub } from '../../signalr/useTableHub';
import { BettingControls } from './BettingControls';
import { useAuthStore } from '../../stores/authStore';
import { getAvatarUrl, getDealerAvatar } from './avatars';
import { playCardDeal, playChipBet, playWin, playFold, toggleMute } from './sounds';

// 6 player seats arranged in a U-shape; top-centre is reserved for the dealer
const SEAT_POS = [
  { top: '12%', left: '20%',  tx: '-50%' }, // 0 upper-left
  { top: '12%', left: '80%',  tx: '-50%' }, // 1 upper-right
  { top: '50%', left: '92%',  tx: '-50%' }, // 2 mid-right
  { top: '80%', left: '70%',  tx: '-50%' }, // 3 lower-right
  { top: '80%', left: '30%',  tx: '-50%' }, // 4 lower-left
  { top: '50%', left: '8%',   tx: '-50%' }, // 5 mid-left
];

const SUIT_SYM: Record<string, string> = { Clubs: '♣', Diamonds: '♦', Hearts: '♥', Spades: '♠' };
const SUIT_COL: Record<string, string> = { Diamonds: '#e74c3c', Hearts: '#c0392b', Clubs: '#1a1a1a', Spades: '#1a1a1a' };
const RANK_DISPLAY: Record<string, string> = {
  Two: '2', Three: '3', Four: '4', Five: '5', Six: '6', Seven: '7', Eight: '8', Nine: '9',
  Ten: 'T', Jack: 'J', Queen: 'Q', King: 'K', Ace: 'A',
};
const STREET_LABEL: Record<string, string> = { PreFlop: '', Flop: 'FLOP', Turn: 'TURN', River: 'RIVER', Showdown: 'SHOWDOWN', Complete: '' };

interface DealingCard { id: string; card: Card; dx: number; dy: number; delay: number }

interface Props { tableId: string; isSpectator: boolean }

export function PokerTable({ tableId, isSpectator }: Props) {
  const navigate   = useNavigate();
  const { userId } = useAuthStore();
  useTableHub(tableId, isSpectator);

  const { myCards, communityCards, pot, status, seats, actionRequired,
          dealerSeat, handNumber, lastAction, lastResults } = useTableStore();

  const [dealingCards, setDealingCards]   = useState<DealingCard[]>([]);
  const [animatingBets, setAnimatingBets] = useState<Set<string>>(new Set());
  const [potPulse, setPotPulse]           = useState(false);
  const [winSeats, setWinSeats]           = useState<Set<string>>(new Set());
  const [soundOn, setSoundOn]             = useState(true);
  const dealerAvatarRef = useRef(getDealerAvatar());
  const feltRef         = useRef<HTMLDivElement>(null);

  // Trigger card deal animation when myCards or communityCards update
  useEffect(() => {
    if (myCards.length === 0 && communityCards.length === 0) return;
    const cy = (feltRef.current?.offsetHeight ?? 380) / 2;

    const cards: DealingCard[] = [];
    // Community cards dealt from center-ish
    communityCards.forEach((c, i) => {
      cards.push({ id: `comm-${i}-${handNumber}`, card: c, dx: 0, dy: 0, delay: i * 120 });
    });
    // My cards dealt from dealer position (top of felt)
    myCards.forEach((c, i) => {
      cards.push({ id: `hole-${i}-${handNumber}`, card: c, dx: 0, dy: -cy * 1.2, delay: i * 150 + 100 });
    });

    setDealingCards(cards);
    if (cards.length > 0) playCardDeal();
    const t = setTimeout(() => setDealingCards([]), 1200);
    return () => clearTimeout(t);
  }, [communityCards.length, myCards.length, handNumber]);

  // Animate chips when a bet action occurs
  useEffect(() => {
    if (!lastAction || !['Call','Raise','AllIn'].includes(lastAction.action)) return;
    const id = lastAction.playerId;
    setAnimatingBets(s => new Set([...s, id]));
    playChipBet();
    setPotPulse(true);
    setTimeout(() => {
      setAnimatingBets(s => { const n = new Set(s); n.delete(id); return n; });
      setPotPulse(false);
    }, 600);
  }, [lastAction]);

  // Sound + highlight winners
  useEffect(() => {
    if (lastResults.length === 0) return;
    const winners = new Set(lastResults.filter(r => r.netAmount > 0 && r.isWinner).map(r => r.playerId));
    setWinSeats(winners);
    if (winners.size > 0) playWin();
    const t = setTimeout(() => setWinSeats(new Set()), 3000);
    return () => clearTimeout(t);
  }, [lastResults]);

  // Sound on fold
  useEffect(() => {
    if (lastAction?.action === 'Fold') playFold();
  }, [lastAction]);

  const handleMute = useCallback(() => {
    const m = toggleMute();
    setSoundOn(!m);
  }, []);

  const myPlayerId = userId;
  const dealerAvatarUrl = dealerAvatarRef.current;

  // Compute SB and BB seat numbers from occupied seats relative to dealer button
  const occupiedNums = seats.filter(s => s.playerId).map(s => s.seatNumber).sort((a, b) => a - b);
  const dIdx  = occupiedNums.indexOf(dealerSeat);
  const sbSeat = dIdx >= 0 ? occupiedNums[(dIdx + 1) % occupiedNums.length] : -1;
  const bbSeat = dIdx >= 0 ? occupiedNums[(dIdx + 2) % occupiedNums.length] : -1;

  return (
    <div style={s.page}>
      {/* Top bar */}
      <div style={s.header}>
        <button style={s.backBtn} onClick={() => navigate('/lobby')}>← Lobby</button>
        <span style={s.info}>
          ♠ Texas Hold'em &nbsp;·&nbsp; Hand #{handNumber}
          {status && status !== 'Waiting' && ` &nbsp;·&nbsp; ${STREET_LABEL[status] || status}`}
        </span>
        <div style={{ display: 'flex', gap: 8 }}>
          {isSpectator && <span style={s.specBadge}>👁 Spectating</span>}
          <button style={s.muteBtn} onClick={handleMute} title="Toggle sound">
            {soundOn ? '🔊' : '🔇'}
          </button>
        </div>
      </div>

      {/* Felt */}
      <div style={s.feltWrap}>
        <div style={s.felt} ref={feltRef}>

          {/* Dealer figure — top-centre, above community cards */}
          <div style={s.dealerFigure} className={status === 'Dealing' ? 'dealer-idle' : ''}>
            <img src={dealerAvatarUrl} style={s.dealerAvatar} alt="Dealer"
                 onError={e => { (e.target as HTMLImageElement).src = ''; }} />
            <div style={s.dealerLabel}>Dealer</div>
          </div>

          {/* Player seats */}
          {SEAT_POS.map((pos, i) => {
            const seat      = seats[i];
            const isMe      = seat?.playerId === myPlayerId;
            const isActive  = actionRequired?.playerId === seat?.playerId;
            const isDealing = seat?.seatNumber === dealerSeat;
            const isFolded  = seat?.isFolded;
            const isWinner  = seat?.playerId ? winSeats.has(seat.playerId) : false;
            const isBetting = seat?.playerId ? animatingBets.has(seat.playerId) : false;
            const avatarUrl = seat?.displayName ? getAvatarUrl(seat.displayName, i) : null;

            return (
              <div key={i} style={{
                ...s.seat,
                position: 'absolute',
                top: pos.top, left: pos.left,
                transform: `translateX(${pos.tx})`,
                ...(isMe ? s.mySeat : {}),
                ...(isActive ? s.activeSeat : {}),
                ...(isWinner ? { animation: 'winFlash 1s ease-in-out 3' } : {}),
                opacity: isFolded ? 0.4 : 1,
              }}>
                {/* Dealer button */}
                {isDealing && <span style={s.dealerBtn}>D</span>}
                {/* SB / BB position badges */}
                {!isDealing && seat?.seatNumber === sbSeat && <span style={s.sbBadge}>SB</span>}
                {!isDealing && seat?.seatNumber === bbSeat && <span style={s.bbBadge}>BB</span>}

                {/* Avatar */}
                {avatarUrl && seat?.playerId ? (
                  <img src={avatarUrl} style={s.avatar} alt={seat.displayName}
                       onError={e => { (e.target as HTMLImageElement).style.display='none'; }} />
                ) : (
                  <div style={{ ...s.avatar, background: '#1a3a5c', border: '1px dashed #2a5a8c',
                               display: 'flex', alignItems: 'center', justifyContent: 'center',
                               fontSize: 11, color: '#7fb3d3' }}>
                    {seat?.displayName ? seat.displayName[0].toUpperCase() : '—'}
                  </div>
                )}

                {/* Name & stack */}
                <div style={s.seatName}>{seat?.displayName ?? (i + 1)}</div>
                {seat?.playerId && (
                  <div style={s.seatStack}>${((seat.stack ?? 0) / 100).toFixed(0)}</div>
                )}

                {/* Current bet chip */}
                {seat?.currentBet > 0 && !isFolded && (
                  <div style={{
                    ...s.betChip,
                    ...(isBetting ? { animation: 'chipBet 0.5s ease-in forwards' } : {})
                  }}>
                    ${(seat.currentBet / 100).toFixed(0)}
                  </div>
                )}

                {/* Action label */}
                {lastAction?.playerId === seat?.playerId && lastAction && (
                  <div style={{
                    ...s.actionLabel,
                    color: lastAction.action === 'Fold' ? '#e74c3c'
                         : lastAction.action === 'Raise' || lastAction.action === 'AllIn' ? '#f1c40f'
                         : '#27ae60',
                    animation: 'fadeAction 1.5s forwards',
                  }}>
                    {lastAction.action}{lastAction.amount > 0 ? ` $${(lastAction.amount/100).toFixed(0)}` : ''}
                  </div>
                )}

                {seat?.isAllIn && <div style={s.allInBadge}>ALL IN</div>}

                {/* Opponent hole cards (face-down) */}
                {seat?.playerId && !isMe && (
                  <div style={s.cardRow}>
                    {seat.cards
                      ? seat.cards.map((c, ci) => <CardFace key={ci} card={c} small />)
                      : [0,1].map(ci => <CardBack key={ci} small />)
                    }
                  </div>
                )}
              </div>
            );
          })}

          {/* Community cards with dealing animation */}
          <div style={s.community}>
            {status && STREET_LABEL[status] && (
              <div style={s.streetLabel}>{STREET_LABEL[status]}</div>
            )}
            <div style={s.communityRow}>
              {communityCards.map((c, i) => {
                const deal = dealingCards.find(d => d.id === `comm-${i}-${handNumber}`);
                return (
                  <div key={`comm-${i}`} style={{
                    '--dx': deal?.dx ?? 0,
                    '--dy': deal?.dy ?? 0,
                    '--rot': `${(Math.random() * 10 - 5).toFixed(1)}deg`,
                    animation: deal ? `dealCard 0.45s ${deal.delay}ms cubic-bezier(0.25,0.46,0.45,0.94) both` : undefined,
                  } as React.CSSProperties}>
                    <CardFace card={c} large />
                  </div>
                );
              })}
              {/* Empty slots */}
              {Array.from({ length: Math.max(0, 5 - communityCards.length) }).map((_, i) => (
                <CardSlot key={i} />
              ))}
            </div>
          </div>

          {/* Pot */}
          <div style={{ ...s.pot, animation: potPulse ? 'potGrow 0.4s ease-out' : undefined }}>
            {pot > 0 && `💰 $${(pot / 100).toFixed(2)}`}
          </div>
        </div>
      </div>

      {/* My hole cards */}
      <div style={s.myArea}>
        <div style={s.myCardsRow}>
          {myCards.map((c, i) => {
            const deal = dealingCards.find(d => d.id === `hole-${i}-${handNumber}`);
            return (
              <div key={i} style={{
                '--dx': 0, '--dy': deal?.dy ?? 0, '--rot': `${i === 0 ? -5 : 5}deg`,
                animation: deal ? `dealCard 0.5s ${deal.delay}ms cubic-bezier(0.25,0.46,0.45,0.94) both` : undefined,
              } as React.CSSProperties}>
                <CardFace card={c} large />
              </div>
            );
          })}
          {myCards.length === 0 && !isSpectator && status !== 'Waiting' && (
            <div style={s.waitingMsg}>Waiting for next hand…</div>
          )}
        </div>

        {!isSpectator && actionRequired && actionRequired.playerId === myPlayerId && (
          <BettingControls tableId={tableId} />
        )}
        {isSpectator && (
          <div style={s.specMsg}>Spectating — join a table with an empty seat to play</div>
        )}
      </div>

      {/* Win result overlay */}
      {lastResults.length > 0 && status === 'Complete' && (
        <div style={s.results}>
          {lastResults.filter(r => r.isWinner && r.netAmount > 0).map((r, i) => {
            const seat = seats.find(s => s.playerId === r.playerId);
            return (
              <div key={i} style={s.resultRow}>
                🏆 {seat?.displayName ?? 'Player'} wins ${(r.netAmount / 100).toFixed(2)}
                {r.handRank && <span style={{ fontSize: 13, color: '#7fb3d3' }}> · {r.handRank}</span>}
              </div>
            );
          })}
        </div>
      )}
    </div>
  );
}

// ── Sub-components ─────────────────────────────────────────────────────────────

function CardFace({ card, large, small }: { card: Card; large?: boolean; small?: boolean }) {
  const sym  = SUIT_SYM[card.suit]  ?? '?';
  const col  = SUIT_COL[card.suit]  ?? '#000';
  const disp = RANK_DISPLAY[card.rank] ?? String(card.rank);
  const sz   = large ? cardSz.large : small ? cardSz.small : cardSz.med;
  return (
    <div style={{ ...sz, color: col }}>
      <div style={{ fontSize: sz.width * 0.3, fontWeight: 800, lineHeight: 1 }}>{disp}</div>
      <div style={{ fontSize: sz.width * 0.35, lineHeight: 1 }}>{sym}</div>
    </div>
  );
}

function CardBack({ small }: { small?: boolean }) {
  const sz = small ? cardSz.small : cardSz.med;
  return <div style={{ ...sz, background: 'linear-gradient(135deg,#1a237e,#283593)', border: '1px solid #3949ab' }} />;
}

function CardSlot() {
  return <div style={{ ...cardSz.large, background: 'rgba(0,0,0,0.15)', border: '1px dashed rgba(255,255,255,0.1)' }} />;
}

const cardSz = {
  small: { width: 30, height: 42, borderRadius: 4, border: '1px solid #ccc', background: '#fff', display: 'flex' as const, flexDirection: 'column' as const, alignItems: 'center' as const, justifyContent: 'center' as const, boxShadow: '0 1px 3px rgba(0,0,0,0.5)', flexShrink: 0 },
  med:   { width: 36, height: 50, borderRadius: 5, border: '1px solid #ccc', background: '#fff', display: 'flex' as const, flexDirection: 'column' as const, alignItems: 'center' as const, justifyContent: 'center' as const, boxShadow: '0 2px 4px rgba(0,0,0,0.5)', flexShrink: 0 },
  large: { width: 50, height: 70, borderRadius: 7, border: '1px solid #ccc', background: '#fff', display: 'flex' as const, flexDirection: 'column' as const, alignItems: 'center' as const, justifyContent: 'center' as const, boxShadow: '0 3px 8px rgba(0,0,0,0.6)', flexShrink: 0 },
};

// ── Styles ─────────────────────────────────────────────────────────────────────
const s: Record<string, React.CSSProperties> = {
  page:         { background: '#071520', minHeight: '100vh', display: 'flex', flexDirection: 'column', color: '#fff' },
  header:       { display: 'flex', alignItems: 'center', gap: 8, padding: '8px 14px', background: '#0a1929', borderBottom: '1px solid #1a3a5c', flexShrink: 0 },
  backBtn:      { background: 'transparent', border: '1px solid #2a5a8c', color: '#7fb3d3', padding: '4px 10px', borderRadius: 4, cursor: 'pointer', fontSize: 12 },
  info:         { flex: 1, textAlign: 'center', color: '#7fb3d3', fontSize: 13 },
  specBadge:    { background: '#1a3a5c', padding: '3px 8px', borderRadius: 4, fontSize: 11, color: '#f1c40f' },
  muteBtn:      { background: 'transparent', border: '1px solid #2a5a8c', borderRadius: 4, padding: '3px 8px', cursor: 'pointer', fontSize: 15 },
  feltWrap:     { flex: 1, display: 'flex', alignItems: 'center', justifyContent: 'center', padding: '10px 8px 0' },
  felt:         { position: 'relative', width: '100%', maxWidth: 700, height: 380, background: 'radial-gradient(ellipse at 50% 40%, #1e7840 0%, #165f31 60%, #0f4522 100%)', borderRadius: '50%', border: '10px solid #3d2b1f', boxShadow: '0 0 60px rgba(0,0,0,0.9), inset 0 0 50px rgba(0,0,0,0.4)', overflow: 'visible' },
  dealerFigure: { position: 'absolute', top: '-58px', left: '50%', transform: 'translateX(-50%)', display: 'flex', flexDirection: 'column', alignItems: 'center', gap: 2, zIndex: 10 },
  dealerAvatar: { width: 48, height: 48, borderRadius: '50%', border: '2px solid gold', background: '#1a3a5c', objectFit: 'cover' },
  dealerLabel:  { fontSize: 10, color: 'gold', fontWeight: 700, background: 'rgba(0,0,0,0.6)', padding: '1px 5px', borderRadius: 3 },
  seat:         { display: 'flex', flexDirection: 'column', alignItems: 'center', gap: 2, minWidth: 68, zIndex: 5 },
  mySeat:       { filter: 'drop-shadow(0 0 10px rgba(241,196,15,0.7))' },
  activeSeat:   { filter: 'drop-shadow(0 0 12px rgba(39,174,96,1))' },
  avatar:       { width: 46, height: 46, borderRadius: '50%', objectFit: 'cover', border: '2px solid rgba(255,255,255,0.25)', background: '#1a3a5c' },
  dealerBtn:    { position: 'absolute', top: -8, right: -8, background: '#fff', color: '#000', borderRadius: '50%', width: 18, height: 18, fontSize: 10, fontWeight: 900, display: 'flex', alignItems: 'center', justifyContent: 'center', zIndex: 10 },
  sbBadge:      { position: 'absolute', top: -8, right: -8, background: '#3498db', color: '#fff', borderRadius: 4, padding: '1px 4px', fontSize: 9, fontWeight: 800, zIndex: 10 },
  bbBadge:      { position: 'absolute', top: -8, right: -8, background: '#e67e22', color: '#fff', borderRadius: 4, padding: '1px 4px', fontSize: 9, fontWeight: 800, zIndex: 10 },
  seatName:     { fontSize: 10, maxWidth: 68, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap', textAlign: 'center', color: '#ddd' },
  seatStack:    { fontSize: 11, color: '#f1c40f', fontWeight: 700 },
  betChip:      { position: 'absolute', top: -22, background: '#f39c12', color: '#000', borderRadius: '50%', width: 28, height: 28, fontSize: 9, fontWeight: 800, display: 'flex', alignItems: 'center', justifyContent: 'center', border: '2px solid #e67e22', zIndex: 8 },
  actionLabel:  { position: 'absolute', top: -32, fontSize: 11, fontWeight: 800, textShadow: '0 1px 3px rgba(0,0,0,0.8)', zIndex: 9, whiteSpace: 'nowrap' },
  allInBadge:   { fontSize: 8, background: '#e74c3c', color: '#fff', padding: '1px 4px', borderRadius: 3, fontWeight: 700 },
  cardRow:      { display: 'flex', gap: 2, marginTop: 2 },
  community:    { position: 'absolute', top: '38%', left: '50%', transform: 'translate(-50%, -50%)', display: 'flex', flexDirection: 'column', alignItems: 'center', gap: 5 },
  communityRow: { display: 'flex', gap: 5 },
  streetLabel:  { fontSize: 10, color: 'rgba(255,255,255,0.6)', textTransform: 'uppercase', letterSpacing: 2, textAlign: 'center' },
  pot:          { position: 'absolute', top: '61%', left: '50%', transform: 'translateX(-50%)', color: '#f1c40f', fontWeight: 800, fontSize: 16, whiteSpace: 'nowrap', textShadow: '0 2px 4px rgba(0,0,0,0.8)' },
  myArea:       { display: 'flex', flexDirection: 'column', alignItems: 'center', gap: 8, padding: '12px 16px 20px', background: '#0a1929', borderTop: '1px solid #1a3a5c', flexShrink: 0 },
  myCardsRow:   { display: 'flex', gap: 10 },
  waitingMsg:   { color: '#7fb3d3', fontSize: 13 },
  specMsg:      { color: '#7fb3d3', fontSize: 12, background: '#0f2a40', padding: '6px 16px', borderRadius: 6 },
  results:      { position: 'fixed', top: '18%', left: '50%', transform: 'translateX(-50%)', background: 'rgba(10,25,41,0.95)', borderRadius: 12, padding: '18px 28px', border: '2px solid gold', zIndex: 100, maxWidth: 400, textAlign: 'center' },
  resultRow:    { color: '#f1c40f', fontWeight: 800, fontSize: 17, marginBottom: 6 },
};
