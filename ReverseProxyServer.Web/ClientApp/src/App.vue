<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, onMounted, reactive, ref } from 'vue';
import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr';
import Button from 'primevue/button';
import InputText from 'primevue/inputtext';
import Select from 'primevue/select';
import DataTable from 'primevue/datatable';
import type { DataTableRowClickEvent } from 'primevue/datatable';
import Column from 'primevue/column';
import Dialog from 'primevue/dialog';
import Popover from 'primevue/popover';
import Message from 'primevue/message';
import Tag from 'primevue/tag';
import ToggleSwitch from 'primevue/toggleswitch';
import DetailsPopup from './DetailsPopup.vue';
import ConnectionCellActions from './ConnectionCellActions.vue';
import PageControls from './PageControls.vue';
import { request } from './api';
import type { Config, Connection, ConnectionData, ConnectionsPage, Country, LogEvent, Paged, SearchResult, Statistics } from './types';

defineProps<{ userName: string; signingOut: boolean }>();
defineEmits<{ signOut: [] }>();

const initial = new URLSearchParams(location.search);
const tabs = ['statistics', 'realtime', 'worldview', 'search', 'about'];
const tabIcons: Record<string, string> = { statistics: 'pi pi-chart-bar', realtime: 'pi pi-wifi', worldview: 'pi pi-globe', search: 'pi pi-search', about: 'pi pi-info-circle' };
const flags = import.meta.glob<string>('/node_modules/flag-icons/flags/4x3/*.svg', { eager: true, query: '?url', import: 'default' });
const tab = ref(tabs.includes(initial.get('tab') ?? '') ? initial.get('tab')! : 'statistics');
const from = ref(initial.get('from') ?? '');
const to = ref(initial.get('to') ?? '');
const page = ref(Math.max(1, Number(initial.get('page')) || 1));
const pageSize = ref(50);
const sort = ref(initial.get('sort') ?? 'ConnectionTime');
const descending = ref(initial.get('sortDir') !== 'asc');
const filter = reactive({ type: initial.get('fType') ?? '', address: initial.get('fAddr') ?? '', remotePort: initial.get('fPort') ?? '', localAddress: initial.get('fLAddr') ?? '', localPort: initial.get('fLPort') ?? '', blacklisted: initial.get('fBl') ?? '', country: initial.get('fCountry') ?? '' });
const config = ref<Config | null>(null);
const stats = ref<Partial<Statistics>>({});
const statsErrors = reactive<Partial<Record<keyof Statistics, string>>>({});
const connections = ref<ConnectionsPage | null>(null);
const connectionsLoading = ref(true);
const connectionsError = ref('');
const expanded = ref<Record<string, boolean>>({});
// Slot keys are for DOM reuse only; payload state remains keyed by session ID.
const gridRows = computed(() => connections.value?.items.map((row, gridSlot) => ({ ...row, gridSlot })) ?? []);
const gridExpandedRows = computed(() => {
    const sessions = expanded.value;
    if (!Object.keys(sessions).length) return undefined;
    return Object.fromEntries(gridRows.value.filter(row => sessions[row.sessionId]).map(row => [row.gridSlot, true]));
});
const gridFilters = {};
const selectedRow = ref(0);
const gridNavigation = ref<HTMLElement | null>(null);
const darkTheme = ref(document.documentElement.classList.contains('app-dark'));
const sessionData = reactive<Record<string, { items: ConnectionData[]; inferredOrder: boolean }>>({});
const loadingSessions = reactive(new Set<string>());
const expandingAll = ref(false);
const detailsPopup = ref<InstanceType<typeof DetailsPopup> | null>(null);
const busy = ref(false);
const error = ref('');
const settingsVisible = ref(false);
const hideLocalPreference = 'dashboard-hide-local-traffic';
const hideLocalTraffic = ref(readHideLocalTraffic());
const accountMenu = ref<InstanceType<typeof Popover> | null>(null);
const accountMenuVisible = ref(false);
const databaseSize = ref<number | null>(null);
const quickSelection = ref<string | null>(null);
const showScrollTop = ref(false);
const events = ref<LogEvent[]>([]);
const visibleEvents = computed(() => events.value.filter(showLiveEvent));
const eventBuffer: LogEvent[] = [];
const connected = ref(false);
const paused = ref(false);
const terminal = ref(false);
const query = ref(initial.get('q') ?? '');
const searchedQuery = ref('');
const searchPage = ref(Math.max(1, Number(initial.get('sPage')) || 1));
const searchSort = ref(initial.get('sSort') ?? 'Relevance');
const searchDates = ref(false);
const results = ref<Paged<SearchResult> | null>(null);
const selectedResult = ref<SearchResult | null>(null);
const highlighted = ref('');
const mapReady = ref(false);
const mapLive = ref(false);
const mapDark = ref(true);
const countryCounts = ref<Country[]>([]);
const countryLoading = ref(false);
const countryError = ref('');
const mapError = ref('');
let mapInit: Promise<void> | null = null;
let countryLoad: Promise<void> | null = null;
let requestedCountryRevision = -1;
let appliedCountryRevision = -1;
let revision = 0;
let connectionRevision = 0;
let searchRevision = 0;
let expansionGeneration = 0;
let detailGeneration = 0;
let liveGeneration = 0;
let eventFrame: number | null = null;
let lastPulse = 0;
const countryCache = new Map<string, { code: string | null; expires: number }>();
const pending = new Set<string>();
const hub = new HubConnectionBuilder().withUrl('/hubs/proxy-events').withAutomaticReconnect().configureLogging(LogLevel.Warning).build();
const dateParams = computed(() => ({ from: from.value, to: to.value }));
const dateValid = computed(() => !!from.value && !!to.value && from.value <= to.value);
function highlightParts(text: string) {
    return text.split(/(«|»)/).reduce<{ text: string; mark: boolean }[]>((parts, item) => {
        if (item === '«' || item === '»') parts.push({ text: '', mark: item === '«' });
        else if (parts.length) parts[parts.length - 1]!.text += item;
        else parts.push({ text: item, mark: false });
        return parts;
    }, []);
}
const highlightedParts = computed(() => highlightParts(highlighted.value));
const countryTotal = computed(() => new Set(countryCounts.value.map(country => country.countryCode.trim().toUpperCase()).filter(Boolean)).size);
const countryOptions = computed(() => [{ countryCode: '', countryName: 'All countries', label: 'All countries' }, ...(stats.value?.countries ?? []).map(country => ({ ...country, label: `${country.countryName || country.countryCode} (${country.countryCode})` }))]);
const typeOptions = [{ label: 'All types', value: '' }, { label: 'Forward', value: 'Forward' }, { label: 'Honeypot', value: 'HoneyPot' }];
const blockedOptions = [{ label: 'All statuses', value: '' }, { label: 'Blocked', value: 'Yes' }, { label: 'Clean', value: 'No' }];
function flagUrl(code: string | null | undefined) {
    return code && /^[a-z]{2}$/i.test(code) ? flags[`/node_modules/flag-icons/flags/4x3/${code.toLowerCase()}.svg`] : undefined;
}
function formatNumber(value: number) {
    if (value >= 1000000) return `${(value / 1000000).toFixed(1)}M`;
    if (value >= 1000) return `${(value / 1000).toFixed(1)}K`;
    return value.toLocaleString();
}
function formatConnectionDate(value: string) {
    const month = Number(value?.slice(5, 7));
    const name = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'][month - 1];
    return name ? `${name} ${value.slice(8, 10)}` : value;
}
function formatBytes(bytes: number) {
    if (bytes >= 1073741824) return `${(bytes / 1073741824).toFixed(1)} GB`;
    if (bytes >= 1048576) return `${(bytes / 1048576).toFixed(1)} MB`;
    if (bytes >= 1024) return `${(bytes / 1024).toFixed(1)} KB`;
    return `${bytes.toLocaleString()} B`;
}
function levelName(level: number | string) {
    if (typeof level === 'string') return level;
    return ({ '-1': 'Error', '0': 'Warning', '1': 'Info', '2': 'Request', '3': 'Debug' } as Record<string, string>)[String(level)] ?? String(level);
}
function showError(e: unknown) { error.value = e instanceof Error ? e.message : String(e); }
function updateUrl() {
    const url = new URL(location.href);
    for (const key of ['tab','from','to','page','fType','fAddr','fPort','fLAddr','fLPort','fBl','fCountry','sort','sortDir','q','sPage','sSort']) url.searchParams.delete(key);
    url.searchParams.set('tab', tab.value);
    if (from.value) url.searchParams.set('from', from.value);
    if (to.value) url.searchParams.set('to', to.value);
    if (tab.value === 'statistics') {
        if (page.value > 1) url.searchParams.set('page', String(page.value));
        const keys = { type:'fType', address:'fAddr', remotePort:'fPort', localAddress:'fLAddr', localPort:'fLPort', blacklisted:'fBl', country:'fCountry' } as const;
        for (const key of Object.keys(keys) as (keyof typeof keys)[]) if (filter[key]) url.searchParams.set(keys[key], filter[key]);
        if (sort.value !== 'ConnectionTime' || !descending.value) url.searchParams.set('sort', sort.value);
        if (!descending.value) url.searchParams.set('sortDir', 'asc');
    }
    if (tab.value === 'search' && (searchedQuery.value || query.value)) {
        url.searchParams.set('q', searchedQuery.value || query.value);
        if (searchPage.value > 1) url.searchParams.set('sPage', String(searchPage.value));
        if (searchSort.value !== 'Relevance') url.searchParams.set('sSort', searchSort.value);
    }
    history.replaceState(null, '', url);
}
async function loadConnections(nextPage?: number) {
    if (!dateValid.value) { error.value = 'Select a valid date range.'; return false; }
    const current = ++connectionRevision;
    connectionsLoading.value = true; connectionsError.value = '';
    if (nextPage === undefined) {
        connections.value = null;
        collapseAll(); Object.keys(sessionData).forEach(key => delete sessionData[key]);
        updateUrl();
    }
    try {
        const rows = await request<ConnectionsPage>('/connections', { ...dateParams.value, page: nextPage ?? page.value, pageSize: pageSize.value, ...filter, sort: sort.value, descending: descending.value, hideLocalTraffic: hideLocalTraffic.value });
        if (current !== connectionRevision) return false;
        if (nextPage !== undefined) {
            const grid = gridNavigation.value;
            if (grid && grid.contains(document.activeElement?.closest('.p-datatable-tbody') ?? null)) grid.focus({ preventScroll: true });
            detailsPopup.value?.hide();
            collapseAll(); Object.keys(sessionData).forEach(key => delete sessionData[key]);
            page.value = rows.page;
        }
        selectedRow.value = 0; connections.value = rows;
        if (nextPage !== undefined) updateUrl();
        return true;
    } catch (e) {
        if (current === connectionRevision) connectionsError.value = e instanceof Error ? e.message : String(e);
        return false;
    } finally {
        if (current === connectionRevision) connectionsLoading.value = false;
    }
}
async function loadStatistic<K extends keyof Statistics>(key: K, path: string, current: number, dates: { from: string; to: string }) {
    try {
        const result = await request<{ value: Statistics[K] }>(path, key === 'countries' ? { ...dates, hideLocalTraffic: hideLocalTraffic.value } : dates);
        if (current === revision) stats.value[key] = result.value;
    } catch (e) {
        if (current === revision) statsErrors[key] = e instanceof Error ? e.message : String(e);
    }
}
async function refresh(reset = false) {
    if (!dateValid.value) { error.value = 'Select a valid date range.'; return; }
    if (reset) { page.value = 1; Object.assign(filter, { type:'', address:'', remotePort:'', localAddress:'', localPort:'', blacklisted:'', country:'' }); }
    error.value = ''; busy.value = true; const current = ++revision; const dates = { ...dateParams.value };
    stats.value = {}; Object.keys(statsErrors).forEach(key => delete statsErrors[key as keyof Statistics]);
    countryCounts.value = []; countryError.value = ''; countryCache.clear(); liveGeneration++;
    try { if (mapReady.value) window.mapboxWorldView?.setCountryData([]); } catch (e) { showError(e); }
    const pendingLoads = [
        loadStatistic('connections', '/statistics/connections', current, dates),
        loadStatistic('top', '/statistics/top', current, dates),
        loadStatistic('bandwidth', '/statistics/bandwidth', current, dates),
        loadStatistic('ips', '/statistics/ips', current, dates),
        loadStatistic('ports', '/statistics/ports', current, dates),
        loadStatistic('blocked', '/statistics/blocked', current, dates),
        loadStatistic('countries', '/statistics/countries', current, dates),
        loadStatistic('searchCount', '/statistics/search-count', current, dates),
        loadConnections()
    ];
    if (tab.value === 'worldview') void loadCountryCounts();
    await Promise.all(pendingLoads);
    if (current === revision) busy.value = false;
}
async function loadCountryCounts() {
    const current = revision;
    if (appliedCountryRevision === current) return;
    if (requestedCountryRevision === current && countryLoad) return countryLoad;
    requestedCountryRevision = current; countryLoading.value = true; countryError.value = '';
    const requestDates = { ...dateParams.value };
    countryLoad = (async () => {
        try {
            const countries = await request<Country[]>('/countries', { ...requestDates, hideLocalTraffic: hideLocalTraffic.value });
            if (current !== revision) return;
            countryCounts.value = countries; appliedCountryRevision = current;
            if (mapReady.value) window.mapboxWorldView?.setCountryData(countries);
        } catch (e) {
            if (current === revision) countryError.value = `Failed to load country data: ${e instanceof Error ? e.message : String(e)}`;
        } finally {
            if (current === requestedCountryRevision) { countryLoading.value = false; countryLoad = null; }
        }
    })();
    return countryLoad;
}
function changeFilter() { page.value = 1; selectedRow.value = 0; void loadConnections(); }
function filterByCell(field: 'address' | 'localAddress' | 'remotePort' | 'localPort', value: string | number) {
    filter[field] = String(value);
    changeFilter();
}
function changeSort(field: string) { if (sort.value === field) descending.value = !descending.value; else { sort.value = field; descending.value = true; } page.value = 1; selectedRow.value = 0; void loadConnections(); }
function rowClass(row: Connection) { return connections.value?.items[selectedRow.value]?.id === row.id ? 'selected-connection' : ''; }
function tableKeydown(event: KeyboardEvent) {
    const container = event.currentTarget as HTMLElement;
    const expandButton = event.target instanceof Element && event.target.closest('.expand-toggle');
    if (event.target !== container && (!expandButton || event.key === 'Enter' || event.key === ' ')) return;
    void navigateGrid(event, container);
}
async function navigateGrid(event: KeyboardEvent, container: HTMLElement) {
    if (event.defaultPrevented || event.altKey || event.ctrlKey || event.metaKey || event.shiftKey || !connections.value?.items.length || !['ArrowDown', 'ArrowUp', 'PageDown', 'PageUp', 'ArrowRight', 'ArrowLeft', 'Enter', ' '].includes(event.key)) return;
    event.preventDefault();
    if (event.repeat && (event.key === 'Enter' || event.key === ' ')) return;
    if (document.activeElement !== container) container.focus({ preventScroll: true });
    const count = connections.value.items.length;
    switch (event.key) {
        case 'ArrowDown': selectedRow.value = Math.min(selectedRow.value + 1, count - 1); break;
        case 'ArrowUp': selectedRow.value = Math.max(selectedRow.value - 1, 0); break;
        case 'PageDown': selectedRow.value = Math.min(selectedRow.value + 10, count - 1); break;
        case 'PageUp': selectedRow.value = Math.max(selectedRow.value - 10, 0); break;
        case 'ArrowRight': if (!connections.value.hasNextPage || !await changePage(page.value + 1)) return; break;
        case 'ArrowLeft': if (!connections.value.hasPreviousPage || !await changePage(page.value - 1)) return; break;
        case 'Enter':
        case ' ': { const row = connections.value.items[selectedRow.value]; if (row) await toggleRow(row); break; }
    }
    await nextTick();
    if (document.activeElement === container) {
        if (event.key === 'PageUp' && selectedRow.value === 0) window.scrollTo({ top: 0 });
        else container.querySelector('.selected-connection')?.scrollIntoView({ block: 'nearest' });
    }
}
function collapseAll() { expansionGeneration++; expanded.value = {}; loadingSessions.clear(); expandingAll.value = false; }
function orderPayloadsForDisplay(data: ConnectionData[]): ConnectionData[] {
    if (data.length !== 2) return data;

    const [first, second] = data;
    if (
        first?.communicationDirection === 'Outgoing' &&
        second?.communicationDirection === 'Incoming' &&
        /^HTTP\/1\.[01] [2-5]\d{2}(?: |\r?\n|$)/.test(first.data ?? '') &&
        /^(?:GET|HEAD|POST|PUT|PATCH|DELETE|OPTIONS|CONNECT|TRACE) \S+ HTTP\/1\.[01]\r?\n/.test(second.data ?? '')
    ) {
        return [second, first];
    }

    return data;
}
async function toggleRow(row: Connection) {
    if (!connections.value?.sessionsWithData.includes(row.sessionId) || loadingSessions.has(row.sessionId)) return;
    if (expanded.value[row.sessionId]) { const copy = { ...expanded.value }; delete copy[row.sessionId]; expanded.value = copy; return; }
    const generation = expansionGeneration;
    loadingSessions.add(row.sessionId);
    try {
        if (!sessionData[row.sessionId]) {
            const data = await request<ConnectionData[]>(`/connections/${encodeURIComponent(row.sessionId)}/data`);
            if (generation !== expansionGeneration) return;
            const items = orderPayloadsForDisplay(data);
            sessionData[row.sessionId] = { items, inferredOrder: items !== data };
        }
        expanded.value = { ...expanded.value, [row.sessionId]: true };
    } catch (e) { if (generation === expansionGeneration) showError(e); }
    finally { if (generation === expansionGeneration) loadingSessions.delete(row.sessionId); }
}
function readHideLocalTraffic() {
    try { return localStorage.getItem(hideLocalPreference) !== 'false'; }
    catch { return true; }
}
function showLiveEvent(event: LogEvent) {
    if (!hideLocalTraffic.value) return true;
    if (event.isLocalTraffic != null) return !event.isLocalTraffic;
    return !event.correlationId && levelName(event.level).toLowerCase() !== 'request' && !event.message.startsWith('Error disposing StreamReader:');
}
function changeTrafficVisibility(hide: boolean) {
    hideLocalTraffic.value = hide;
    try { localStorage.setItem(hideLocalPreference, String(hide)); }
    catch { showError(new Error('Unable to save the local traffic preference.')); }

    page.value = 1;
    const current = ++revision;
    connectionRevision++;
    connections.value = null;
    collapseAll();
    Object.keys(sessionData).forEach(key => delete sessionData[key]);
    delete stats.value.countries;
    delete statsErrors.countries;
    countryCounts.value = [];
    countryLoading.value = false;
    countryError.value = '';
    liveGeneration++;
    try {
        window.mapboxWorldView?.setCountryData([]);
        if (mapLive.value) {
            window.mapboxWorldView?.stopRealtime();
            window.mapboxWorldView?.startRealtime(config.value?.serverCountryCode ?? 'MT');
        }
    } catch (e) { showError(e); }
    if (dateValid.value) {
        if (busy.value) { void refresh(); return; }
        void loadStatistic('countries', '/statistics/countries', current, { ...dateParams.value });
        void loadConnections();
        if (tab.value === 'worldview') void loadCountryCounts();
    } else { busy.value = false; connectionsLoading.value = false; }
}
async function expandAll() {
    if (!connections.value || expandingAll.value) return;
    expandingAll.value = true;
    const generation = expansionGeneration;
    try {
        for (const row of connections.value.items) {
            if (generation !== expansionGeneration) break;
            if (!expanded.value[row.sessionId]) await toggleRow(row);
        }
    } finally { if (generation === expansionGeneration) expandingAll.value = false; }
}
function rowClicked(event: DataTableRowClickEvent<Connection>) {
    selectedRow.value = event.index;
    gridNavigation.value?.focus({ preventScroll: true });
}
function selectConnection(row: Connection) {
    const index = connections.value?.items.findIndex(item => item.id === row.id) ?? -1;
    if (index >= 0) selectedRow.value = index;
}
function expandButtonClicked(event: MouseEvent, row: Connection) {
    if (loadingSessions.has(row.sessionId)) return;
    selectConnection(row);
    if (event.detail > 0) gridNavigation.value?.focus({ preventScroll: true });
    void toggleRow(row);
}
async function changePage(next: number) {
    if (connectionsLoading.value || !connections.value || next === page.value || next < 1 || next > connections.value.totalPages) return false;
    return loadConnections(next);
}
function filterByTopIP(ip: string) {
    Object.assign(filter, { type: '', address: ip, remotePort: '', localAddress: '', localPort: '', blacklisted: '', country: '' });
    changeFilter();
}
async function copy(text: string) { try { await navigator.clipboard.writeText(text); } catch (e) { showError(e); } }
async function runSearch(term = query.value) {
    const current = ++searchRevision;
    if (!term.trim()) { results.value = null; searchedQuery.value = ''; updateUrl(); return; }
    try {
        const pageResult = await request<Paged<SearchResult>>('/search', { q: term, page: searchPage.value, sort: searchSort.value, ...(searchDates.value ? dateParams.value : {}) });
        if (current !== searchRevision) return;
        results.value = pageResult; searchedQuery.value = term;
        updateUrl();
        for (const item of results.value.items) {
            void request<SearchResult | null>(`/search/${item.id}/metadata`).then(metadata => {
                if (metadata) {
                    const { metadataLoaded, communicationDirection, dataSize, connectionTime, proxyType, remoteAddress, remotePort, countryCode, countryName } = metadata;
                    Object.assign(item, { metadataLoaded, communicationDirection, dataSize, connectionTime, proxyType, remoteAddress, remotePort, countryCode, countryName });
                }
            }).catch(e => { if (current === searchRevision) showError(e); });
        }
    } catch (e) { if (current === searchRevision) showError(e); }
}
function clearSearch() { query.value = ''; searchPage.value = 1; void runSearch(); }
function changeSearchPage(next: number) { searchPage.value = next; void runSearch(searchedQuery.value); }
function changeSearchSort() { searchPage.value = 1; void runSearch(searchedQuery.value || query.value); }
async function openResult(item: SearchResult) {
    const current = ++detailGeneration;
    selectedResult.value = item; highlighted.value = '';
    try {
        const data = await request<string>(`/search/${item.id}/highlighted`, { q: searchedQuery.value });
        if (current === detailGeneration) highlighted.value = data;
    } catch (e) { if (current === detailGeneration) showError(e); }
}
async function copyResult(item: SearchResult) { try { const data = await request<string | null>(`/search/${item.id}/raw`); await copy(data ?? ''); } catch (e) { showError(e); } }
async function openTab(name: string, event?: MouseEvent) {
    const source = event?.currentTarget;
    tab.value = name; updateUrl();
    if (name === 'statistics' && source) {
        await nextTick();
        if (tab.value === name && (document.activeElement === source || document.activeElement === document.body)) gridNavigation.value?.focus({ preventScroll: true });
    }
    if (name === 'realtime' && !paused.value) events.value = eventBuffer.slice();
    if (name === 'search') { await nextTick(); document.getElementById('search-input')?.focus(); }
    if (name === 'worldview' && config.value) {
        await nextTick();
        if (!mapReady.value && !mapInit) mapInit = initMap();
        const pendingInit = mapInit;
        if (dateValid.value) void loadCountryCounts();
        if (pendingInit) { await pendingInit; if (mapInit === pendingInit) mapInit = null; }
        window.mapboxWorldView?.resize();
    }
}
async function initMap() {
    const token = config.value?.mapboxAccessToken;
    if (!token) { mapError.value = 'Configure Mapbox:AccessToken to display the map.'; return; }
    try {
        const { loadWorldView } = await import('./loadWorldView');
        const map = await loadWorldView();
        if (tab.value !== 'worldview' || !document.getElementById('world-map')) return;
        mapReady.value = await map.init('world-map', token, { async invokeMethodAsync(name, value) {
            if (name === 'OnCountryClicked') { Object.assign(filter, { type:'', address:'', remotePort:'', localAddress:'', localPort:'', blacklisted:'', country:value }); page.value = 1; await openTab('statistics'); await loadConnections(); }
            else if (name === 'OnMapError') mapError.value = value;
        } });
        if (mapReady.value) { mapError.value = ''; map.setCountryData(countryCounts.value); }
    } catch (e) { mapError.value = `Map initialization failed: ${String(e)}`; }
}
function toggleMapLive() {
    try { liveGeneration++; mapLive.value = !mapLive.value; if (mapLive.value) window.mapboxWorldView?.startRealtime(config.value?.serverCountryCode ?? 'MT'); else window.mapboxWorldView?.stopRealtime(); }
    catch (e) { mapLive.value = false; showError(e); }
}
function setMapStyle(dark: boolean) {
    try { window.mapboxWorldView?.setStyle(dark); mapDark.value = dark; }
    catch (e) { showError(e); }
}
async function handleLive(message: string) {
    if (!mapLive.value || tab.value !== 'worldview' || !mapReady.value || !message.startsWith('Connection received from ')) return;
    const now = Date.now(); if (now - lastPulse < 50) return; lastPulse = now;
    const generation = liveGeneration; let rest = message.slice('Connection received from '.length); let code: string | null | undefined;
    const match = /^\[([^\]]+)\]\s*/.exec(rest);
    if (match) { code = countryCounts.value.find(c => c.countryName.toLowerCase() === match[1]!.trim().toLowerCase())?.countryCode; rest = rest.slice(match[0].length); }
    if (!code) {
        const endpoint = rest.split(' ')[0] ?? ''; const separator = endpoint.lastIndexOf(':'); if (separator <= 0) return;
        const ip = endpoint.slice(0, separator); const cached = countryCache.get(ip);
        if (cached && cached.expires > now) code = cached.code;
        else {
            if (pending.size >= 4 || pending.has(ip)) return; pending.add(ip);
            try {
                code = (await request<{ countryCode: string | null }>(`/ips/${encodeURIComponent(ip)}/country`)).countryCode;
                if (countryCache.size >= 1024) countryCache.clear();
                countryCache.set(ip, { code: code ?? null, expires: now + (code ? 600000 : 60000) });
            } catch (e) { showError(e); return; } finally { pending.delete(ip); }
        }
    }
    if (code && generation === liveGeneration && mapLive.value && tab.value === 'worldview') window.mapboxWorldView?.addPulse(code);
}
async function quickRange(kind: string | null) {
    quickSelection.value = null;
    if (!kind) return;
    let date: string;
    try { config.value = await request<Config>('/config'); date = config.value.serverTime.slice(0,10); }
    catch (e) { showError(e); return; }
    const [year, month, day] = date.split('-').map(Number) as [number, number, number];
    const start = new Date(Date.UTC(year, month - 1, day)); let end = new Date(start);
    if (kind === 'Yesterday') { start.setUTCDate(start.getUTCDate()-1); end = new Date(start); }
    if (kind === 'This Week') start.setUTCDate(start.getUTCDate() - ((start.getUTCDay()+6)%7));
    if (kind === 'This Month') start.setUTCDate(1);
    if (kind === 'This Year') { start.setUTCMonth(0,1); }
    if (kind === 'Last Year') { start.setUTCFullYear(year-1,0,1); end.setUTCFullYear(year-1,11,31); }
    from.value = `${start.toISOString().slice(0,10)}T00:00:00`; to.value = `${end.toISOString().slice(0,10)}T23:59:59`; void refresh(true);
}
async function switchDatabase(target: string) {
    if (!config.value) return;
    try {
        const result = await request<{ path: string }>(`/database/${target}`, undefined, { method:'POST', headers: { RequestVerificationToken: config.value.antiforgeryToken } });
        config.value.database.path = result.path; settingsVisible.value = false; countryCache.clear();
        searchRevision++; detailGeneration++; results.value = null; selectedResult.value = null; searchedQuery.value = '';
        Object.keys(sessionData).forEach(key => delete sessionData[key]);
        const refreshing = refresh(true);
        if (tab.value === 'search' && query.value.trim()) { searchPage.value = 1; await runSearch(); }
        await refreshing;
    } catch (e) { showError(e); }
}
async function openSettings() {
    accountMenu.value?.hide();
    settingsVisible.value = true; databaseSize.value = null;
    try { databaseSize.value = (await request<{ sizeBytes: number | null }>('/database')).sizeBytes; }
    catch (e) { showError(e); }
}
function toggleTheme() {
    darkTheme.value = !darkTheme.value;
    document.documentElement.classList.toggle('app-dark', darkTheme.value);
    try { localStorage.setItem('dashboard-theme', darkTheme.value ? 'dark' : 'light'); }
    catch (e) { showError(new Error(`Unable to save the dashboard theme preference: ${e instanceof Error ? e.message : String(e)}`)); }
}
function keydown(e: KeyboardEvent) {
    if (e.ctrlKey && e.shiftKey && e.code === 'KeyD') { e.preventDefault(); if (settingsVisible.value) settingsVisible.value = false; else void openSettings(); }
    else if (e.target === document.body && tab.value === 'statistics' && !settingsVisible.value && !selectedResult.value && !document.querySelector('[aria-modal="true"]') && gridNavigation.value) void navigateGrid(e, gridNavigation.value);
}
function updateScrollTop() { showScrollTop.value = window.scrollY > 200; }
function windowScrollToTop() { window.scrollTo({ top: 0, behavior: 'smooth' }); }
function togglePause() { paused.value = !paused.value; if (!paused.value) events.value = eventBuffer.slice(); }
function clearEvents() { eventBuffer.length = 0; events.value = []; }
onMounted(async () => {
    document.addEventListener('keydown', keydown);
    window.addEventListener('scroll', updateScrollTop, { passive: true });
    updateScrollTop();
    hub.on('ReceiveLogEvent', (event: LogEvent) => {
        eventBuffer.unshift(event);
        if (eventBuffer.length > 500) eventBuffer.pop();
        if (!paused.value && tab.value === 'realtime' && eventFrame === null) {
            eventFrame = requestAnimationFrame(() => { eventFrame = null; if (!paused.value && tab.value === 'realtime') events.value = eventBuffer.slice(); });
        }
        if (showLiveEvent(event)) void handleLive(event.message);
    });
    hub.onreconnecting(() => { connected.value = false; }); hub.onreconnected(() => { connected.value = true; });
    hub.onclose(() => { connected.value = false; window.dispatchEvent(new Event('dashboard-check-session')); });
    void hub.start().then(() => { connected.value = true; }).catch(e => { showError(e); window.dispatchEvent(new Event('dashboard-check-session')); });
    const hasInitialDates = !!from.value && !!to.value;
    if (hasInitialDates) void refresh();
    if (tab.value === 'search') { void openTab('search'); if (query.value) void runSearch(); }
    try {
        config.value = await request<Config>('/config');
        const today = config.value.serverTime.slice(0,10); if (!from.value) from.value = `${today}T00:00:00`; if (!to.value) to.value = `${today}T23:59:59`;
        if (!hasInitialDates) void refresh();
        if (tab.value === 'worldview') void openTab('worldview');
    } catch (e) { showError(e); }
});
onBeforeUnmount(() => { document.removeEventListener('keydown', keydown); window.removeEventListener('scroll', updateScrollTop); liveGeneration++; if (eventFrame !== null) cancelAnimationFrame(eventFrame); window.mapboxWorldView?.dispose(); void hub.stop(); });
</script>

