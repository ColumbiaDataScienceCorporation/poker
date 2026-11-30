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
  { top: '50%', left: '88%',  tx: '-50%' }, // 2 mid-right (moved inward from 92%)
  { top: '64%', left: '70%',  tx: '-50%' }, // 3 lower-right
  { top: '64%', left: '30%',  tx: '-50%' }, // 4 lower-left
  { top: '50%', left: '12%',  tx: '-50%' }, // 5 mid-left  (moved inward from 8%)
];
// Badge placement per seat: 'left' | 'right' | 'below'
const BADGE_DIR: Array<'left' | 'right' | 'below'> = ['left', 'right', 'right', 'below', 'below', 'left'];

const SUIT_SYM: Record<string, string> = { Clubs: '♣', Diamonds: '♦', Hearts: '♥', Spades: '♠' };
const SUIT_COL: Record<string, string> = { Diamonds: '#e74c3c', Hearts: '#c0392b', Clubs: '#1a1a1a', Spades: '#1a1a1a' };
const RANK_DISPLAY: Record<string, string> = {
  Two: '2', Three: '3', Four: '4', Five: '5', Six: '6', Seven: '7', Eight: '8', Nine: '9',
  Ten: 'T', Jack: 'J', Queen: 'Q', King: 'K', Ace: 'A',
};
const STREET_LABEL: Record<string, string> = { PreFlop: '', Flop: 'FLOP', Turn: 'TURN', River: 'RIVER', Showdown: 'SHOWDOWN', Complete: '' };

interface DealingCard { id: string; card: Card; dx: number; dy: number; delay: number }

interface Props {
  tableId:    string;
  isSpectator: boolean;
  tableName?: string;
  tableMeta?: { sb: number; bb: number; minBuyIn: number; maxBuyIn: number; tableType?: string };
  onLeave?:   () => void;
}

