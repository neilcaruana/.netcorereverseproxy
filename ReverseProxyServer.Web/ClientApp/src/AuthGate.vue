<script setup lang="ts">
import { defineAsyncComponent, onBeforeUnmount, onMounted, ref } from 'vue';
import Button from 'primevue/button';
import Message from 'primevue/message';

const App = defineAsyncComponent(() => import('./App.vue'));

interface AuthenticationUser {
    isAuthenticated: boolean;
    name: string | null;
    email: string | null;
    antiforgeryToken: string;
}

const user = ref<AuthenticationUser | null>(null);
const loading = ref(true);
const signingOut = ref(false);
const error = ref('');

async function loadUser() {
    loading.value = true;
    error.value = '';
    try {
        const response = await fetch('/api/auth/me', { cache: 'no-store', credentials: 'same-origin' });
        if (!response.ok) throw new Error(`Authentication check failed (${response.status}).`);
        user.value = await response.json() as AuthenticationUser;
        if (new URLSearchParams(location.search).has('authError'))
            error.value = 'Google sign-in failed or this account is not allowed. Please try again or contact the administrator.';
    } catch (e) {
        user.value = null;
        error.value = e instanceof Error ? e.message : String(e);
    } finally { loading.value = false; }
}

function login() {
    const url = new URL(location.href);
    const requested = url.searchParams.get('returnUrl');
    url.searchParams.delete('authError');
    const returnUrl = requested || `${url.pathname}${url.search}${url.hash}`;
    location.assign(`/api/auth/login?returnUrl=${encodeURIComponent(returnUrl)}`);
}

async function logout() {
    if (!user.value?.antiforgeryToken || signingOut.value) return;
    signingOut.value = true;
    error.value = '';
    try {
        const response = await fetch('/api/auth/logout', {
            method: 'POST', credentials: 'same-origin',
            headers: { RequestVerificationToken: user.value.antiforgeryToken }
        });
        if (response.status !== 401 && !response.ok) throw new Error(`Sign-out failed (${response.status}).`);
        user.value = null;
        await loadUser();
    } catch (e) { error.value = e instanceof Error ? e.message : String(e); }
    finally { signingOut.value = false; }
}

function sessionExpired() {
    user.value = { isAuthenticated: false, name: null, email: null, antiforgeryToken: '' };
    error.value = 'Your dashboard session has expired. Please sign in again.';
}

async function checkSession() {
    const current = user.value;
    if (!current?.isAuthenticated || signingOut.value || document.hidden) return;
    try {
        const response = await fetch('/api/auth/me', { cache: 'no-store', credentials: 'same-origin' });
        if (!response.ok) throw new Error(`Authentication check failed (${response.status}).`);
        const updated = await response.json() as AuthenticationUser;
        if (user.value !== current || signingOut.value) return;
        if (!updated.isAuthenticated) sessionExpired();
        else user.value = updated;
    } catch (e) { error.value = e instanceof Error ? e.message : String(e); }
}

onMounted(() => {
    window.addEventListener('dashboard-session-expired', sessionExpired);
    window.addEventListener('dashboard-check-session', checkSession);
    document.addEventListener('visibilitychange', checkSession);
    void loadUser();
});
onBeforeUnmount(() => {
    window.removeEventListener('dashboard-session-expired', sessionExpired);
    window.removeEventListener('dashboard-check-session', checkSession);
    document.removeEventListener('visibilitychange', checkSession);
});
</script>

<template>
  <template v-if="user?.isAuthenticated">
    <Message v-if="error" severity="error" closable @close="error = ''">{{ error }}</Message>
    <App :user-name="user.name || user.email || 'Google account'" :signing-out="signingOut" @sign-out="logout" />
  </template>
  <main v-else class="auth-shell">
    <section class="panel auth-card" aria-live="polite">
      <span class="auth-icon"><i class="pi pi-shield" aria-hidden="true"></i></span>
      <h1>Reverse Proxy Dashboard</h1>
      <p>Sign in with an authorized Google account.</p>
      <Message v-if="error" severity="error">{{ error }}</Message>
      <i v-if="loading" class="pi pi-spinner pi-spin" aria-label="Checking authentication"></i>
      <template v-else>
        <Button v-if="user" icon="pi pi-google" label="Continue with Google" @click="login" />
        <Button v-else icon="pi pi-refresh" label="Retry" outlined @click="loadUser" />
      </template>
    </section>
  </main>
</template>
