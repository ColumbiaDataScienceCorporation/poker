import { defineConfig, devices } from '@playwright/test';

export default defineConfig({
  testDir:   '.',
  timeout:   30_000,
  retries:   1,
  reporter:  'html',
  use: {
    baseURL:          'http://localhost:5173',
    trace:            'on-first-retry',
    screenshot:       'only-on-failure',
  },
  projects: [
    { name: 'chromium', use: { ...devices['Desktop Chrome'] } },
    { name: 'firefox',  use: { ...devices['Desktop Firefox'] } },
  ],
  // Requires the full stack to be running via start-dev.sh
  webServer: undefined,
});
