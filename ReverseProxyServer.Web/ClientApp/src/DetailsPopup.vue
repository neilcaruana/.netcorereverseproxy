<script setup lang="ts">
import { computed, ref } from 'vue';
import Popover from 'primevue/popover';
import Button from 'primevue/button';
import { request } from './api';
import type { IPDetails, PortInfo } from './types';

const emit = defineEmits<{ error: [error: unknown] }>();
const popup = ref<InstanceType<typeof Popover> | null>(null);
const kind = ref<'ip' | 'port'>('ip');
const value = ref('');
const loading = ref(false);
const ipDetails = ref<IPDetails | null>(null);
const portInfo = ref<PortInfo | null>(null);
let generation = 0;
const domainUrl = computed(() => {
    const domain = ipDetails.value?.domain;
    return domain && /^[a-z0-9][a-z0-9.-]*$/i.test(domain) ? `https://${domain}` : null;
});
async function showIP(event: MouseEvent, ip: string) {
    kind.value = 'ip'; value.value = ip; ipDetails.value = null; loading.value = true;
    const current = ++generation;
    popup.value?.show(event);
    try {
        const details = await request<IPDetails>(`/ips/${encodeURIComponent(ip)}`);
        if (current === generation) ipDetails.value = details;
    } catch (error) { if (current === generation) { popup.value?.hide(); emit('error', error); } }
    finally { if (current === generation) loading.value = false; }
}
async function showPort(event: MouseEvent, port: number) {
    kind.value = 'port'; value.value = String(port); portInfo.value = null; loading.value = true;
    const current = ++generation;
    popup.value?.show(event);
    try {
        const result = await request<{ info: PortInfo | null }>(`/ports/${port}`);
        if (current === generation) portInfo.value = result.info;
    } catch (error) { if (current === generation) { popup.value?.hide(); emit('error', error); } }
    finally { if (current === generation) loading.value = false; }
}
function hide() { generation++; popup.value?.hide(); }
defineExpose({ showIP, showPort, hide });
</script>

<template>
  <Popover ref="popup" @hide="generation++">
    <div class="detail-popup">
      <div class="detail-heading">
        <strong>{{ kind === 'ip' ? value : `Port ${value}` }}</strong>
        <a v-if="kind === 'ip'" :href="`https://www.abuseipdb.com/check/${encodeURIComponent(value)}`" target="_blank" rel="noopener noreferrer" aria-label="View on AbuseIPDB"><i class="pi pi-external-link"></i></a>
        <a v-else :href="`https://www.iana.org/assignments/service-names-port-numbers/service-names-port-numbers.xhtml?search=${encodeURIComponent(value)}`" target="_blank" rel="noopener noreferrer" aria-label="View on IANA"><i class="pi pi-external-link"></i></a>
        <Button icon="pi pi-times" aria-label="Close details" text size="small" @click="popup?.hide()" />
      </div>
      <p v-if="loading">Loading...</p>
      <dl v-else-if="kind === 'ip' && ipDetails" class="detail-list">
        <dt>Hits</dt><dd>{{ ipDetails.hits.toLocaleString() }}</dd>
        <dt>Last seen</dt><dd>{{ ipDetails.lastConnectionTime?.replace('T', ' ').slice(0, 19) ?? '—' }}</dd>
        <dt>Blacklisted</dt><dd>{{ ipDetails.isBlacklisted ? 'Yes' : 'No' }}</dd>
        <template v-if="ipDetails.hasAbuseData">
          <dt>Abuse score</dt><dd>{{ ipDetails.abuseConfidence }}%</dd>
          <template v-if="ipDetails.countryName"><dt>Country</dt><dd>{{ ipDetails.countryName }}</dd></template>
          <template v-if="ipDetails.isp"><dt>ISP</dt><dd>{{ ipDetails.isp }}</dd></template>
          <template v-if="ipDetails.domain"><dt>Domain</dt><dd><a v-if="domainUrl" :href="domainUrl" target="_blank" rel="noopener noreferrer">{{ ipDetails.domain }}</a><span v-else>{{ ipDetails.domain }}</span></dd></template>
          <template v-if="ipDetails.usageType"><dt>Usage</dt><dd>{{ ipDetails.usageType }}</dd></template>
          <dt>Reports</dt><dd>{{ (ipDetails.totalReports ?? 0).toLocaleString() }} from {{ (ipDetails.distinctUserCount ?? 0).toLocaleString() }} users</dd>
          <template v-if="ipDetails.lastReportedAt"><dt>Last report</dt><dd>{{ ipDetails.lastReportedAt.slice(0, 10) }}</dd></template>
        </template>
        <template v-else><dt>AbuseIPDB</dt><dd>No data</dd></template>
      </dl>
      <dl v-else-if="kind === 'port' && portInfo" class="detail-list">
        <dt>Service</dt><dd>{{ portInfo.serviceName }}</dd>
        <dt>Description</dt><dd>{{ portInfo.description }}</dd>
        <dt>Protocol</dt><dd>{{ portInfo.protocol }}</dd>
      </dl>
      <p v-else-if="kind === 'port'">No IANA registration found for this port.</p>
    </div>
  </Popover>
</template>
