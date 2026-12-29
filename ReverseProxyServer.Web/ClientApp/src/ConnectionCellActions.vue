<script setup lang="ts">
defineProps<{ fieldLabel: string; value: string | number }>();
defineEmits<{ filter: []; copy: [] }>();
</script>

<template>
  <span class="connection-cell-value">
    <slot />
    <span class="connection-cell-actions">
      <button type="button" :aria-label="`Filter by ${fieldLabel}: ${value}`" :title="`Filter by ${fieldLabel}: ${value}`" @click.stop="$emit('filter')"><i class="pi pi-filter" aria-hidden="true"></i></button>
      <button type="button" :aria-label="`Copy ${fieldLabel}: ${value}`" :title="`Copy ${fieldLabel}: ${value}`" @click.stop="$emit('copy')"><i class="pi pi-copy" aria-hidden="true"></i></button>
    </span>
  </span>
</template>

<style scoped>
.connection-cell-value, .connection-cell-actions { display: inline-flex; align-items: center; vertical-align: middle; }
.connection-cell-actions { margin-inline-start: .2rem; gap: .125rem; }
.connection-cell-actions button {
    display: inline-grid;
    place-items: center;
    width: 1.5rem;
    height: 1.5rem;
    padding: 0;
    border: 1px solid transparent;
    border-radius: var(--p-content-border-radius);
    background: transparent;
    color: var(--p-button-text-primary-color);
    cursor: pointer;
}
.connection-cell-actions button:hover { background: var(--p-button-text-primary-hover-background); }
.connection-cell-actions button:active { background: var(--p-button-text-primary-active-background); }
.connection-cell-actions button:focus-visible { outline: 1px solid var(--p-primary-color); outline-offset: 1px; }
.connection-cell-actions .pi { font-size: .625rem; }
@media (hover: hover) {
    .connection-cell-actions { opacity: 0; pointer-events: none; }
    tr:hover .connection-cell-actions, tr:focus-within .connection-cell-actions { opacity: 1; pointer-events: auto; }
}
</style>