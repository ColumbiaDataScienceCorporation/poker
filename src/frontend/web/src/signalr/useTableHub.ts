import { useEffect, useRef } from 'react';
import * as signalR from '@microsoft/signalr';
import axios from 'axios';
import { useTableStore } from '../stores/tableStore';

// Returns a valid access token, refreshing if expired or close to expiry
async function getValidToken(): Promise<string> {
  const token = localStorage.getItem('access_token') ?? '';
  if (!token) return '';
  try {
    const payload = JSON.parse(atob(token.split('.')[1]));
    if (payload.exp * 1000 < Date.now() + 60_000) {
      const refresh = localStorage.getItem('refresh_token');
      if (refresh) {
        const { data } = await axios.post('/api/auth/refresh', { refreshToken: refresh });
        localStorage.setItem('access_token',  data.accessToken);
        localStorage.setItem('refresh_token', data.refreshToken);
        return data.accessToken;
      }
    }
  } catch { /* fall through and return current token */ }
  return token;
}

export function useTableHub(tableId: string | null, isSpectator = false) {
  const connectionRef    = useRef<signalR.HubConnection | null>(null);
  const updateFromEvent  = useTableStore(s => s.updateFromEvent);

  useEffect(() => {
    if (!tableId) return;

    const connection = new signalR.HubConnectionBuilder()
      .withUrl('/hubs/table', { accessTokenFactory: getValidToken })
      .withAutomaticReconnect([1000, 2000, 4000, 8000, 16000, 30000])
      .build();

    const events = [
      'CardsDealt', 'ActionRequired', 'PlayerActed', 'StreetAdvanced',
      'PotUpdated', 'HandComplete', 'PlayerJoined', 'PlayerLeft',
      'TableClosed', 'BalanceUpdated', 'GameStarted', 'SpectatorJoined',
    ];
    events.forEach(e => connection.on(e, payload => updateFromEvent(e, payload)));

    connection.onreconnected(() => {
      const method = isSpectator ? 'JoinAsSpectator' : 'JoinTable';
      connection.invoke(method, tableId).catch(console.error);
    });

    const method = isSpectator ? 'JoinAsSpectator' : 'JoinTable';
    connection.start()
      .then(() => connection.invoke(method, tableId))
      .catch(err => console.error('SignalR connection failed', err));

    connectionRef.current = connection;
    return () => { connection.stop(); };
  }, [tableId, isSpectator, updateFromEvent]);

  return connectionRef;
}
