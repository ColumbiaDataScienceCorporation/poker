import axios from 'axios';

const BASE_URL = process.env.EXPO_PUBLIC_API_URL ?? 'http://localhost:5000';

const api = axios.create({ baseURL: BASE_URL });

let _accessToken: string | null = null;
let _refreshToken: string | null = null;

export function setTokens(access: string, refresh: string) {
  _accessToken  = access;
  _refreshToken = refresh;
  api.defaults.headers.common['Authorization'] = `Bearer ${access}`;
}

api.interceptors.response.use(undefined, async err => {
  if (err.response?.status === 401 && _refreshToken) {
    try {
      const { data } = await axios.post(`${BASE_URL}/api/auth/refresh`, { refreshToken: _refreshToken });
      setTokens(data.accessToken, data.refreshToken);
      err.config.headers['Authorization'] = `Bearer ${data.accessToken}`;
      return api.request(err.config);
    } catch { _accessToken = _refreshToken = null; }
  }
  return Promise.reject(err);
});

export const authApi = {
  login:    (creds: { email: string; password: string }) => api.post('/api/auth/login', creds),
  register: (body: object) => api.post('/api/auth/register', body),
};

export const lobbyApi = {
  getTables: (params?: object) => api.get('/api/lobby/tables', { params }),
  joinTable: (id: string, body: object) => api.post(`/api/lobby/tables/${id}/join`, body),
  leaveTable:(id: string) => api.post(`/api/lobby/tables/${id}/leave`),
};

export const gameApi = {
  postAction: (tableId: string, body: { actionType: string; amount: number }) =>
    api.post(`/api/games/${tableId}/action`, body),
};

export const cashierApi = {
  getBalance:  () => api.get('/api/cashier/balance'),
  deposit:  (body: object) => api.post('/api/cashier/deposit', body),
  withdraw: (body: object) => api.post('/api/cashier/withdraw', body),
};

export default api;
