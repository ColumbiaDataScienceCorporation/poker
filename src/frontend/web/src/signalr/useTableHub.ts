import { useEffect, useRef } from 'react';
import * as signalR from '@microsoft/signalr';
import { useTableStore } from '../stores/tableStore';

const GAME_ENGINE_URL = import.meta.env.VITE_GAME_ENGINE_URL ?? 'http://localhost:5002';

export function useTableHub(tableId: string | null) {
  const connectionRef = useRef<signalR.HubConnection | null>(null);
  const updateFromEvent = useTableStore(s => s.updateFromEvent);

  useEffect(() => {
    if (!tableId) return;

    const token = localStorage.getItem('access_token') ?? '';
    const connection = new signalR.HubConnectionBuilder()
      .withUrl(`${GAME_ENGINE_URL}/hubs/table?access_token=${token}`)
      .withAutomaticReconnect([1000, 2000, 4000, 8000, 16000, 30000])
      .build();

    const events = ['CardsDealt', 'ActionRequired', 'PlayerActed', 'StreetAdvanced', 'PotUpdated', 'HandComplete', 'PlayerJoined', 'PlayerLeft'];
    events.forEach(e => connection.on(e, payload => updateFromEvent(e, payload)));

    connection.onreconnected(() => connection.invoke('JoinTable', tableId));

    connection.start()
      .then(() => connection.invoke('JoinTable', tableId))
      .catch(err => console.error('SignalR connection failed', err));

    connectionRef.current = connection;
    return () => { connection.stop(); };
  }, [tableId, updateFromEvent]);

  return connectionRef;
}
