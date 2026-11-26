import { configureStore } from '@reduxjs/toolkit';
import authReducer    from './authSlice';
import tableReducer   from './tableSlice';
import lobbyReducer   from './lobbySlice';

export const store = configureStore({
  reducer: { auth: authReducer, table: tableReducer, lobby: lobbyReducer }
});

export type RootState  = ReturnType<typeof store.getState>;
export type AppDispatch = typeof store.dispatch;
