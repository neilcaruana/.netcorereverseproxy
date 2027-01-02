<script setup lang="ts">
import { computed } from 'vue';
import Button from 'primevue/button';
import Tag from 'primevue/tag';
import type { ConnectionPayloadState } from './types';

const props = defineProps<{
    sessionId: string;
    sessions: ReadonlyMap<string, ConnectionPayloadState>;
    formatBytes: (bytes: number) => string;
}>();
const emit = defineEmits<{ copy: [text: string] }>();
const payload = computed(() => props.sessions.get(props.sessionId));
</script>

<template>
  <p v-if="!payload" class="payload-empty" role="status"><i class="pi pi-spinner pi-spin" aria-hidden="true"></i> Loading connection data...</p>
  <p v-else-if="payload.status === 'error'" class="payload-empty load-error" role="alert">Unable to load connection data: {{ payload.message }}</p>
  <ol v-else-if="payload.items.length" class="payload-list" :aria-label="payload.inferredOrder ? 'Connection data in inferred HTTP order' : 'Connection data in recorded order'">
    <li v-for="(item, index) in payload.items" :key="item.id" class="payload">
      <small v-if="index === 0 && payload.inferredOrder">Order inferred from HTTP request and response.</small>
      <div class="payload-heading">
        <Tag class="payload-tag" :severity="item.communicationDirection === 'Incoming' ? 'info' : item.communicationDirection === 'Outgoing' ? 'success' : 'secondary'" :icon="item.communicationDirection === 'Incoming' ? 'pi pi-arrow-down-left' : item.communicationDirection === 'Outgoing' ? 'pi pi-arrow-up-right' : undefined" :value="item.communicationDirection || 'Unknown'" />
        <span v-if="item.communicationDirection === 'Incoming'">Remote → Local</span><span v-else-if="item.communicationDirection === 'Outgoing'">Local → Remote</span>
        <span>{{ formatBytes(item.dataSize) }}</span>
        <Button icon="pi pi-copy" aria-label="Copy data" title="Copy data" text size="small" @click.stop="emit('copy', item.data ?? '')" />
      </div>
      <pre>{{ item.data }}</pre>
    </li>
  </ol>
  <p v-else class="payload-empty">No data recorded for this connection.</p>
</template>