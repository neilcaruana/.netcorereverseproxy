<script setup lang="ts">
import { computed } from 'vue';
import Button from 'primevue/button';

const props = defineProps<{ page: number; totalPages: number; label: string }>();
const emit = defineEmits<{ change: [page: number] }>();
const pages = computed(() => {
    const start = Math.max(1, props.page - 2);
    const end = Math.min(props.totalPages, props.page + 2);
    return Array.from({ length: Math.max(0, end - start + 1) }, (_, index) => start + index);
});
</script>

<template>
  <nav v-if="totalPages > 1" class="pager" :aria-label="label">
    <Button icon="pi pi-angle-double-left" aria-label="First page" size="small" outlined :disabled="page <= 1" @click="emit('change', 1)" />
    <Button icon="pi pi-angle-left" aria-label="Previous page" size="small" outlined :disabled="page <= 1" @click="emit('change', page - 1)" />
    <Button v-for="number in pages" :key="number" class="pager-number" :label="String(number)" :aria-current="number === page ? 'page' : undefined" size="small" :outlined="number !== page" @click="emit('change', number)" />
    <Button icon="pi pi-angle-right" aria-label="Next page" size="small" outlined :disabled="page >= totalPages" @click="emit('change', page + 1)" />
    <Button icon="pi pi-angle-double-right" aria-label="Last page" size="small" outlined :disabled="page >= totalPages" @click="emit('change', totalPages)" />
  </nav>
</template>

<style scoped>
.pager-number.p-button { transition: none; }
</style>
