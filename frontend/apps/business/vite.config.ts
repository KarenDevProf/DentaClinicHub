import tailwindcss from '@tailwindcss/vite';
import react from '@vitejs/plugin-react';
import { defineConfig } from 'vitest/config';

// In development the app runs on :5173 and Vite forwards BFF routes to DentaClinicHub.Bff, so the browser sees one
// origin (the session cookie and CSRF Origin check work as in production, where the BFF serves the built app).
// The Host header is kept (no changeOrigin) so the BFF builds OIDC redirect URIs for :5173.
const bff = process.env.BFF_URL ?? 'http://localhost:5200';
const toBff = { target: bff, changeOrigin: false };

export default defineConfig({
  plugins: [react(), tailwindcss()],
  server: {
    port: 5173,
    strictPort: true,
    proxy: {
      '/bff': toBff,
      '/api': toBff,
      '/signin-oidc': toBff,
      '/signout-callback-oidc': toBff,
    },
  },
  build: {
    sourcemap: true,
  },
  test: {
    environment: 'jsdom',
    setupFiles: ['./src/test/setup.ts'],
    include: ['src/**/*.test.{ts,tsx}'],
  },
});
