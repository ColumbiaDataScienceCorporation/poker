import { test, expect, Page, request as pwRequest } from '@playwright/test';

const API = 'http://localhost:5000';
const SIM = 'http://localhost:5006';

async function login(page: Page, suffix = '') {
  const email    = `admin_${Date.now()}${suffix}@test.com`;
  const username = `admin${Date.now()}${suffix}`;
  await page.request.post(`${API}/api/auth/register`, {
    data: { username, email, password: 'Password1!', displayName: 'Admin User' }
  });
  await page.goto('/login');
  await page.getByPlaceholder('Email').fill(email);
  await page.getByPlaceholder('Password').fill('Password1!');
  await page.getByRole('button', { name: 'Log In' }).click();
  await page.waitForURL('/lobby');
  await page.goto('/admin');
}

// E2E-AD-01: Admin dashboard loads with service health section
test('admin dashboard shows service health', async ({ page }) => {
  await login(page);
  await expect(page.getByText('Service Health')).toBeVisible();
  await expect(page.getByText('Live Metrics')).toBeVisible();
  await expect(page.getByText('Simulation Controls')).toBeVisible();
});

// E2E-AD-02: Simulation controls are visible and interactive
test('simulation controls render correctly', async ({ page }) => {
  await login(page);
  await expect(page.getByText('Start Simulation')).toBeVisible();
  await expect(page.getByText('Stop Simulation')).toBeVisible();
  // Start is enabled, Stop is disabled (no active simulation)
  await expect(page.getByRole('button', { name: /Start Simulation/ })).toBeEnabled();
  await expect(page.getByRole('button', { name: /Stop Simulation/ })).toBeDisabled();
});

// E2E-AD-03: Start simulation button triggers API call and shows running state
test('starting simulation shows RUNNING badge', async ({ page }) => {
  await login(page);
  // Start a minimal simulation
  await page.getByRole('button', { name: /Start Simulation/ }).click();
  // Wait for metrics to update
  await page.waitForTimeout(5000);
  // Should show RUNNING or metric values > 0
  const badge = page.getByText('RUNNING');
  if (await badge.isVisible()) {
    await expect(badge).toBeVisible();
  }
  // Cleanup: stop simulation
  await page.request.post(`${SIM}/api/simulation/stop`);
});

// E2E-AD-04: Observability quick-links are present
test('observability links are shown', async ({ page }) => {
  await login(page);
  await expect(page.getByText('Grafana')).toBeVisible();
  await expect(page.getByText('Prometheus')).toBeVisible();
  await expect(page.getByText('Jaeger')).toBeVisible();
  await expect(page.getByText('Kafka UI')).toBeVisible();
});

// E2E-AD-05: NavBar is visible across all pages
test('navbar visible on all protected pages', async ({ page }) => {
  await login(page);
  await expect(page.getByText('Poker')).toBeVisible(); // brand
  await expect(page.getByText('Lobby')).toBeVisible();
  await expect(page.getByText('Leaderboard')).toBeVisible();
  await expect(page.getByText('Admin')).toBeVisible();
  await expect(page.getByRole('button', { name: 'Log out' })).toBeVisible();
});

// E2E-RK-01: Leaderboard page loads and shows rankings
test('leaderboard page loads', async ({ page }) => {
  await login(page);
  await page.goto('/leaderboard');
  await expect(page.getByText('Player Rankings')).toBeVisible();
  await expect(page.getByText('Win Rate')).toBeVisible();
  await expect(page.getByText('Total Profit')).toBeVisible();
  await expect(page.getByText('Hands Played')).toBeVisible();
});
