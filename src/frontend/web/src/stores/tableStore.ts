import { create } from 'zustand';

export type ActionType = 'Fold' | 'Check' | 'Call' | 'Raise' | 'AllIn';
export type GameStatus = 'Waiting' | 'PreFlop' | 'Flop' | 'Turn' | 'River' | 'Showdown' | 'Complete';

export interface Card  { rank: string; suit: string }
export interface Seat  { seatNumber: number; playerId?: string; displayName?: string; stack: number; isFolded?: boolean; isAllIn?: boolean }
export interface SidePot { amount: number; eligiblePlayers: string[] }

interface ActionRequired {
  playerId:     string;
  validActions: ActionType[];
  callAmount:   number;
  minRaise:     number;
  maxRaise:     number;
  timeoutAt:    string;
}

interface TableState {
  tableId:        string | null;
  status:         GameStatus;
  handNumber:     number;
  seats:          Seat[];
  myCards:        Card[];
  communityCards: Card[];
  pot:            number;
  sidePots:       SidePot[];
  actionRequired: ActionRequired | null;
  lastAction:     { playerId: string; action: ActionType; amount: number } | null;

  setTable:         (tableId: string) => void;
  updateFromEvent:  (event: string, payload: unknown) => void;
  reset:            () => void;
}

const initial = {
  tableId: null, status: 'Waiting' as GameStatus, handNumber: 0,
  seats: [], myCards: [], communityCards: [], pot: 0, sidePots: [],
  actionRequired: null, lastAction: null,
};

export const useTableStore = create<TableState>(set => ({
  ...initial,

  setTable: tableId => set({ ...initial, tableId }),

  updateFromEvent(event, payload: any) {
    switch (event) {
      case 'CardsDealt':
        set({ myCards: payload.cards });
        break;
      case 'ActionRequired':
        set({ actionRequired: payload });
        break;
      case 'PlayerActed':
        set({ lastAction: { playerId: payload.playerId, action: payload.action, amount: payload.amount }, actionRequired: null });
        break;
      case 'StreetAdvanced':
        set({ communityCards: payload.communityCards, status: payload.street, actionRequired: null });
        break;
      case 'HandComplete':
        set({ status: 'Complete', actionRequired: null });
        break;
    }
  },

  reset: () => set(initial),
}));
