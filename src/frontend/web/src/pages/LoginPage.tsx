import { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { authApi } from '../api/client';
import { useAuthStore } from '../stores/authStore';

export function LoginPage() {
  const [email, setEmail]       = useState('');
  const [password, setPassword] = useState('');
  const [error, setError]       = useState('');
  const { login } = useAuthStore();
  const navigate  = useNavigate();

  async function handleSubmit(e: React.FormEvent) {
    e.preventDefault();
    setError('');
    try {
      const { data } = await authApi.login({ email, password });
      login(data.accessToken, data.refreshToken, data.userId, data.displayName);
      navigate('/lobby');
    } catch (err: any) {
      setError(err.response?.data?.error ?? 'Login failed.');
    }
  }

  return (
    <div style={styles.container}>
      <form onSubmit={handleSubmit} style={styles.form}>
        <h1 style={styles.title}>♠ Poker Platform</h1>
        {error && <div style={styles.error}>{error}</div>}
        <input style={styles.input} type="email"    placeholder="Email"    value={email}    onChange={e => setEmail(e.target.value)}    required />
        <input style={styles.input} type="password" placeholder="Password" value={password} onChange={e => setPassword(e.target.value)} required />
        <button type="submit" style={styles.btn}>Log In</button>
        <div style={styles.link} onClick={() => navigate('/register')}>Don't have an account? Register</div>
      </form>
    </div>
  );
}

const styles = {
  container: { background: '#0d2137', minHeight: '100vh', display: 'flex', alignItems: 'center', justifyContent: 'center' } as const,
  form:      { background: '#1a3a5c', padding: 40, borderRadius: 12, width: 360, display: 'flex', flexDirection: 'column' as const, gap: 16 },
  title:     { textAlign: 'center' as const, color: '#f1c40f', fontSize: 28, fontWeight: 800, margin: 0 },
  error:     { background: '#c0392b', color: '#fff', padding: '10px 14px', borderRadius: 6, fontSize: 13 },
  input:     { padding: '12px 14px', borderRadius: 6, border: '1px solid #2a5a8c', background: '#0d2137', color: '#fff', fontSize: 15 } as const,
  btn:       { padding: '12px 0', background: '#f1c40f', border: 'none', borderRadius: 6, fontWeight: 800, fontSize: 16, cursor: 'pointer', color: '#0d2137' } as const,
  link:      { textAlign: 'center' as const, color: '#7fb3d3', cursor: 'pointer', fontSize: 13, marginTop: 4 },
};
