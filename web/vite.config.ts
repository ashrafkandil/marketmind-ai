import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

const apiTarget = process.env.MARKETMIND_API_URL ?? 'http://127.0.0.1:5081';

const proxy = {
  '/instruments': apiTarget,
  '/series': apiTarget,
  '/anomalies': apiTarget,
  '/health': apiTarget,
  '/diagnostics': apiTarget,
  '/ingestion': apiTarget,
};

export default defineConfig({
  plugins: [react()],
  server: {
    host: '127.0.0.1',
    port: 5175,
    strictPort: true,
    proxy,
  },
  preview: {
    host: '127.0.0.1',
    port: 5175,
    strictPort: true,
    proxy,
  },
});
