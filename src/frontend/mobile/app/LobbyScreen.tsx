import React, { useEffect } from 'react';
import { View, Text, FlatList, TouchableOpacity, StyleSheet, ActivityIndicator, RefreshControl } from 'react-native';
import { useDispatch, useSelector } from 'react-redux';
import { fetchTables } from '../stores/lobbySlice';
import type { AppDispatch, RootState } from '../stores/store';

export default function LobbyScreen({ navigation }: any) {
  const dispatch = useDispatch<AppDispatch>();
  const { tables, loading } = useSelector((s: RootState) => s.lobby);

  useEffect(() => {
    dispatch(fetchTables());
    const interval = setInterval(() => dispatch(fetchTables()), 2000);
    return () => clearInterval(interval);
  }, [dispatch]);

  return (
    <View style={s.container}>
      <Text style={s.title}>Lobby</Text>
      <FlatList
        data={tables}
        keyExtractor={t => t.id}
        refreshControl={<RefreshControl refreshing={loading} onRefresh={() => dispatch(fetchTables())} />}
        renderItem={({ item: t }) => (
          <TouchableOpacity style={s.card} onPress={() => navigation.navigate('Table', { tableId: t.id })}>
            <Text style={s.cardName}>{t.name}</Text>
            <View style={s.row}>
              <Text style={s.label}>Stakes</Text>
              <Text style={s.value}>${t.smallBlind / 100}/${t.bigBlind / 100}</Text>
            </View>
            <View style={s.row}>
              <Text style={s.label}>Players</Text>
              <Text style={s.value}>{t.playerCount}/{t.maxSeats}</Text>
            </View>
            <View style={s.row}>
              <Text style={s.label}>Buy-in</Text>
              <Text style={s.value}>${t.minBuyIn / 100}–${t.maxBuyIn / 100}</Text>
            </View>
            <TouchableOpacity style={s.joinBtn}>
              <Text style={s.joinText}>{t.playerCount < t.maxSeats ? 'Join' : 'Watch'}</Text>
            </TouchableOpacity>
          </TouchableOpacity>
        )}
      />
    </View>
  );
}

const s = StyleSheet.create({
  container: { flex: 1, backgroundColor: '#0d2137' },
  title:     { color: '#f1c40f', fontSize: 24, fontWeight: '800', padding: 16 },
  card:      { backgroundColor: '#1a3a5c', margin: 8, borderRadius: 10, padding: 14 },
  cardName:  { color: '#f1c40f', fontSize: 17, fontWeight: '700', marginBottom: 8 },
  row:       { flexDirection: 'row', justifyContent: 'space-between', marginBottom: 4 },
  label:     { color: '#aaa', fontSize: 13 },
  value:     { color: '#fff', fontSize: 13 },
  joinBtn:   { backgroundColor: '#27ae60', borderRadius: 6, padding: 10, alignItems: 'center', marginTop: 8 },
  joinText:  { color: '#fff', fontWeight: '700' },
});
