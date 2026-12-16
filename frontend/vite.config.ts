import { defineConfig } from 'vite';
import vue from '@vitejs/plugin-vue';
import { fileURLToPath, URL } from 'node:url';
import type { Plugin } from 'vite';
import { readFileSync } from 'node:fs';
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

/**
 * Service Worker (sw/sw.js) mit der Liste aller Dateien des Builds als sw.js ausgeben: Die App startet damit auch ohne Netz.
 * Der Stand (Zeitpunkt des Builds) ändert den Inhalt bei jedem Build, so übernimmt der Browser die neue Fassung.
 */
function serviceWorker(): Plugin {
  return {
    name: 'verein-service-worker',
    apply: 'build',
    generateBundle(_, bundle) {
      const oeffentlich = ['manifest.webmanifest', 'brand/icon-192.png', 'brand/icon-512.png', 'brand/favicon-196.png', 'brand/svw-stander.png',
        'brand/apple-touch-icon.png'];
      const dateien = ['index.html', ...oeffentlich, ...Object.keys(bundle).filter((d) => d.startsWith('assets/'))];
      const quelle = readFileSync(fileURLToPath(new URL('./sw/sw.js', import.meta.url)), 'utf-8')
        .replace("const STAND = '__STAND__';", `const STAND = ${JSON.stringify(new Date().toISOString())};`)
        .replace('const DATEIEN = __DATEIEN__;', `const DATEIEN = ${JSON.stringify(dateien)};`);
      this.emitFile({ type: 'asset', fileName: 'sw.js', source: quelle });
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
  plugins: [vue(), hilfeExport(), serviceWorker()],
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
