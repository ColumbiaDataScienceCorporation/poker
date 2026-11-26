import { useEffect, useRef } from 'react';
import * as signalR from '@microsoft/signalr';
import { useDispatch } from 'react-redux';
import { cardsDealt, actionRequired, playerActed, streetAdvanced, handComplete } from '../stores/tableSlice';
import type { AppDispatch } from '../stores/store';

const GAME_HUB_URL = (process.env.EXPO_PUBLIC_GAME_ENGINE_URL ?? 'http://localhost:5002') + '/hubs/table';

export function useTableHub(tableId: string | null, accessToken: string | null) {
  const dispatch = useDispatch<AppDispatch>();
  const connRef  = useRef<signalR.HubConnection | null>(null);

  useEffect(() => {
    if (!tableId || !accessToken) return;

    const conn = new signalR.HubConnectionBuilder()
      .withUrl(`${GAME_HUB_URL}?access_token=${accessToken}`)
      .withAutomaticReconnect([1000, 2000, 4000, 8000, 30000])
      .build();

    conn.on('CardsDealt',      p => dispatch(cardsDealt(p)));
    conn.on('ActionRequired',  p => dispatch(actionRequired(p)));
    conn.on('PlayerActed',     () => dispatch(playerActed()));
    conn.on('StreetAdvanced',  p => dispatch(streetAdvanced(p)));
    conn.on('HandComplete',    () => dispatch(handComplete()));
    conn.onreconnected(() => conn.invoke('JoinTable', tableId));

    conn.start()
      .then(() => conn.invoke('JoinTable', tableId))
      .catch(e => console.error('SignalR failed:', e));

    connRef.current = conn;
    return () => { conn.stop(); };
  }, [tableId, accessToken, dispatch]);

  return connRef;
}
