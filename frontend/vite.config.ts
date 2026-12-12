import { defineConfig } from 'vite';
import vue from '@vitejs/plugin-vue';
import { fileURLToPath, URL } from 'node:url';
import type { Plugin } from 'vite';
import { hilfe } from './src/hilfe/inhalt';

/**
 * Die Onlinehilfe (src/hilfe/inhalt.ts) zusätzlich als hilfe.json in den Build legen: Der KI-Assistent im Backend liest
 * sie dort (HilfeInhalt.cs) – eine Quelle, kein Abschreiben von Hand, und Hilfe und Oberfläche stammen immer aus demselben Build.
 */
function hilfeExport(): Plugin {
  return {
    name: 'verein-hilfe-export',
    apply: 'build',
    generateBundle() {
      this.emitFile({ type: 'asset', fileName: 'hilfe.json', source: JSON.stringify(hilfe) });
    },
  };
}

// Dev-Server leitet /api und /hubs (SignalR, WebSocket) an das Backend weiter (http://localhost:5130).
// Der Produktions-Build landet in backend/Verein.Api/wwwroot und wird von der API ausgeliefert.
const api = process.env.VEREIN_API ?? 'http://localhost:5130';
// Basispfad, unter dem die App läuft (z. B. /verein/ hinter quescall.csbg.de). Muss zu App:BasisPfad im Backend passen.
const basis = (process.env.VEREIN_BASIS ?? '/').replace(/\/?$/, '/');

export default defineConfig({
  base: basis,
  plugins: [vue(), hilfeExport()],
  resolve: { alias: { '@': fileURLToPath(new URL('./src', import.meta.url)) } },
  server: {
    port: 5174,
    proxy: {
      [`${basis}api`]: { target: api, changeOrigin: true },
      [`${basis}hubs`]: { target: api, changeOrigin: true, ws: true },
    },
  },
  build: { outDir: '../backend/Verein.Api/wwwroot', emptyOutDir: true },
});
