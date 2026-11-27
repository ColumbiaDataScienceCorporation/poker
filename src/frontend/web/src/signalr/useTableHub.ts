import { useEffect, useRef } from 'react';
import * as signalR from '@microsoft/signalr';
import { useTableStore } from '../stores/tableStore';

export function useTableHub(tableId: string | null, isSpectator = false) {
  const connectionRef    = useRef<signalR.HubConnection | null>(null);
  const updateFromEvent  = useTableStore(s => s.updateFromEvent);

  useEffect(() => {
    if (!tableId) return;

    const token = localStorage.getItem('access_token') ?? '';
    const connection = new signalR.HubConnectionBuilder()
      .withUrl(`/hubs/table${token ? `?access_token=${token}` : ''}`)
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
