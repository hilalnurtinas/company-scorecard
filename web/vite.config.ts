import react from '@vitejs/plugin-react';
import { defineConfig } from 'vite';

// VITE_API_BASE_URL boşsa istekler aynı kökene gider; `vite dev` ve `vite preview` bunları
// API_PROXY_TARGET'a (varsayılan http://localhost:5080) yönlendirir — CORS gerekmez.
const proxyTarget = process.env.API_PROXY_TARGET ?? 'http://localhost:5080';
const proxy = { '/api': { target: proxyTarget, changeOrigin: true } };

export default defineConfig({
  plugins: [react()],
  server: { proxy },
  preview: { proxy },
});
