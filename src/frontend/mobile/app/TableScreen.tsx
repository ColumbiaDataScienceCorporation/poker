import React from 'react';
import { View, Text, TouchableOpacity, StyleSheet, ScrollView } from 'react-native';
import { useSelector, useDispatch } from 'react-redux';
import { useTableHub } from '../hooks/useTableHub';
import { gameApi } from '../api/client';
import type { RootState, AppDispatch } from '../stores/store';
import { setTable } from '../stores/tableSlice';

const SUIT_SYMBOLS: Record<string, string> = { Clubs: '♣', Diamonds: '♦', Hearts: '♥', Spades: '♠' };

export default function TableScreen({ route }: any) {
  const { tableId } = route.params as { tableId: string };
  const dispatch    = useDispatch<AppDispatch>();
  const { accessToken } = useSelector((s: RootState) => s.auth);
  const { myCards, communityCards, pot, status, actionRequired } = useSelector((s: RootState) => s.table);

  React.useEffect(() => { dispatch(setTable(tableId)); }, [tableId, dispatch]);
  useTableHub(tableId, accessToken);

  async function act(action: string, amount = 0) {
    await gameApi.postAction(tableId, { actionType: action, amount });
  }

  return (
    <View style={s.container}>
      {/* Felt */}
      <View style={s.felt}>
        <Text style={s.status}>{status} · Hand #{useSelector((s: RootState) => s.table.handNumber)}</Text>
        <View style={s.communityRow}>
          {communityCards.map((c, i) => (
            <View key={i} style={s.card}>
              <Text style={[s.cardRank, (c.suit === 'Diamonds' || c.suit === 'Hearts') && s.red]}>{c.rank}</Text>
              <Text style={[s.cardSuit, (c.suit === 'Diamonds' || c.suit === 'Hearts') && s.red]}>{SUIT_SYMBOLS[c.suit]}</Text>
            </View>
          ))}
        </View>
        <Text style={s.pot}>Pot: ${(pot / 100).toFixed(2)}</Text>
      </View>

      {/* Hole cards */}
      <View style={s.holeRow}>
        {myCards.map((c, i) => (
          <View key={i} style={[s.card, s.bigCard]}>
            <Text style={[s.cardRank, (c.suit === 'Diamonds' || c.suit === 'Hearts') && s.red, { fontSize: 20 }]}>{c.rank}</Text>
            <Text style={[s.cardSuit, (c.suit === 'Diamonds' || c.suit === 'Hearts') && s.red, { fontSize: 20 }]}>{SUIT_SYMBOLS[c.suit]}</Text>
          </View>
        ))}
      </View>

      {/* Controls */}
      {actionRequired && (
        <View style={s.controls}>
          {actionRequired.validActions.includes('Fold')  && <TouchableOpacity style={[s.btn, s.fold]}  onPress={() => act('Fold')}><Text style={s.btnText}>Fold</Text></TouchableOpacity>}
          {actionRequired.validActions.includes('Check') && <TouchableOpacity style={[s.btn, s.check]} onPress={() => act('Check')}><Text style={s.btnText}>Check</Text></TouchableOpacity>}
          {actionRequired.validActions.includes('Call')  && <TouchableOpacity style={[s.btn, s.call]}  onPress={() => act('Call', actionRequired.callAmount)}><Text style={s.btnText}>Call ${(actionRequired.callAmount / 100).toFixed(2)}</Text></TouchableOpacity>}
          {actionRequired.validActions.includes('Raise') && <TouchableOpacity style={[s.btn, s.raise]} onPress={() => act('Raise', actionRequired.minRaise)}><Text style={s.btnText}>Raise</Text></TouchableOpacity>}
          {actionRequired.validActions.includes('AllIn') && <TouchableOpacity style={[s.btn, s.allin]} onPress={() => act('AllIn', actionRequired.maxRaise)}><Text style={s.btnText}>All In</Text></TouchableOpacity>}
        </View>
      )}
    </View>
  );
}

const s = StyleSheet.create({
  container:    { flex: 1, backgroundColor: '#0d2137' },
  felt:         { backgroundColor: '#1a5c3a', margin: 12, borderRadius: 60, padding: 24, alignItems: 'center' },
  status:       { color: '#aaa', fontSize: 12, marginBottom: 12 },
  communityRow: { flexDirection: 'row', gap: 6, marginBottom: 10 },
  pot:          { color: '#f1c40f', fontWeight: '700', fontSize: 18 },
  holeRow:      { flexDirection: 'row', justifyContent: 'center', gap: 10, marginVertical: 16 },
  card:         { backgroundColor: '#fff', borderRadius: 6, padding: 6, alignItems: 'center', width: 44, height: 60 },
  bigCard:      { width: 55, height: 76 },
  cardRank:     { fontWeight: '700', fontSize: 15, color: '#222' },
  cardSuit:     { fontSize: 15, color: '#222' },
  red:          { color: '#c0392b' },
  controls:     { flexDirection: 'row', flexWrap: 'wrap', gap: 8, padding: 12, justifyContent: 'center' },
  btn:          { paddingVertical: 12, paddingHorizontal: 18, borderRadius: 8 },
  btnText:      { color: '#fff', fontWeight: '700', fontSize: 14 },
  fold:         { backgroundColor: '#c0392b' },
  check:        { backgroundColor: '#555' },
  call:         { backgroundColor: '#2980b9' },
  raise:        { backgroundColor: '#27ae60' },
  allin:        { backgroundColor: '#f39c12' },
});
