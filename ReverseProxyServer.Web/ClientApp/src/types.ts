export interface Config {
    mapboxAccessToken: string | null;
    serverCountryCode: string;
    serverTime: string;
    antiforgeryToken: string;
    database: { path: string; releasePath: string; debugPath: string };
    runtime: string;
    os: string;
}
export interface Country { countryCode: string; countryName: string; connectionCount?: number }
export interface Statistics {
    connections: { totalConnections: number; forwardConnections: number; honeypotConnections: number; blacklistedConnections: number };
    ips: number; ports: number;
    top: { ipAddress: string; hits: number; countryCode: string | null; countryName: string | null } | null;
    bandwidth: { incomingBytes: number; outgoingBytes: number; totalBytes: number };
    countries: Country[]; searchCount: number;
}
export interface Connection {
    id: number; sessionId: string; connectionTime: string; proxyType: string;
    remoteAddress: string; remotePort: number; localAddress: string; localPort: number;
}
export interface ConnectionData { id: number; communicationDirection: string | null; data: string | null; dataSize: number }
export type ConnectionPayloadState =
    | { status: 'ready'; items: ConnectionData[]; inferredOrder: boolean }
    | { status: 'error'; message: string };
export interface IPDetails {
    ipAddress: string; hits: number; lastConnectionTime: string | null; isBlacklisted: boolean;
    abuseConfidence: number | null; countryCode: string | null; countryName: string | null; isp: string | null;
    domain: string | null; usageType: string | null; totalReports: number | null; distinctUserCount: number | null;
    lastReportedAt: string | null; hasAbuseData: boolean;
}
export interface PortInfo { port: number; serviceName: string; protocol: string; description: string }
export interface Paged<T> {
    items: T[]; totalCount: number; page: number; pageSize: number; totalPages: number;
    elapsedMilliseconds: number; hasPreviousPage: boolean; hasNextPage: boolean;
}
export interface ConnectionsPage extends Paged<Connection> {
    sessionsWithData: string[]; blacklistedIPs: string[]; countryCodeMap: Record<string, string>;
}
export interface SearchResult {
    id: number; sessionId: string; snippet: string; metadataLoaded: boolean; communicationDirection: string;
    dataSize: number; connectionTime: string | null; proxyType: string; remoteAddress: string;
    remotePort: number; countryCode: string | null; countryName: string | null;
}
export interface LogEvent { timestamp: string; level: number | string; message: string; correlationId: string | null; exceptionMessage: string | null; isLocalTraffic?: boolean | null }
export interface MapHelper {
    init(id: string, token: string, callbacks: { invokeMethodAsync(name: string, value: string): Promise<void> }): Promise<boolean>;
    setCountryData(data: Country[]): void; setStyle(dark: boolean): void; resize(): void; dispose(): void;
    startRealtime(code: string): void; stopRealtime(): void; addPulse(code: string): void;
}
declare global { interface Window { mapboxWorldView?: MapHelper } }
