import { createSlice, createAsyncThunk } from '@reduxjs/toolkit';
import { lobbyApi } from '../api/client';

export const fetchTables = createAsyncThunk('lobby/fetchTables', async () => {
  const { data } = await lobbyApi.getTables();
  return data;
});

const lobbySlice = createSlice({
  name: 'lobby',
  initialState: { tables: [] as any[], loading: false, error: null as string | null },
  reducers: {},
  extraReducers: builder => {
    builder
      .addCase(fetchTables.pending,   s => { s.loading = true; })
      .addCase(fetchTables.fulfilled, (s, a) => { s.loading = false; s.tables = a.payload; })
      .addCase(fetchTables.rejected,  (s, a) => { s.loading = false; s.error = a.error.message ?? 'Failed'; });
  }
});

export default lobbySlice.reducer;
