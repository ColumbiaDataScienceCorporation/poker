import { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { authApi } from '../api/client';
import { useAuthStore } from '../stores/authStore';

export function RegisterPage() {
  const [form, setForm] = useState({ username: '', email: '', password: '', displayName: '', countryCode: '' });
  const [error, setError] = useState('');
  const [loading, setLoading] = useState(false);
  const { login } = useAuthStore();
  const navigate  = useNavigate();

  const set = (k: keyof typeof form) => (e: React.ChangeEvent<HTMLInputElement>) =>
    setForm(f => ({ ...f, [k]: e.target.value }));

  async function handleSubmit(e: React.FormEvent) {
    e.preventDefault();
    setError('');
    setLoading(true);
    try {
      const { data } = await authApi.register(form);
      login(data.accessToken, data.refreshToken, data.userId, data.displayName);
      navigate('/lobby');
    } catch (err: any) {
      const errs = err.response?.data?.errors;
      setError(errs ? Object.values(errs).flat().join(' ') : 'Registration failed.');
    } finally { setLoading(false); }
  }

  return (
    <div style={s.container}>
      <form onSubmit={handleSubmit} style={s.form}>
        <h1 style={s.title}>♠ Create Account</h1>
        {error && <div style={s.error}>{error}</div>}
        <Input placeholder="Display Name" value={form.displayName} onChange={set('displayName')} required />
        <Input placeholder="Username"     value={form.username}    onChange={set('username')}    required />
        <Input placeholder="Email"        value={form.email}       onChange={set('email')}        type="email" required />
        <Input placeholder="Password (8+ chars)" value={form.password} onChange={set('password')} type="password" required />
        <Input placeholder="Country code (optional, e.g. GB)" value={form.countryCode} onChange={set('countryCode')} maxLength={2} />
        <button type="submit" style={s.btn} disabled={loading}>
          {loading ? 'Creating account…' : 'Register'}
        </button>
        <div style={s.link} onClick={() => navigate('/login')}>Already have an account? Log in</div>
      </form>
    </div>
  );
}

function Input(props: React.InputHTMLAttributes<HTMLInputElement>) {
  return <input style={s.input} autoComplete="off" {...props} />;
}

const s = {
  container: { background: '#0d2137', minHeight: '100vh', display: 'flex', alignItems: 'center', justifyContent: 'center' } as const,
  form:      { background: '#1a3a5c', padding: 40, borderRadius: 12, width: 380, display: 'flex', flexDirection: 'column' as const, gap: 14 },
  title:     { textAlign: 'center' as const, color: '#f1c40f', fontSize: 26, fontWeight: 800, margin: 0 },
  error:     { background: '#c0392b', color: '#fff', padding: '10px 14px', borderRadius: 6, fontSize: 13 },
  input:     { padding: '12px 14px', borderRadius: 6, border: '1px solid #2a5a8c', background: '#0d2137', color: '#fff', fontSize: 15 } as const,
  btn:       { padding: '12px 0', background: '#f1c40f', border: 'none', borderRadius: 6, fontWeight: 800, fontSize: 16, cursor: 'pointer', color: '#0d2137' } as const,
  link:      { textAlign: 'center' as const, color: '#7fb3d3', cursor: 'pointer', fontSize: 13 },
};
