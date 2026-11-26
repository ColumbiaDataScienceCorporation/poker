import React, { useState } from 'react';
import { View, Text, TextInput, TouchableOpacity, StyleSheet, Alert } from 'react-native';
import { useDispatch, useSelector } from 'react-redux';
import { login } from '../stores/authSlice';
import { setTokens } from '../api/client';
import type { AppDispatch, RootState } from '../stores/store';

export default function LoginScreen({ navigation }: any) {
  const [email, setEmail]       = useState('');
  const [password, setPassword] = useState('');
  const dispatch = useDispatch<AppDispatch>();
  const { loading, error } = useSelector((s: RootState) => s.auth);

  async function handleLogin() {
    const result = await dispatch(login({ email, password }));
    if (login.fulfilled.match(result)) {
      setTokens(result.payload.accessToken, result.payload.refreshToken);
      navigation.replace('Lobby');
    } else {
      Alert.alert('Login Failed', error ?? 'Invalid credentials');
    }
  }

  return (
    <View style={s.container}>
      <Text style={s.title}>♠ Poker Platform</Text>
      <TextInput style={s.input} placeholder="Email"    placeholderTextColor="#666"
        value={email}    onChangeText={setEmail}    keyboardType="email-address" autoCapitalize="none" />
      <TextInput style={s.input} placeholder="Password" placeholderTextColor="#666"
        value={password} onChangeText={setPassword} secureTextEntry />
      <TouchableOpacity style={s.btn} onPress={handleLogin} disabled={loading}>
        <Text style={s.btnText}>{loading ? 'Logging in…' : 'Log In'}</Text>
      </TouchableOpacity>
    </View>
  );
}

const s = StyleSheet.create({
  container: { flex: 1, backgroundColor: '#0d2137', justifyContent: 'center', padding: 24 },
  title:     { color: '#f1c40f', fontSize: 32, fontWeight: '800', textAlign: 'center', marginBottom: 32 },
  input:     { backgroundColor: '#1a3a5c', color: '#fff', borderRadius: 8, padding: 14, marginBottom: 14, fontSize: 16 },
  btn:       { backgroundColor: '#f1c40f', borderRadius: 8, padding: 16, alignItems: 'center', marginTop: 8 },
  btnText:   { color: '#0d2137', fontWeight: '800', fontSize: 17 },
});
