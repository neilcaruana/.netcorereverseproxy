import { defineConfig } from 'vite';
import vue from '@vitejs/plugin-vue';

// Preserve the browser origin for ASP.NET Core's OAuth callback URL.
const backend = { target: 'http://localhost:5100', changeOrigin: false };

export default defineConfig(({ command }) => ({
    base: command === 'serve' ? '/' : '/preview/',
    plugins: [vue()],
    build: { outDir: '../wwwroot/preview', emptyOutDir: true, assetsInlineLimit: 0 },
    server: {
        host: 'localhost',
        port: 5173,
        strictPort: true,
        proxy: {
            '/api': backend,
            '/hubs': { ...backend, ws: true },
            '/signin-google': backend,
            '/js': backend,
            '/legacy': backend,
            '/_blazor': { ...backend, ws: true },
            '/_framework': backend,
            '/css': backend,
            '/favicon.png': backend
        }
    }
}));
