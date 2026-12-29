<script setup lang="ts">
import Button from 'primevue/button';

defineProps<{ fieldLabel: string; value: string | number }>();
defineEmits<{ filter: []; copy: [] }>();
</script>

<template>
  <span class="connection-cell-value">
    <slot />
    <span class="connection-cell-actions">
      <Button type="button" icon="pi pi-filter" text size="small" :aria-label="`Filter by ${fieldLabel}: ${value}`" :title="`Filter by ${fieldLabel}: ${value}`" @click.stop="$emit('filter')" />
      <Button type="button" icon="pi pi-copy" text size="small" :aria-label="`Copy ${fieldLabel}: ${value}`" :title="`Copy ${fieldLabel}: ${value}`" @click.stop="$emit('copy')" />
    </span>
  </span>
</template>

<style scoped>
.connection-cell-value, .connection-cell-actions { display: inline-flex; align-items: center; vertical-align: middle; }
.connection-cell-actions { margin-inline-start: .2rem; gap: .125rem; }
.connection-cell-actions .p-button { width: 1.5rem; height: 1.5rem; padding: 0; }
@media (hover: hover) {
    .connection-cell-actions { opacity: 0; pointer-events: none; }
    tr:hover .connection-cell-actions, tr:focus-within .connection-cell-actions { opacity: 1; pointer-events: auto; }
}
</style>