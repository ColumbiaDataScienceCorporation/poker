import { createSlice, createAsyncThunk, PayloadAction } from '@reduxjs/toolkit';
import { authApi } from '../api/client';

interface AuthState {
  userId:      string | null;
  displayName: string | null;
  accessToken: string | null;
  refreshToken:string | null;
  loading:     boolean;
  error:       string | null;
}

const initial: AuthState = {
  userId: null, displayName: null, accessToken: null, refreshToken: null,
  loading: false, error: null
};

export const login = createAsyncThunk(
  'auth/login',
  async (creds: { email: string; password: string }) => {
    const { data } = await authApi.login(creds);
    return data;
  }
);

export const authSlice = createSlice({
  name: 'auth',
  initialState: initial,
  reducers: {
    logout: () => initial,
    tokenRefreshed: (state, action: PayloadAction<{ accessToken: string; refreshToken: string }>) => {
      state.accessToken  = action.payload.accessToken;
      state.refreshToken = action.payload.refreshToken;
    }
  },
  extraReducers: builder => {
    builder
      .addCase(login.pending,  state => { state.loading = true; state.error = null; })
      .addCase(login.fulfilled, (state, action) => {
        state.loading      = false;
        state.userId       = action.payload.userId;
        state.displayName  = action.payload.displayName;
        state.accessToken  = action.payload.accessToken;
        state.refreshToken = action.payload.refreshToken;
      })
      .addCase(login.rejected, (state, action) => {
        state.loading = false;
        state.error   = action.error.message ?? 'Login failed';
      });
  }
});

export const { logout, tokenRefreshed } = authSlice.actions;
export default authSlice.reducer;
