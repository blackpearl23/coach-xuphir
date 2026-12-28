import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

const target = process.env.XUPHIR_SERVER ?? 'http://localhost:7420';

export default defineConfig({
  plugins: [react()],
  server: {
    host: true, // bisa dibuka dari HP di jaringan yang sama
    port: 5173,
    proxy: {
      '/api': target,
      '/ws': { target: target.replace(/^http/, 'ws'), ws: true },
    },
  },
});
