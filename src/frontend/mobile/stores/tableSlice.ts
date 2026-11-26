import { createSlice, PayloadAction } from '@reduxjs/toolkit';

type GameStatus = 'Waiting' | 'PreFlop' | 'Flop' | 'Turn' | 'River' | 'Showdown' | 'Complete';
interface Card { rank: string; suit: string }
interface ActionRequired { playerId: string; validActions: string[]; callAmount: number; minRaise: number; maxRaise: number; timeoutAt: string }

interface TableState {
  tableId:        string | null;
  status:         GameStatus;
  handNumber:     number;
  myCards:        Card[];
  communityCards: Card[];
  pot:            number;
  actionRequired: ActionRequired | null;
}

const initial: TableState = {
  tableId: null, status: 'Waiting', handNumber: 0,
  myCards: [], communityCards: [], pot: 0, actionRequired: null
};

export const tableSlice = createSlice({
  name: 'table',
  initialState: initial,
  reducers: {
    setTable:     (s, a: PayloadAction<string>) => ({ ...initial, tableId: a.payload }),
    cardsDealt:   (s, a: PayloadAction<{ cards: Card[] }>) => { s.myCards = a.payload.cards; },
    actionRequired: (s, a: PayloadAction<ActionRequired>) => { s.actionRequired = a.payload; },
    playerActed:  (s) => { s.actionRequired = null; },
    streetAdvanced: (s, a: PayloadAction<{ street: GameStatus; communityCards: Card[] }>) => {
      s.communityCards = a.payload.communityCards;
      s.status         = a.payload.street;
      s.actionRequired = null;
    },
    handComplete: (s) => { s.status = 'Complete'; s.actionRequired = null; },
    reset:        () => initial,
  }
});

export const { setTable, cardsDealt, actionRequired, playerActed, streetAdvanced, handComplete, reset } = tableSlice.actions;
export default tableSlice.reducer;
