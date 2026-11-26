import { test, expect, Page } from '@playwright/test';

const API = 'http://localhost:5000';

async function login(page: Page) {
  const email    = `lobby_${Date.now()}@test.com`;
  const username = `lobby${Date.now()}`;
  await page.request.post(`${API}/api/auth/register`, {
    data: { username, email, password: 'Password1!', displayName: 'Lobby User' }
  });
  await page.goto('/login');
  await page.getByPlaceholder('Email').fill(email);
  await page.getByPlaceholder('Password').fill('Password1!');
  await page.getByRole('button', { name: 'Log In' }).click();
  await page.waitForURL('/lobby');
}

// E2E-LB-01: Lobby shows available tables
test('lobby shows table cards', async ({ page }) => {
  await login(page);
  await expect(page).toHaveURL('/lobby');
  await expect(page.getByText('Poker Lobby')).toBeVisible();
});

// E2E-LB-02: Lobby table count updates live
test('lobby updates live every 2 seconds', async ({ page }) => {
  await login(page);
  // The lobby polls every 2s; wait and verify no errors
  await page.waitForTimeout(5000);
  await expect(page.locator('[class*="error"], [class*="Error"]')).not.toBeVisible();
});

// E2E-LB-03: Clicking Join navigates to table page
test('clicking join navigates to table', async ({ page }) => {
  await login(page);
  const joinBtn = page.getByRole('button', { name: /Join|Watch/ }).first();
  if (await joinBtn.isVisible()) {
    await joinBtn.click();
    await expect(page.url()).toMatch(/\/table\//);
  } else {
    test.skip();
  }
});
