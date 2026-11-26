import axios from 'axios';

const api = axios.create({ baseURL: import.meta.env.VITE_API_URL ?? 'http://localhost:5000' });

// Attach JWT from localStorage to every request
api.interceptors.request.use(cfg => {
  const token = localStorage.getItem('access_token');
  if (token) cfg.headers.Authorization = `Bearer ${token}`;
  return cfg;
});

// Auto-refresh on 401
api.interceptors.response.use(undefined, async err => {
  if (err.response?.status === 401) {
    const refresh = localStorage.getItem('refresh_token');
    if (refresh) {
      try {
        const { data } = await axios.post(`${api.defaults.baseURL}/api/auth/refresh`, { refreshToken: refresh });
        localStorage.setItem('access_token',  data.accessToken);
        localStorage.setItem('refresh_token', data.refreshToken);
        err.config.headers.Authorization = `Bearer ${data.accessToken}`;
        return api.request(err.config);
      } catch { localStorage.clear(); window.location.href = '/login'; }
    }
  }
  return Promise.reject(err);
});

export default api;

export const authApi = {
  register: (body: { username: string; email: string; password: string; displayName: string }) =>
    api.post('/api/auth/register', body),
  login:    (body: { email: string; password: string }) =>
    api.post('/api/auth/login', body),
  logout:   () => api.post('/api/auth/logout'),
};

export const lobbyApi = {
  getTables: (params?: { type?: string; availableOnly?: boolean }) =>
    api.get('/api/lobby/tables', { params }),
  getTable:  (id: string) => api.get(`/api/lobby/tables/${id}`),
  joinTable: (id: string, body: { buyIn: number; displayName: string; seatNumber?: number }) =>
    api.post(`/api/lobby/tables/${id}/join`, body),
  leaveTable:(id: string) => api.post(`/api/lobby/tables/${id}/leave`),
};

export const gameApi = {
  getCurrentGame: (tableId: string) => api.get(`/api/games/${tableId}/current`),
  postAction: (tableId: string, body: { actionType: string; amount: number }) =>
    api.post(`/api/games/${tableId}/action`, body),
};

export const cashierApi = {
  getBalance:      () => api.get('/api/cashier/balance'),
  deposit:  (body: { amount: number; provider: string; paymentToken: string }) =>
    api.post('/api/cashier/deposit', body),
  withdraw: (body: { amount: number; destination: string }) =>
    api.post('/api/cashier/withdraw', body),
  getTransactions: (page = 1) => api.get('/api/cashier/transactions', { params: { page } }),
};
