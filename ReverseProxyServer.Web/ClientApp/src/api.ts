export async function request<T>(path: string, params?: Record<string, string | number | boolean | null | undefined>, init?: RequestInit): Promise<T> {
    const url = new URL(`/api/dashboard${path}`, window.location.origin);
    for (const [key, value] of Object.entries(params ?? {})) {
        if (value !== null && value !== undefined && value !== '') url.searchParams.set(key, String(value));
    }
    const response = await fetch(url, init);
    if (response.status === 401) window.dispatchEvent(new Event('dashboard-session-expired'));
    if (!response.ok) throw new Error(`${response.status} ${response.statusText}: ${await response.text()}`);
    return await response.json() as T;
}
