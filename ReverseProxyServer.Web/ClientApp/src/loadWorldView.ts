const mapbox = 'https://api.mapbox.com/mapbox-gl-js/v3.37.0/mapbox-gl';

function loadResource(element: HTMLLinkElement | HTMLScriptElement, label: string) {
    return new Promise<void>((resolve, reject) => {
        element.onload = () => resolve();
        element.onerror = () => {
            element.remove();
            reject(new Error(`Could not load ${label}.`));
        };
        document.head.append(element);
    });
}

function loadScript(src: string, label: string) {
    const script = document.createElement('script');
    script.src = src;
    return loadResource(script, label);
}

let styles: Promise<void> | undefined;
let scripts: Promise<void> | undefined;

export async function loadWorldView() {
    if (!styles) {
        const link = document.createElement('link');
        link.rel = 'stylesheet';
        link.href = `${mapbox}.css`;
        styles = loadResource(link, 'Mapbox styles').catch(error => { styles = undefined; throw error; });
    }
    scripts ??= loadScript(`${mapbox}.js`, 'Mapbox GL JS')
        .then(() => loadScript('/js/mapbox-worldview.js?v=5', 'the World View map helper'))
        .catch(error => { scripts = undefined; throw error; });
    await Promise.all([styles, scripts]);
    if (!window.mapboxWorldView) throw new Error('The World View map helper did not initialize.');
    return window.mapboxWorldView;
}