import { defineConfig } from 'vitest/config';
import react from '@vitejs/plugin-react';

export default defineConfig({
  plugins: [react()],
  server: {
    proxy: {
      '/api': 'http://localhost:5000',
      '/hubs': { target: 'http://localhost:5000', ws: true },
    },
  },
  test: {
    environment: 'jsdom',
    setupFiles: './src/test/setup.ts',
    globals: true,
    // Saat testi makine diliminden bağımsız olsun (plan 0003, I-1); kanıt yolu ./scripts/check
    // frontend-test adımında TZ=UTC'i süreç başında da sabitler.
    env: { TZ: 'UTC' },
  },
});
