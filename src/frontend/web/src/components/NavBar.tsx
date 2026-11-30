import { useNavigate, useLocation } from 'react-router-dom';
import { useAuthStore } from '../stores/authStore';
import { authApi } from '../api/client';

export function NavBar() {
  const navigate = useNavigate();
  const location = useLocation();
  const { displayName, logout } = useAuthStore();

  const active = (path: string) => location.pathname.startsWith(path);

  async function handleLogout() {
    await authApi.logout().catch(() => {});
    logout();
    navigate('/login');
  }

  return (
    <nav style={s.nav}>
      <span style={s.brand} onClick={() => navigate('/lobby')}>♠ Poker</span>
      <div style={s.links}>
        <NavLink label="Lobby"       path="/lobby"       active={active('/lobby')} />
        <NavLink label="Practice"    path="/practice"    active={active('/practice')} highlight />
        <NavLink label="Leaderboard" path="/leaderboard" active={active('/leaderboard')} />
        <NavLink label="Cashier"     path="/cashier"     active={active('/cashier')} />
        <NavLink label="Admin"       path="/admin"       active={active('/admin')} />
      </div>
      <div style={s.user}>
        <span style={s.displayName} onClick={() => navigate('/profile')} title="View profile">
          {displayName}
        </span>
        <button style={s.logoutBtn} onClick={handleLogout}>Log out</button>
      </div>
    </nav>
  );
}

function NavLink({ label, path, active, highlight }: { label: string; path: string; active: boolean; highlight?: boolean }) {
  const navigate = useNavigate();
  return (
    <span style={{ ...s.link, ...(active ? s.linkActive : {}), ...(highlight ? s.linkHighlight : {}) }}
      onClick={() => navigate(path)}>
      {highlight ? '🎯 ' : ''}{label}
    </span>
  );
}

const s = {
  nav:         { background: '#0a1929', display: 'flex', alignItems: 'center', padding: '0 20px', height: 52, gap: 16, borderBottom: '1px solid #1a3a5c' } as const,
  brand:       { color: '#f1c40f', fontWeight: 800, fontSize: 20, cursor: 'pointer', marginRight: 8 } as const,
  links:       { display: 'flex', gap: 4, flex: 1 } as const,
  link:        { color: '#7fb3d3', padding: '6px 14px', borderRadius: 6, cursor: 'pointer', fontSize: 14 } as const,
  linkActive:    { background: '#1a3a5c', color: '#fff' } as const,
  linkHighlight: { color: '#f1c40f', fontWeight: 700 } as const,
  user:        { display: 'flex', alignItems: 'center', gap: 12 } as const,
  displayName: { color: '#aaa', fontSize: 13 } as const,
  logoutBtn:   { background: 'transparent', border: '1px solid #2a5a8c', color: '#7fb3d3', padding: '4px 12px', borderRadius: 4, cursor: 'pointer', fontSize: 12 } as const,
};
