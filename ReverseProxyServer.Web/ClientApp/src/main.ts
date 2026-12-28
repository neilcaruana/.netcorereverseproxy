import { createApp } from 'vue';
import PrimeVue from 'primevue/config';
import Aura from '@primeuix/themes/aura';
import 'primeicons/primeicons.css';
import './style.css';
import AuthGate from './AuthGate.vue';

try {
    document.documentElement.classList.toggle('app-dark', localStorage.getItem('dashboard-theme') === 'dark');
} catch (error) {
    console.error('Unable to load the dashboard theme preference.', error);
}

createApp(AuthGate).use(PrimeVue, { theme: { preset: Aura, options: { darkModeSelector: '.app-dark' } } }).mount('#app');
