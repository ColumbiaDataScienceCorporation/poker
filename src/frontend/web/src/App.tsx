import { BrowserRouter, Routes, Route, Navigate } from 'react-router-dom';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { LoginPage }       from './pages/LoginPage';
import { LobbyPage }       from './pages/LobbyPage';
import { TablePage }       from './pages/TablePage';
import { LeaderboardPage } from './pages/LeaderboardPage';
import { useAuthStore }    from './stores/authStore';

const qc = new QueryClient();

function ProtectedRoute({ children }: { children: React.ReactNode }) {
  const { isLoggedIn } = useAuthStore();
  return isLoggedIn ? <>{children}</> : <Navigate to="/login" replace />;
}

export default function App() {
  return (
    <QueryClientProvider client={qc}>
      <BrowserRouter>
        <Routes>
          <Route path="/login"        element={<LoginPage />} />
          <Route path="/lobby"        element={<ProtectedRoute><LobbyPage /></ProtectedRoute>} />
          <Route path="/table/:id"    element={<ProtectedRoute><TablePage /></ProtectedRoute>} />
          <Route path="/leaderboard"  element={<ProtectedRoute><LeaderboardPage /></ProtectedRoute>} />
          <Route path="*"             element={<Navigate to="/lobby" replace />} />
        </Routes>
      </BrowserRouter>
    </QueryClientProvider>
  );
}
