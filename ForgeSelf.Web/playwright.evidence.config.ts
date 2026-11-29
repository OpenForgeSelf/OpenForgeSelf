import { defineConfig, devices } from '@playwright/test'

const baseURL = process.env.E2E_FRONTEND_URL
if (!baseURL) throw new Error('E2E_FRONTEND_URL 未设置。本配置不启动服务器。')

export default defineConfig({
  testDir: './e2e',
  fullyParallel: false,
  workers: 1,
  retries: 0,
  reporter: 'list',
  outputDir: '../.temp/agent-trust-evidence/test-results',
  use: {
    baseURL,
    trace: 'on',
  },
  projects: [
    {
      name: 'chromium',
      use: { ...devices['Desktop Chrome'], channel: 'chrome' },
    },
  ],
})
