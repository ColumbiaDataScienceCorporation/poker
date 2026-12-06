import { create } from 'zustand';

export type ActionType = 'Fold' | 'Check' | 'Call' | 'Raise' | 'AllIn';
export type GameStatus = 'Waiting' | 'Dealing' | 'PreFlop' | 'Flop' | 'Turn' | 'River' | 'Showdown' | 'Complete';

export interface Card    { rank: string; suit: string }
export interface SidePot { amount: number; eligiblePlayers: string[] }

export interface Seat {
  seatNumber:   number;
  playerId?:    string;
  displayName?: string;
  stack:        number;
  currentBet:   number;
  isFolded:     boolean;
  isAllIn:      boolean;
  isDealer:     boolean;
  cards?:       Card[];
}

interface ActionRequired {
  playerId:     string;
  validActions: ActionType[];
  callAmount:   number;
  minRaise:     number;
  maxRaise:     number;
  stack:        number;
  timeoutAt:    string;
}

interface HandResult { playerId: string; netAmount: number; handRank?: string; isWinner: boolean }

interface TableState {
  tableId:        string | null;
  status:         GameStatus;
  handNumber:     number;
  dealerSeat:     number;
  seats:          Seat[];
  myCards:        Card[];
  communityCards: Card[];
  pot:            number;
  sidePots:       SidePot[];
  actionRequired: ActionRequired | null;
  lastAction:     { playerId: string; action: ActionType; amount: number } | null;
  lastResults:    HandResult[];
  handsWatched:   number;  // increments on each GameStarted; winner overlay only shows when > 0
  seatActions:    Record<string, { action: ActionType; amount: number; autoFolded?: boolean }>;
  activePlayerId: string | null;  // last player whose turn it was; persists until replaced
  contributions:  Record<string, number>;  // how much each player put in this hand (cents)
  nextHandAt:     number | null;           // ms timestamp when next hand starts

  setTable:        (tableId: string) => void;
  setSeats:        (seats: Seat[]) => void;
  updateFromEvent: (event: string, payload: unknown) => void;
  reset:           () => void;
}

const initial: Omit<TableState, 'setTable' | 'setSeats' | 'updateFromEvent' | 'reset'> = {
  tableId: null, status: 'Waiting', handNumber: 0, dealerSeat: 0,
  seats: [], myCards: [], communityCards: [], pot: 0, sidePots: [],
  actionRequired: null, lastAction: null, lastResults: [], handsWatched: 0, seatActions: {}, activePlayerId: null, contributions: {}, nextHandAt: null,
};

export const useTableStore = create<TableState>(set => ({
  ...initial,

  setTable: tableId => set({ ...initial, tableId }),

  setSeats: seats => set({ seats }),

  updateFromEvent(event, payload: any) {
    switch (event) {
      case 'CardsDealt':
        set({ myCards: payload.cards ?? [] });
        break;
      case 'ActionRequired':
        set({ actionRequired: payload, activePlayerId: payload.playerId });
        break;
      case 'PlayerActed':
        set(s => ({
          // Only clear actionRequired if it still belongs to the player who just acted
          // (a newer ActionRequired may have already arrived for the next player)
          actionRequired: s.actionRequired?.playerId?.toLowerCase() === payload.playerId?.toLowerCase()
            ? null : s.actionRequired,
          lastAction: { playerId: payload.playerId, action: payload.action, amount: payload.amount ?? 0 },
          seatActions: { ...s.seatActions, [payload.playerId]: { action: payload.action, amount: payload.amount ?? 0, autoFolded: payload.autoFolded ?? false } },
          seats: s.seats.map(seat =>
            seat.playerId !== payload.playerId ? seat : {
              ...seat,
              currentBet: payload.action === 'Fold' ? seat.currentBet : (payload.amount ?? seat.currentBet),
              isFolded:   payload.action === 'Fold' ? true : seat.isFolded,
              isAllIn:    payload.action === 'AllIn' ? true : seat.isAllIn,
            }
          ),
          pot: s.pot + (payload.amount ?? 0),
        }));
        break;
      case 'StreetAdvanced':
        set(s => ({
          communityCards: payload.communityCards ?? [],
          status: payload.street as GameStatus,
          actionRequired: null,
          seats: s.seats.map(seat => ({ ...seat, currentBet: 0 })),
        }));
        break;
      case 'GameStarted':
        set(s => ({
          status: 'PreFlop',
          handNumber: payload.handNumber ?? s.handNumber + 1,
          dealerSeat: payload.dealerSeat ?? 0,
          communityCards: [],
          // Don't clear myCards here — CardsDealt fires in parallel and may arrive first;
          // clearing here would wipe cards the user just received. Clear on HandComplete instead.
          lastResults: [],
          pot: (payload.smallBlind ?? 0) + (payload.bigBlind ?? 0),  // blind posts aren't PlayerActed events
          handsWatched: s.handsWatched + 1,
          seatActions: {},
          contributions: {},
          nextHandAt: null,
          // Merge into existing seats to preserve positions; fall back to sorted create when seats array is empty
          seats: s.seats.length > 0
            ? s.seats.map(seat => {
                const gs = (payload.seats ?? []).find((g: any) => g.seatNumber === seat.seatNumber);
                return {
                  ...seat,
                  isFolded: false, isAllIn: false, currentBet: 0, cards: undefined,
                  isDealer: seat.seatNumber === payload.dealerSeat,
                  ...(gs ? { playerId: gs.playerId, displayName: gs.displayName, stack: gs.stack ?? 0 } : {}),
                };
              })
            : (payload.seats ?? []).map((gs: any) => ({
                seatNumber: gs.seatNumber, playerId: gs.playerId, displayName: gs.displayName,
                stack: gs.stack ?? 0, currentBet: 0, isFolded: false, isAllIn: false,
                isDealer: gs.seatNumber === payload.dealerSeat, cards: undefined,
              })).sort((a: any, b: any) => a.seatNumber - b.seatNumber),
        }));
        break;
      case 'HandComplete':
        set(s => ({
          status: 'Complete',
          actionRequired: null,
          // Don't clear myCards here — keep them visible until CardsDealt for the next hand overwrites them
          lastResults: s.handsWatched > 0 ? (payload.results ?? []) : [],
          contributions: payload.contributions ?? {},
          nextHandAt: Date.now() + 10_000,
          seats: s.seats.map(seat => {
            if (!seat.playerId) return seat;
            const finalStack = payload.finalStacks?.[seat.playerId];
            const cards = payload.showdownHands?.[seat.playerId];
            return { ...seat, ...(finalStack !== undefined ? { stack: finalStack } : {}), ...(cards ? { cards } : {}) };
          }),
        }));
        break;
      case 'PlayerJoined':
        set(s => ({ seats: s.seats.map(seat =>
          seat.seatNumber === payload.seatNumber
            ? { ...seat, playerId: payload.playerId, displayName: payload.displayName, stack: payload.stack ?? seat.stack, isFolded: false, isAllIn: false, currentBet: 0 }
            : seat
        )}));
        break;
      case 'PlayerLeft':
        set(s => ({ seats: s.seats.map(seat =>
          seat.seatNumber === payload.seatNumber
            ? { ...seat, playerId: undefined, displayName: undefined, stack: 0 }
            : seat
        )}));
        break;
    }
  },

  reset: () => set({ ...initial }),
}));
