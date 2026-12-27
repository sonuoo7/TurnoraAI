import { defineConfig } from '@playwright/test'
import process from 'node:process'

export default defineConfig({
  testDir: './e2e',
  workers: 1,
  timeout: 180_000,
  use: { channel: process.env.PLAYWRIGHT_CHANNEL, baseURL: 'http://localhost:5173', trace: 'off' },
})
