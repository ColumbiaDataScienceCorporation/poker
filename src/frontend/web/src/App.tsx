import { BrowserRouter, Routes, Route, Navigate, Outlet } from 'react-router-dom';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { LoginPage }       from './pages/LoginPage';
import { RegisterPage }    from './pages/RegisterPage';
import { LobbyPage }       from './pages/LobbyPage';
import { TablePage }       from './pages/TablePage';
import { LeaderboardPage } from './pages/LeaderboardPage';
import { CashierPage }     from './pages/CashierPage';
import { ProfilePage }     from './pages/ProfilePage';
import { AdminDashboard }  from './pages/AdminDashboard';
import { PracticePage }    from './pages/PracticePage';
import { NavBar }          from './components/NavBar';
import { useAuthStore }    from './stores/authStore';

const qc = new QueryClient();

function ProtectedLayout() {
  const { isLoggedIn } = useAuthStore();
  if (!isLoggedIn) return <Navigate to="/login" replace />;
  return (
    <>
      <NavBar />
      <Outlet />
    </>
  );
}

export default function App() {
  return (
    <QueryClientProvider client={qc}>
      <BrowserRouter>
        <Routes>
          <Route path="/login"    element={<LoginPage />} />
          <Route path="/register" element={<RegisterPage />} />
          <Route element={<ProtectedLayout />}>
            <Route path="/lobby"          element={<LobbyPage />} />
            <Route path="/practice"       element={<PracticePage />} />
            <Route path="/table/:id"      element={<TablePage />} />
            <Route path="/leaderboard"    element={<LeaderboardPage />} />
            <Route path="/cashier"        element={<CashierPage />} />
            <Route path="/profile"        element={<ProfilePage />} />
            <Route path="/profile/:id"    element={<ProfilePage />} />
            <Route path="/admin"          element={<AdminDashboard />} />
          </Route>
          <Route path="*" element={<Navigate to="/lobby" replace />} />
        </Routes>
      </BrowserRouter>
    </QueryClientProvider>
  );
}
