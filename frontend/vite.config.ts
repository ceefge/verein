import { defineConfig } from 'vite';
import vue from '@vitejs/plugin-vue';
import { fileURLToPath, URL } from 'node:url';

// Dev-Server leitet /api und /hubs (SignalR, WebSocket) an das Backend weiter (http://localhost:5130).
// Der Produktions-Build landet in backend/Verein.Api/wwwroot und wird von der API ausgeliefert.
const api = process.env.VEREIN_API ?? 'http://localhost:5130';

export default defineConfig({
  plugins: [vue()],
  resolve: { alias: { '@': fileURLToPath(new URL('./src', import.meta.url)) } },
  server: {
    port: 5174,
    proxy: {
      '/api': { target: api, changeOrigin: true },
      '/hubs': { target: api, changeOrigin: true, ws: true },
    },
  },
  build: { outDir: '../backend/Verein.Api/wwwroot', emptyOutDir: true },
});
