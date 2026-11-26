import { create } from 'zustand';

interface AuthState {
  userId:      string | null;
  displayName: string | null;
  isLoggedIn:  boolean;
  login: (accessToken: string, refreshToken: string, userId: string, displayName: string) => void;
  logout: () => void;
}

export const useAuthStore = create<AuthState>(set => ({
  userId:      localStorage.getItem('user_id'),
  displayName: localStorage.getItem('display_name'),
  isLoggedIn:  !!localStorage.getItem('access_token'),

  login(accessToken, refreshToken, userId, displayName) {
    localStorage.setItem('access_token',  accessToken);
    localStorage.setItem('refresh_token', refreshToken);
    localStorage.setItem('user_id',       userId);
    localStorage.setItem('display_name',  displayName);
    set({ userId, displayName, isLoggedIn: true });
  },

  logout() {
    localStorage.clear();
    set({ userId: null, displayName: null, isLoggedIn: false });
  }
}));
