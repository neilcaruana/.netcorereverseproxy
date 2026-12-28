import { defineConfig } from 'vite';
import vue from '@vitejs/plugin-vue';

export default defineConfig({
    base: '/preview/',
    plugins: [vue()],
    build: { outDir: '../wwwroot/preview', emptyOutDir: true, assetsInlineLimit: 0 },
    server: {
        proxy: {
            '/api': 'http://localhost:5100',
            '/hubs': { target: 'http://localhost:5100', ws: true },
            '/js': 'http://localhost:5100'
        }
    }
});