export function PokerTable({ tableId, isSpectator, tableName, tableMeta, onLeave }: Props) {
  const navigate   = useNavigate();
  const handleBack = onLeave ?? (() => navigate('/lobby'));
  const { userId } = useAuthStore();
  useTableHub(tableId, isSpectator);

  const { myCards, communityCards, pot, status, seats, actionRequired,
          dealerSeat, handNumber, lastAction, lastResults, handsWatched,
          seatActions, activePlayerId, contributions, nextHandAt } = useTableStore();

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

  // Self-heal: if status stays Complete for 8s (missed GameStarted relay), clear the winner overlay
  useEffect(() => {
    if (status !== 'Complete') return;
    const t = setTimeout(() => useTableStore.setState({ lastResults: [], status: 'Waiting' }), 8000);
    return () => clearTimeout(t);
  }, [status]);

  const handleMute = useCallback(() => {
    const m = toggleMute();
    setSoundOn(!m);
  }, []);

  const myPlayerId = userId?.toLowerCase() ?? null;
  // Case-insensitive comparison — Guid serialisation format may vary
  const isMyTurn = !!actionRequired && !!myPlayerId &&
    actionRequired.playerId.toLowerCase() === myPlayerId;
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
        <button style={s.backBtn} onClick={handleBack}>← Lobby</button>
        <span style={s.info}>
          {tableName && <span style={{ color: '#f1c40f', fontWeight: 800 }}>{tableName} &nbsp;·&nbsp; </span>}
          {tableMeta && (
            <span style={{ color: '#7fb3d3' }}>
              {tableMeta.tableType ?? 'Ring'} &nbsp;·&nbsp;
              ${(tableMeta.sb/100).toFixed(2)}/{(tableMeta.bb/100).toFixed(2)} &nbsp;·&nbsp;
              Buy-in ${(tableMeta.minBuyIn/100).toFixed(0)}–${(tableMeta.maxBuyIn/100).toFixed(0)}
              &nbsp;·&nbsp;
            </span>
          )}
          ♠ Hold'em &nbsp;·&nbsp; Hand #{handNumber}
          {status && status !== 'Waiting' && `  ·  ${STREET_LABEL[status] || status}`}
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
            const isMe      = !!seat?.playerId && !!myPlayerId &&
                              seat.playerId.toLowerCase() === myPlayerId;
            const isActive  = !!actionRequired?.playerId && !!seat?.playerId &&
                              actionRequired.playerId.toLowerCase() === seat.playerId.toLowerCase();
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
                {/* Countdown bar: show for the current active player (persists even when bot acts quickly) */}
                {seat?.playerId && !!activePlayerId &&
                  seat.playerId.toLowerCase() === activePlayerId.toLowerCase() &&
                  actionRequired?.timeoutAt && (
                  <ActiveTimer timeoutAt={actionRequired.timeoutAt} />
                )}

                {/* Dealer button */}
                {isDealing && <span style={s.dealerBtn}>D</span>}
                {/* SB / BB position badges */}
                {!isDealing && seat?.seatNumber === sbSeat && <span style={s.sbBadge}>SB</span>}
                {!isDealing && seat?.seatNumber === bbSeat && <span style={s.bbBadge}>BB</span>}

                {/* P&L badge — shown during the inter-hand pause */}
                {seat?.playerId && status === 'Complete' && contributions[seat.playerId] !== undefined && (() => {
                  const contributed = contributions[seat.playerId] ?? 0;
                  const won = lastResults.filter(r => r.isWinner && r.playerId.toLowerCase() === seat.playerId!.toLowerCase())
                                         .reduce((s, r) => s + r.netAmount, 0);
                  const net = won - contributed;
                  if (net === 0 && contributed === 0) return null;
                  return (
                    <div style={{
                      position: 'absolute', top: -22, left: '50%', transform: 'translateX(-50%)',
                      fontSize: 11, fontWeight: 800, whiteSpace: 'nowrap' as const,
                      color: net > 0 ? '#2ecc71' : net < 0 ? '#e74c3c' : '#aaa',
                      textShadow: '0 1px 3px rgba(0,0,0,0.9)', zIndex: 15,
                    }}>
                      {net > 0 ? '+' : ''}{(net / 100).toFixed(2)}
                    </div>
                  );
                })()}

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

                {/* Action label — removed; replaced by persistent statusBadge */}

                {seat?.isAllIn && <div style={s.allInBadge}>ALL IN</div>}

                {/* Persistent action status badge — direction varies by seat position */}
                {seat?.playerId && seatActions[seat.playerId] && !seat.isAllIn && (() => {
                  const dir = BADGE_DIR[i] ?? 'left';
                  const badgeStyle: React.CSSProperties = {
                    ...s.statusBadge,
                    ...(dir === 'left'  ? { left: -60, top: 23, transform: 'translateY(-50%)', right: undefined } : {}),
                    ...(dir === 'right' ? { right: -60, left: undefined, top: 23, transform: 'translateY(-50%)' } : {}),
                    ...(dir === 'below' ? { top: 'calc(100% + 6px)', left: '50%', transform: 'translateX(-50%)', right: undefined } : {}),
                    background: seatActions[seat.playerId].action === 'Fold'  ? '#c0392b'
                              : seatActions[seat.playerId].action === 'Raise' || seatActions[seat.playerId].action === 'AllIn' ? '#e67e22'
                              : seatActions[seat.playerId].action === 'Call'  ? '#2980b9'
                              : '#555',
                  };
                  return (
                    <div style={badgeStyle}>
                      {seatActions[seat.playerId].autoFolded ? '⏱ Timeout' : seatActions[seat.playerId].action}
                      {!seatActions[seat.playerId].autoFolded && seatActions[seat.playerId].amount > 0 ? ` $${(seatActions[seat.playerId].amount/100).toFixed(0)}` : ''}
                    </div>
                  );
                })()}

                {/* My hole cards face-up in my own seat; opponents' face-down */}
                {seat?.playerId && isMe && myCards.length > 0 && (
                  <div style={s.cardRow}>
                    {myCards.map((c, ci) => <CardFace key={ci} card={c} small />)}
                  </div>
                )}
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

          {/* Inter-hand countdown bar */}
          {nextHandAt && status === 'Complete' && (
            <NextHandTimer nextHandAt={nextHandAt} />
          )}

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

          {/* Win result overlay — positioned above the dealer figure inside the felt */}
          {lastResults.length > 0 && status === 'Complete' && handsWatched > 0 && (
            <div style={s.results}>
              {Object.values(
                lastResults.filter(r => r.isWinner && r.netAmount > 0).reduce((acc, r) => {
                  if (!acc[r.playerId]) acc[r.playerId] = { ...r };
                  else acc[r.playerId] = { ...acc[r.playerId], netAmount: acc[r.playerId].netAmount + r.netAmount };
                  return acc;
                }, {} as Record<string, typeof lastResults[0]>)
              ).map((r, i) => {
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
      </div>

      {/* Controls bar — betting buttons or status */}
      <div style={s.myArea}>
        {!isSpectator && isMyTurn && (
          <BettingControls tableId={tableId} />
        )}
        {!isSpectator && !isMyTurn && status !== 'Waiting' && myCards.length > 0 && (
          <div style={s.waitingMsg}>Waiting for your turn…</div>
        )}
        {!isSpectator && status === 'Waiting' && (
          <div style={s.waitingMsg}>Waiting for next hand…</div>
        )}
        {isSpectator && (
          <div style={s.specMsg}>Spectating — join a table with an empty seat to play</div>
        )}
      </div>

      {/* Win result overlay — group by player so multi-pot wins show as one line */}
      {lastResults.length > 0 && status === 'Complete' && handsWatched > 0 && (
        <div style={s.results}>
          {Object.values(
            lastResults.filter(r => r.isWinner && r.netAmount > 0).reduce((acc, r) => {
              if (!acc[r.playerId]) acc[r.playerId] = { ...r };
              else acc[r.playerId] = { ...acc[r.playerId], netAmount: acc[r.playerId].netAmount + r.netAmount };
              return acc;
            }, {} as Record<string, typeof lastResults[0]>)
          ).map((r, i) => {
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

function NextHandTimer({ nextHandAt }: { nextHandAt: number }) {
  const [pct, setPct] = useState(1);
  const [secs, setSecs] = useState(10);
  useEffect(() => {
    const total = nextHandAt - Date.now();
    if (total <= 0) return;
    const id = setInterval(() => {
      const left = Math.max(0, nextHandAt - Date.now());
      setPct(left / total);
      setSecs(Math.ceil(left / 1000));
      if (left === 0) clearInterval(id);
    }, 200);
    return () => clearInterval(id);
  }, [nextHandAt]);
  return (
    <div style={{ position: 'absolute', bottom: -60, left: '10%', right: '10%', zIndex: 20 }}>
      <div style={{ textAlign: 'center' as const, fontSize: 11, color: 'rgba(255,255,255,0.7)', marginBottom: 3 }}>
        Next hand in {secs}s
      </div>
      <div style={{ height: 6, background: 'rgba(255,255,255,0.15)', borderRadius: 3, overflow: 'hidden' }}>
        <div style={{ height: '100%', width: `${pct * 100}%`, background: '#3498db', borderRadius: 3, transition: 'width 0.2s linear' }} />
      </div>
    </div>
  );
}

function ActiveTimer({ timeoutAt }: { timeoutAt: string }) {
  const [pct, setPct] = useState(1);
  useEffect(() => {
    const deadline = new Date(timeoutAt).getTime();
    const total    = deadline - Date.now();
    if (total <= 0) return;
    const id = setInterval(() => {
      const left = Math.max(0, deadline - Date.now());
      setPct(left / total);
      if (left === 0) clearInterval(id);
    }, 200);
    return () => clearInterval(id);
  }, [timeoutAt]);
  const color = pct > 0.5 ? '#27ae60' : pct > 0.25 ? '#f39c12' : '#c0392b';
  return (
    <div style={{ position: 'absolute', top: -10, left: 0, right: 0, height: 4, background: '#1a3a5c', borderRadius: 2, overflow: 'hidden' }}>
      <div style={{ height: '100%', width: `${pct * 100}%`, background: color, transition: 'width 0.2s linear, background 0.3s' }} />
    </div>
  );
}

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
  feltWrap:     { flex: '0 0 auto', display: 'flex', alignItems: 'center', justifyContent: 'center', padding: '160px 8px 90px', height: 620 },
  felt:         { position: 'relative', width: '100%', maxWidth: 700, height: 380, background: 'radial-gradient(ellipse at 50% 40%, #1e7840 0%, #165f31 60%, #0f4522 100%)', borderRadius: '50%', border: '10px solid #3d2b1f', boxShadow: '0 0 60px rgba(0,0,0,0.9), inset 0 0 50px rgba(0,0,0,0.4)', overflow: 'visible' },
  dealerFigure: { position: 'absolute', top: '-50px', left: '50%', transform: 'translateX(-50%)', display: 'flex', flexDirection: 'column', alignItems: 'center', gap: 2, zIndex: 10 },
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
  statusBadge:  { position: 'absolute' as const, fontSize: 10, color: '#fff', padding: '2px 6px', borderRadius: 4, fontWeight: 700, whiteSpace: 'nowrap' as const, boxShadow: '0 1px 3px rgba(0,0,0,0.5)', zIndex: 15 },
  cardRow:      { display: 'flex', gap: 2, marginTop: 2 },
  community:    { position: 'absolute', top: '38%', left: '50%', transform: 'translate(-50%, -50%)', display: 'flex', flexDirection: 'column', alignItems: 'center', gap: 5 },
  communityRow: { display: 'flex', gap: 5 },
  streetLabel:  { fontSize: 10, color: 'rgba(255,255,255,0.6)', textTransform: 'uppercase', letterSpacing: 2, textAlign: 'center' },
  pot:          { position: 'absolute', top: '61%', left: '50%', transform: 'translateX(-50%)', color: '#f1c40f', fontWeight: 800, fontSize: 16, whiteSpace: 'nowrap', textShadow: '0 2px 4px rgba(0,0,0,0.8)' },
  myArea:       { display: 'flex', flexDirection: 'column', alignItems: 'center', gap: 8, padding: '12px 16px 20px', background: '#0a1929', borderTop: '1px solid #1a3a5c', flexShrink: 0 },
  myCardsRow:   { display: 'flex', gap: 10 },
  waitingMsg:   { color: '#7fb3d3', fontSize: 13 },
  specMsg:      { color: '#7fb3d3', fontSize: 12, background: '#0f2a40', padding: '6px 16px', borderRadius: 6 },
  results:      { position: 'absolute' as const, top: '-155px', left: '50%', transform: 'translateX(-50%)', background: 'rgba(10,25,41,0.97)', borderRadius: 12, padding: '14px 24px', border: '2px solid gold', zIndex: 100, width: 340, textAlign: 'center' as const },
  resultRow:    { color: '#f1c40f', fontWeight: 800, fontSize: 17, marginBottom: 6 },
};