<template>
  <main class="dashboard">
    <div class="brandbar">
      <span><i class="pi pi-bolt brand-icon" aria-hidden="true"></i> Reverse Proxy Dashboard</span>
      <div class="brand-actions">
        <span class="brand-caption">Real-time monitoring</span>
        <Button icon="pi pi-bars" aria-label="Account and settings" aria-haspopup="dialog" aria-controls="account-menu" :aria-expanded="accountMenuVisible" size="small" severity="secondary" text @click="accountMenu?.toggle($event)" />
        <Popover id="account-menu" ref="accountMenu" @show="accountMenuVisible = true" @hide="accountMenuVisible = false">
          <div class="account-menu">
            <div class="account-details"><i class="pi pi-user" aria-hidden="true"></i><div><small>Signed in as</small><span :title="userName">{{ userName }}</span></div></div>
            <Button icon="pi pi-cog" label="Settings" size="small" severity="secondary" text autofocus @click="openSettings" />
            <Button :icon="darkTheme ? 'pi pi-sun' : 'pi pi-moon'" :label="darkTheme ? 'Light theme' : 'Night theme'" :aria-pressed="darkTheme" size="small" severity="secondary" text @click="toggleTheme" />
            <Button icon="pi pi-sign-out" label="Sign out" size="small" severity="secondary" text :loading="signingOut" @click="$emit('signOut')" />
          </div>
        </Popover>
      </div>
    </div>
    <div class="dashboard-content">
    <header class="topbar"><div><h1><i class="pi pi-gauge" aria-hidden="true"></i> Dashboard</h1><span>Monitor your reverse proxy connections in real-time</span></div>
      <div class="controls"><label>From <InputText v-model="from" type="datetime-local" step="1" size="small" /></label><label>To <InputText v-model="to" type="datetime-local" step="1" size="small" /></label><Button icon="pi pi-refresh" aria-label="Refresh" size="small" :loading="busy" @click="refresh(true)" /><Select v-model="quickSelection" placeholder="Quick" :options="['Today','Yesterday','This Week','This Month','This Year','Last Year']" size="small" @update:model-value="quickRange" /></div>
    </header>
    <nav class="tabs" aria-label="Dashboard sections"><Button v-for="name in tabs" :key="name" :label="name === 'worldview' ? 'World View' : name[0]!.toUpperCase()+name.slice(1)" :icon="tabIcons[name]" class="nav-tab" :class="{ active: tab === name }" :aria-current="tab === name ? 'page' : undefined" size="small" text @click="openTab(name, $event)" /></nav>
    <Message v-if="error" severity="error" closable @close="error = ''">{{ error }}</Message>
    <section v-if="tab === 'statistics'">
      <div class="stats">
        <div class="stat-card"><span class="stat-icon stat-primary"><i class="pi pi-bolt" aria-hidden="true"></i></span><div class="stat-content"><small>Total connections</small><template v-if="stats.connections"><strong :title="stats.connections.totalConnections.toLocaleString()">{{ formatNumber(stats.connections.totalConnections) }}</strong><span><b class="text-success">{{ formatNumber(stats.connections.forwardConnections) }}</b> Forward · <b class="text-warning">{{ formatNumber(stats.connections.honeypotConnections) }}</b> Honeypot</span></template><span v-else-if="statsErrors.connections" class="load-error" role="alert">Failed: {{ statsErrors.connections }}</span><span v-else>Loading...</span></div></div>
        <div class="stat-card"><span class="stat-icon stat-secondary"><i class="pi pi-trophy" aria-hidden="true"></i></span><div class="stat-content"><small>Top connection</small><template v-if="stats.top !== undefined"><Button v-if="stats.top" link class="stat-link" :label="stats.top.ipAddress" @click="filterByTopIP(stats.top!.ipAddress)" /><strong v-else>—</strong><span v-if="stats.top">{{ formatNumber(stats.top.hits) }} hits <template v-if="stats.top.countryCode"> · <img v-if="flagUrl(stats.top.countryCode)" class="country-flag" :src="flagUrl(stats.top.countryCode)" alt="" /> {{ stats.top.countryName || stats.top.countryCode }}</template></span><span v-else>No connections</span></template><span v-else-if="statsErrors.top" class="load-error" role="alert">Failed: {{ statsErrors.top }}</span><span v-else>Loading...</span></div></div>
        <div class="stat-card"><span class="stat-icon stat-info"><i class="pi pi-arrows-v" aria-hidden="true"></i></span><div class="stat-content"><small>Bandwidth</small><template v-if="stats.bandwidth"><strong>{{ formatBytes(stats.bandwidth.totalBytes) }}</strong><span><b class="text-primary">↓ {{ formatBytes(stats.bandwidth.incomingBytes) }}</b> In · <b class="text-success">↑ {{ formatBytes(stats.bandwidth.outgoingBytes) }}</b> Out</span></template><span v-else-if="statsErrors.bandwidth" class="load-error" role="alert">Failed: {{ statsErrors.bandwidth }}</span><span v-else>Loading...</span></div></div>
        <div class="stat-card"><span class="stat-icon stat-info"><i class="pi pi-globe" aria-hidden="true"></i></span><div class="stat-content"><small>Source</small><strong v-if="stats.ips !== undefined" :title="stats.ips.toLocaleString()">{{ formatNumber(stats.ips) }}</strong><span v-else-if="statsErrors.ips" class="load-error" role="alert">IP count failed: {{ statsErrors.ips }}</span><span v-else>Loading IPs...</span><span v-if="stats.ports !== undefined">Distinct IPs · {{ formatNumber(stats.ports) }} distinct ports</span><span v-else-if="statsErrors.ports" class="load-error" role="alert">Port count failed: {{ statsErrors.ports }}</span><span v-else>Loading ports...</span></div></div>
        <div class="stat-card"><span class="stat-icon stat-danger"><i class="pi pi-shield" aria-hidden="true"></i></span><div class="stat-content"><small>Blacklisted</small><template v-if="stats.blocked !== undefined"><strong :title="stats.blocked.toLocaleString()">{{ formatNumber(stats.blocked) }}</strong><span v-if="stats.ips !== undefined">{{ stats.ips ? `${(stats.blocked / stats.ips * 100).toFixed(1)}% of unique IPs` : 'Blocked addresses' }}</span><span v-else-if="statsErrors.ips" class="load-error" role="alert">Percentage unavailable: {{ statsErrors.ips }}</span><span v-else>Loading percentage...</span></template><span v-else-if="statsErrors.blocked" class="load-error" role="alert">Failed: {{ statsErrors.blocked }}</span><span v-else>Loading...</span></div></div>
      </div>
      <div class="panel connection-panel"><div class="panel-head"><b><i class="pi pi-list" aria-hidden="true"></i> Connection Log</b><span v-if="connections">{{ connections.totalCount.toLocaleString() }} total records</span><span v-else-if="!connectionsLoading">Unavailable</span><PageControls :page="page" :total-pages="connections?.totalPages ?? 0" label="Connection pages" @change="changePage" /><Button icon="pi pi-expand" aria-label="Expand all" title="Expand all" size="small" outlined :loading="expandingAll" @click="expandAll" /><Button icon="pi pi-minus" aria-label="Collapse all" title="Collapse all" size="small" outlined @click="collapseAll" /></div>
        <p v-if="statsErrors.countries" class="load-error filter-error" role="alert">Country filter failed: {{ statsErrors.countries }}</p>
        <p v-if="connections && connectionsError" class="load-error filter-error" role="alert">Failed to load page: {{ connectionsError }}</p>
        <span id="grid-navigation-help" class="visually-hidden">Use arrow keys to select rows or change pages, Page Up and Page Down to move ten rows, and Enter or Space to expand or collapse.</span>
        <div ref="gridNavigation" tabindex="0" aria-label="Connection log keyboard navigation" aria-describedby="grid-navigation-help" title="Use arrow keys to select rows or change pages, Page Up and Page Down to move ten rows, and Enter or Space to expand or collapse." @keydown="tableKeydown">
        <DataTable :value="gridRows" :aria-busy="connectionsLoading" data-key="gridSlot" :expanded-rows="gridExpandedRows" :row-class="rowClass" :filters="gridFilters" filter-display="row" lazy size="small" scrollable @row-click="rowClicked">
          <Column field="actions" :show-filter-menu="false"><template #filter><Button icon="pi pi-filter-slash" aria-label="Clear filters" title="Clear filters" text size="small" @click="Object.assign(filter, { type:'',address:'',remotePort:'',localAddress:'',localPort:'',blacklisted:'',country:'' }); changeFilter()" /></template><template #body="{ data }"><button v-if="connections?.sessionsWithData.includes(data.sessionId)" type="button" class="grid-row-button expand-toggle" :aria-expanded="!!expanded[data.sessionId]" :aria-busy="loadingSessions.has(data.sessionId)" :aria-disabled="loadingSessions.has(data.sessionId)" aria-label="Toggle connection data" @focus="selectConnection(data)" @click.stop="expandButtonClicked($event, data)"><i class="pi" :class="loadingSessions.has(data.sessionId) ? 'pi-spinner pi-spin' : expanded[data.sessionId] ? 'pi-chevron-down' : 'pi-chevron-right'" aria-hidden="true"></i></button><span v-else class="muted">−</span></template></Column>
          <Column field="connectionTime"><template #header><button class="sort" @click="changeSort('ConnectionTime')">Time <i v-if="sort === 'ConnectionTime'" :class="descending ? 'pi pi-sort-down' : 'pi pi-sort-up'"></i></button></template><template #body="{ data }"><span class="time-date">{{ formatConnectionDate(data.connectionTime) }}</span> <span class="muted">{{ data.connectionTime?.slice(11,19) }}</span></template></Column>
          <Column field="sessionId" header="Session"><template #body="{ data }"><code class="session-id" :title="data.sessionId">{{ data.sessionId?.slice(0,8) }}</code></template></Column>
          <Column field="proxyType" :show-filter-menu="false"><template #header><button class="sort" @click="changeSort('ProxyType')">Type <i v-if="sort === 'ProxyType'" :class="descending ? 'pi pi-sort-down' : 'pi pi-sort-up'"></i></button></template><template #filter><Select v-model="filter.type" :options="typeOptions" option-label="label" option-value="value" placeholder="All" aria-label="Connection type" size="small" @change="changeFilter" /></template><template #body="{ data }"><span class="type-tag" :class="{ 'type-tag-warn': data.proxyType === 'HoneyPot' }"><i class="pi" :class="data.proxyType === 'HoneyPot' ? 'pi-bullseye' : 'pi-arrow-right'" aria-hidden="true"></i>{{ data.proxyType === 'HoneyPot' ? 'Honeypot' : data.proxyType }}</span></template></Column>
          <Column field="remoteAddress" :show-filter-menu="false"><template #header><button class="sort" @click="changeSort('RemoteAddress')">Remote IP <i v-if="sort === 'RemoteAddress'" :class="descending ? 'pi pi-sort-down' : 'pi pi-sort-up'"></i></button></template><template #filter><InputText v-model="filter.address" placeholder="Filter..." aria-label="Remote IP filter" size="small" @change="changeFilter" /></template>
            <template #body="{ data }"><ConnectionCellActions field-label="remote IP" :value="data.remoteAddress" @filter="filterByCell('address', data.remoteAddress)" @copy="copy(data.remoteAddress)"><button type="button" class="grid-row-button address-link" @click.stop="detailsPopup?.showIP($event, data.remoteAddress)">{{ data.remoteAddress }}</button></ConnectionCellActions></template>
          </Column>
          <Column field="status" header="Status" :show-filter-menu="false"><template #filter><Select v-model="filter.blacklisted" :options="blockedOptions" option-label="label" option-value="value" placeholder="All" aria-label="Blocked status" size="small" @change="changeFilter" /></template><template #body="{ data }"><button v-if="connections?.blacklistedIPs.includes(data.remoteAddress)" type="button" class="grid-row-button status-badge" @click.stop="detailsPopup?.showIP($event, data.remoteAddress)"><i class="pi pi-shield" aria-hidden="true"></i>Blocked</button></template></Column>
          <Column field="country" header="Country" :show-filter-menu="false"><template #filter><Select v-model="filter.country" :options="countryOptions" option-label="label" option-value="countryCode" :filter-fields="['countryName','countryCode']" placeholder="All" aria-label="Country filter" filter size="small" @change="changeFilter" /></template><template #body="{ data }"><button v-if="connections?.countryCodeMap[data.remoteAddress]" type="button" class="grid-row-button country-badge" @click.stop="detailsPopup?.showIP($event, data.remoteAddress)"><img v-if="flagUrl(connections.countryCodeMap[data.remoteAddress])" class="country-flag" :src="flagUrl(connections.countryCodeMap[data.remoteAddress])" alt="" /><span>{{ connections.countryCodeMap[data.remoteAddress] }}</span></button></template></Column>
          <Column field="remotePort" :show-filter-menu="false"><template #header><button class="sort" @click="changeSort('RemotePort')">Port <i v-if="sort === 'RemotePort'" :class="descending ? 'pi pi-sort-down' : 'pi pi-sort-up'"></i></button></template><template #filter><InputText v-model="filter.remotePort" placeholder="Filter..." aria-label="Remote port filter" size="small" @change="changeFilter" /></template>
            <template #body="{ data }"><ConnectionCellActions field-label="remote port" :value="data.remotePort" @filter="filterByCell('remotePort', data.remotePort)" @copy="copy(String(data.remotePort))"><button type="button" class="grid-row-button address-link" @click.stop="detailsPopup?.showPort($event, data.remotePort)">{{ data.remotePort }}</button></ConnectionCellActions></template>
          </Column>
          <Column field="direction"><template #body><i class="pi pi-arrow-right direction-arrow" aria-hidden="true"></i></template></Column>
          <Column field="localAddress" :show-filter-menu="false"><template #header><button class="sort" @click="changeSort('LocalAddress')">Local address <i v-if="sort === 'LocalAddress'" :class="descending ? 'pi pi-sort-down' : 'pi pi-sort-up'"></i></button></template><template #filter><InputText v-model="filter.localAddress" placeholder="Filter..." aria-label="Local address filter" size="small" @change="changeFilter" /></template>
            <template #body="{ data }"><ConnectionCellActions field-label="local IP" :value="data.localAddress" @filter="filterByCell('localAddress', data.localAddress)" @copy="copy(data.localAddress)"><code class="local-address">{{ data.localAddress }}</code></ConnectionCellActions></template>
          </Column>
          <Column field="localPort" :show-filter-menu="false"><template #header><button class="sort" @click="changeSort('LocalPort')">Port <i v-if="sort === 'LocalPort'" :class="descending ? 'pi pi-sort-down' : 'pi pi-sort-up'"></i></button></template><template #filter><InputText v-model="filter.localPort" placeholder="Filter..." aria-label="Local port filter" size="small" @change="changeFilter" /></template>
            <template #body="{ data }"><ConnectionCellActions field-label="local port" :value="data.localPort" @filter="filterByCell('localPort', data.localPort)" @copy="copy(String(data.localPort))"><button type="button" class="grid-row-button address-link" @click.stop="detailsPopup?.showPort($event, data.localPort)">{{ data.localPort }}</button></ConnectionCellActions></template>
          </Column>
          <template #expansion="{ data }">
            <ol v-if="sessionData[data.sessionId]?.items.length" class="payload-list" :aria-label="sessionData[data.sessionId]?.inferredOrder ? 'Connection data in inferred HTTP order' : 'Connection data in recorded order'">
              <li v-for="(item, index) in sessionData[data.sessionId]?.items" :key="item.id" class="payload">
                <small v-if="index === 0 && sessionData[data.sessionId]?.inferredOrder">Order inferred from HTTP request and response.</small>
                <div class="payload-heading">
                  <Tag class="payload-tag" :severity="item.communicationDirection === 'Incoming' ? 'info' : item.communicationDirection === 'Outgoing' ? 'success' : 'secondary'" :icon="item.communicationDirection === 'Incoming' ? 'pi pi-arrow-down-left' : item.communicationDirection === 'Outgoing' ? 'pi pi-arrow-up-right' : undefined" :value="item.communicationDirection || 'Unknown'" />
                  <span v-if="item.communicationDirection === 'Incoming'">Remote → Local</span><span v-else-if="item.communicationDirection === 'Outgoing'">Local → Remote</span>
                  <span>{{ formatBytes(item.dataSize) }}</span>
                  <Button icon="pi pi-copy" aria-label="Copy data" title="Copy data" text size="small" @click.stop="copy(item.data ?? '')" />
                </div>
                <pre>{{ item.data }}</pre>
              </li>
            </ol>
            <p v-else class="payload-empty">No data recorded for this connection.</p>
          </template>
          <template #empty><div v-if="connectionsLoading" class="grid-loading" role="status"><i class="pi pi-spinner pi-spin" aria-hidden="true"></i><span class="visually-hidden">Loading connections...</span></div><span v-else-if="connectionsError" class="load-error" role="alert">Failed to load connections: {{ connectionsError }}</span><span v-else>No connections found.</span></template>
        </DataTable>
        </div>
      </div>
    </section>
    <section v-if="tab === 'realtime'" class="panel realtime-panel">
      <div class="panel-head realtime-head">
        <div class="realtime-title"><b><i class="pi pi-wifi" aria-hidden="true"></i> Realtime Event Feed</b><Tag :severity="connected ? 'success' : 'danger'" :value="connected ? 'CONNECTED' : 'DISCONNECTED'" /></div>
        <div class="realtime-controls"><span>{{ visibleEvents.length }} events</span><Button icon="pi pi-trash" aria-label="Clear events" title="Clear events" size="small" severity="secondary" outlined @click="clearEvents" /><Button :label="paused ? 'Resume' : 'Pause'" :icon="paused ? 'pi pi-play' : 'pi pi-pause'" size="small" severity="secondary" outlined :aria-pressed="paused" @click="togglePause" /><Button label="Terminal" icon="pi pi-desktop" size="small" :severity="terminal ? 'contrast' : 'secondary'" :outlined="!terminal" :aria-pressed="terminal" @click="terminal = !terminal" /></div>
      </div>
      <div class="event-list" :class="{ terminal }" tabindex="0" aria-label="Realtime events">
        <div v-for="(event, index) in visibleEvents" :key="index" class="event" :class="`level-${levelName(event.level).toLowerCase()}`"><span class="event-time">{{ event.timestamp?.replace('T',' ').slice(0,23) }}</span><span class="event-level">{{ levelName(event.level).toUpperCase() }}</span><code class="event-session">{{ event.correlationId?.slice(0,8) || '—' }}</code><span class="event-message">{{ event.message }}<span v-if="event.exceptionMessage" class="event-exception"> {{ event.exceptionMessage }}</span></span></div>
        <p v-if="!events.length" class="event-empty">Waiting for events from the reverse proxy server. Ensure DashboardUrl is configured.</p>
        <p v-else-if="!visibleEvents.length" class="event-empty">No matching events yet. Local traffic is hidden.</p>
      </div>
    </section>
    <section v-show="tab === 'worldview'" class="panel world"><div class="panel-head"><b>World View</b><span v-if="countryLoading">Loading country data...</span><span v-else>{{ countryTotal }} countries · {{ countryCounts.reduce((sum,c) => sum + (c.connectionCount ?? 0), 0).toLocaleString() }} connections</span><Button :label="mapLive ? 'Live ON' : 'Live'" size="small" :disabled="!mapReady" :aria-pressed="mapLive" @click="toggleMapLive" /><span v-if="mapLive && !connected" class="status-disconnected">Disconnected</span><Button label="Light" size="small" :outlined="mapDark" :disabled="!mapReady" :aria-pressed="!mapDark" @click="setMapStyle(false)" /><Button label="Dark" size="small" :outlined="!mapDark" :disabled="!mapReady" :aria-pressed="mapDark" @click="setMapStyle(true)" /></div><Message v-if="countryError" severity="error">{{ countryError }}</Message><Message v-if="mapError" severity="error">{{ mapError }}</Message><div id="world-map" class="world-map-container"></div><div v-if="countryCounts.length" class="legend">Connections by country <span>Low</span><i></i><span>High</span></div></section>
    <section v-if="tab === 'search'" class="panel"><div class="panel-head"><InputText id="search-input" v-model="query" :placeholder="stats.searchCount !== undefined ? `Search ${stats.searchCount} records...` : 'Search records...'" aria-label="Search connection data" size="small" @keyup.enter="searchPage = 1; runSearch()" /><Button v-if="query" icon="pi pi-times" aria-label="Clear search" size="small" outlined @click="clearSearch" /><Button icon="pi pi-search" aria-label="Search" size="small" @click="searchPage = 1; runSearch()" /><Button :label="searchDates ? 'Date filter on' : 'Date filter off'" size="small" outlined :aria-pressed="searchDates" @click="searchDates = !searchDates; searchPage = 1; runSearch()" /><Select v-model="searchSort" :options="['Relevance','Newest','Oldest','Largest']" aria-label="Search sort order" size="small" @change="changeSearchSort" /><span v-if="statsErrors.searchCount" class="load-error" role="alert">Search count failed: {{ statsErrors.searchCount }}</span><span v-if="results">{{ results.totalCount.toLocaleString() }} results · {{ (results.elapsedMilliseconds / 1000).toFixed(2) }}s</span><PageControls :page="searchPage" :total-pages="results?.totalPages ?? 0" label="Search result pages" @change="changeSearchPage" /></div><div class="search-grid"><article v-for="item in results?.items" :key="item.id" class="search-card"><div><b>{{ item.remoteAddress }}{{ item.remoteAddress ? `:${item.remotePort}` : '' }}</b> {{ item.countryCode }} {{ item.proxyType }}</div><small>{{ item.connectionTime?.replace('T',' ').slice(0,19) }} · {{ formatBytes(item.dataSize) }}</small><pre><template v-for="(part,index) in highlightParts(item.snippet)" :key="index"><mark v-if="part.mark">{{ part.text }}</mark><template v-else>{{ part.text }}</template></template></pre><Button icon="pi pi-expand" aria-label="View data" size="small" outlined @click="openResult(item)" /><Button icon="pi pi-copy" aria-label="Copy data" size="small" outlined @click="copyResult(item)" /></article><p v-if="!results">Full-text search across connection data.</p><p v-else-if="!results.items.length">No results found.</p></div></section>
    <section v-if="tab === 'about'" class="panel content"><h2>Reverse Proxy Server</h2><p>A TCP reverse proxy and honeypot that captures connection activity in SQLite.</p><div class="about-grid"><div><p><strong>Forward proxy</strong> — relays TCP traffic with request and response capture.</p><p><strong>Honeypot and Sentinel modes</strong> — capture incoming connections and payloads.</p><p><strong>AbuseIPDB</strong> — cross-references, blacklists and reports abusive IPs.</p><p><strong>Composite logging</strong> — console, file and SignalR outputs.</p><p><strong>Dashboard</strong> — statistics, filtering, search, live feed and World View.</p></div><div><h3>Environment</h3><dl class="detail-list"><dt>Database</dt><dd>{{ config?.database.path }}</dd><dt>Runtime</dt><dd>{{ config?.runtime }}</dd><dt>OS</dt><dd>{{ config?.os }}</dd></dl><h3>Source code</h3><p><a href="https://github.com/neilcaruana/.netcorereverseproxy" target="_blank" rel="noopener noreferrer">ReverseProxyServer</a> · <a href="https://github.com/neilcaruana/Kavalan" target="_blank" rel="noopener noreferrer">Kavalan Libraries</a></p><a href="/legacy">Open the legacy dashboard</a></div></div></section>
    <Button v-if="showScrollTop" class="scroll-top" icon="pi pi-arrow-up" aria-label="Back to top" @click="windowScrollToTop" />
    <DetailsPopup ref="detailsPopup" @error="showError" />
    <Dialog :visible="!!selectedResult" modal header="Connection Data" class="detail-dialog" @update:visible="selectedResult = null; detailGeneration++"><pre><template v-for="(part,index) in highlightedParts" :key="index"><mark v-if="part.mark">{{ part.text }}</mark><template v-else>{{ part.text }}</template></template></pre><Button v-if="selectedResult" label="Copy" size="small" @click="copyResult(selectedResult)" /></Dialog>
    <Dialog v-model:visible="settingsVisible" modal header="Settings" class="settings-dialog"><h4>Traffic visibility</h4><div class="settings-buttons"><ToggleSwitch input-id="hide-local-traffic" :model-value="hideLocalTraffic" @update:model-value="changeTrafficVisibility" /><label for="hide-local-traffic">Hide local network traffic</label></div><h4>Database</h4><div class="settings-buttons database-buttons"><Button v-for="target in ['Release','Debug']" :key="target" :label="`${target}: ${target === 'Release' ? config?.database.releasePath : config?.database.debugPath}`" size="small" :outlined="config?.database.path !== (target === 'Release' ? config?.database.releasePath : config?.database.debugPath)" @click="switchDatabase(target)" /></div><h4>Database size</h4><p>{{ databaseSize === null ? '—' : formatBytes(databaseSize) }}</p><h4>Connection Log Page Size</h4><div class="settings-buttons"><Button v-for="size in [25,50,100,200]" :key="size" :label="String(size)" size="small" :outlined="pageSize !== size" @click="pageSize = size; page = 1; loadConnections()" /></div></Dialog>
    </div>
  </main>
</template>
