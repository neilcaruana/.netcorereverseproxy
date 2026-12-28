window.mapboxWorldView = (() => {
    "use strict";

    const sourceId = "world-view-countries";
    const layerId = "world-view-heatmap";
    const stops = [
        [0, [255, 255, 178]],
        [0.25, [254, 204, 92]],
        [0.5, [253, 141, 60]],
        [0.75, [240, 59, 32]],
        [1, [189, 0, 38]]
    ];
    const countryCoordinates = {
        AF:[33,65],AL:[41,20],DZ:[28,3],AD:[42.5,1.5],AO:[-12.5,18.5],AG:[17.05,-61.8],AR:[-34,-64],
        AM:[40,45],AU:[-27,133],AT:[47.3,13.3],AZ:[40.5,47.5],BS:[24.25,-76],BH:[26,50.5],BD:[24,90],
        BB:[13.2,-59.5],BY:[53,28],BE:[50.8,4],BZ:[17.25,-88.75],BJ:[9.5,2.25],BT:[27.5,90.5],
        BO:[-17,-65],BA:[44,18],BW:[-22,24],BR:[-10,-55],BN:[4.5,114.7],BG:[43,25],BF:[13,-2],
        BI:[-3.5,30],KH:[13,105],CM:[6,12],CA:[60,-95],CV:[16,-24],CF:[7,21],TD:[15,19],CL:[-30,-71],
        CN:[35,105],CO:[4,-72],KM:[-12.2,44.25],CG:[-1,15],CD:[-3,23],CR:[10,-84],CI:[8,-5.5],
        HR:[45.2,15.5],CU:[21.5,-80],CY:[35,33],CZ:[49.75,15.5],DK:[56,10],DJ:[11.5,43],DM:[15.4,-61.4],
        DO:[19,-70.7],EC:[-2,-77.5],EG:[27,30],SV:[13.8,-88.9],GQ:[2,10],ER:[15,39],EE:[59,26],
        SZ:[-26.5,31.5],ET:[8,38],FJ:[-18,175],FI:[64,26],FR:[46,2],GA:[-1,11.75],GM:[13.5,-16.5],
        GE:[42,43.5],DE:[51,9],GH:[8,-2],GR:[39,22],GD:[12.1,-61.7],GT:[15.5,-90.25],GN:[11,-10],
        GW:[12,-15],GY:[5,-59],HT:[19,-72.4],HN:[15,-86.5],HU:[47,20],IS:[65,-18],IN:[20,77],
        ID:[-5,120],IR:[32,53],IQ:[33,44],IE:[53,-8],IL:[31.5,34.75],IT:[42.8,12.8],JM:[18.25,-77.5],
        JP:[36,138],JO:[31,36],KZ:[48,68],KE:[1,38],KI:[1.4,173],KP:[40,127],KR:[37,127.5],
        KW:[29.5,47.75],KG:[41,75],LA:[18,105],LV:[57,25],LB:[33.8,35.8],LS:[-29.5,28.5],
        LR:[6.5,-9.5],LY:[25,17],LI:[47.3,9.5],LT:[56,24],LU:[49.75,6.2],MG:[-20,47],MW:[-13.5,34],
        MY:[2.5,112.5],MV:[3.25,73],ML:[17,-4],MT:[35.9,14.4],MH:[9,168],MR:[20,-12],MU:[-20.3,57.6],
        MX:[23,-102],FM:[6.9,158.2],MD:[47,29],MC:[43.7,7.4],MN:[46,105],ME:[42.5,19.3],MA:[32,-5],
        MZ:[-18.25,35],MM:[22,98],NA:[-22,17],NR:[-0.5,166.9],NP:[28,84],NL:[52.5,5.75],NZ:[-42,174],
        NI:[13,-85],NE:[16,8],NG:[10,8],MK:[41.5,22],NO:[62,10],OM:[21,57],PK:[30,70],PW:[7.5,134.5],
        PA:[9,-80],PG:[-6,147],PY:[-23,-58],PE:[-10,-76],PH:[13,122],PL:[52,20],PT:[39.5,-8],
        QA:[25.5,51.25],RO:[46,25],RU:[60,100],RW:[-2,30],KN:[17.3,-62.7],LC:[13.9,-61],
        VC:[13.25,-61.2],WS:[-13.6,-172.3],SM:[43.9,12.4],ST:[1,7],SA:[25,45],SN:[14,-14],
        RS:[44,21],SC:[-4.6,55.5],SL:[8.5,-11.5],SG:[1.4,103.8],SK:[48.7,19.5],SI:[46.1,14.8],
        SB:[-8,159],SO:[10,49],ZA:[-29,24],SS:[7,30],ES:[40,-4],LK:[7,81],SD:[15,30],SR:[4,-56],
        SE:[62,15],CH:[47,8],SY:[35,38],TW:[23.5,121],TJ:[39,71],TZ:[-6,35],TH:[15,100],
        TL:[-8.8,126],TG:[8,1.2],TO:[-20,-175],TT:[11,-61],TN:[34,9],TR:[39,35],TM:[40,60],
        TV:[-8,178],UG:[1,32],UA:[49,32],AE:[24,54],GB:[54,-2],US:[38,-97],UY:[-33,-56],
        UZ:[41,64],VU:[-16,167],VE:[8,-66],VN:[16,106],YE:[15,48],ZM:[-15,30],ZW:[-20,30],
        XK:[42.6,20.9],PS:[31.9,35.2],HK:[22.3,114.2],MO:[22.2,113.5],PR:[18.2,-66.5],
        RE:[-21.1,55.5],GP:[16.2,-61.5],MQ:[14.7,-61],GF:[4,-53],NC:[-22.3,166.5],PF:[-15,-140],
        CW:[12.2,-69],AW:[12.5,-70],SX:[18,-63.1]
    };
    let map = null;
    let initialization = null;
    let mapResizeObserver = null;
    let tooltip = null;
    let tooltipCode = null;
    let counts = Object.create(null);
    let live = null;

    function heatColor(count, max) {
        const ratio = Math.log(count + 1) / Math.log(max + 1);
        let i = 1;
        while (i < stops.length - 1 && ratio > stops[i][0]) i++;
        const [low, from] = stops[i - 1];
        const [high, to] = stops[i];
        const t = (ratio - low) / (high - low);
        return `rgb(${from.map((value, index) => Math.round(value + (to[index] - value) * t)).join(",")})`;
    }

    function hideTooltip() {
        if (tooltip) tooltip.style.display = "none";
        tooltipCode = null;
    }

    function disposeMap() {
        stopRealtime();
        if (mapResizeObserver) mapResizeObserver.disconnect();
        mapResizeObserver = null;
        hideTooltip();
        if (tooltip) tooltip.remove();
        tooltip = null;
        if (map) map.remove();
        map = null;
        initialization = null;
        counts = Object.create(null);
    }

    function addCountryLayer(instance) {
        if (!instance.getSource(sourceId)) {
            instance.addSource(sourceId, {
                type: "vector",
                url: "mapbox://mapbox.country-boundaries-v1"
            });
        }
        if (instance.getLayer(layerId)) return;
        const before = instance.getStyle().layers.find(layer => layer.type === "symbol");
        instance.addLayer({
            id: layerId,
            type: "fill",
            source: sourceId,
            "source-layer": "country_boundaries",
            filter: ["all", ["==", ["get", "disputed"], "false"],
                ["any", ["==", "all", ["get", "worldview"]], ["in", "US", ["get", "worldview"]]]],
            paint: {
                "fill-color": ["match", ["get", "iso_3166_1"], "__NO_COUNTRY__", "rgba(0, 0, 0, 0)", "rgba(0, 0, 0, 0)"],
                "fill-opacity": 0.8
            }
        }, before && before.id);
    }

    function applyCountryData(instance) {
        if (!instance.getLayer(layerId)) return;
        const entries = Object.entries(counts);
        const max = entries.reduce((value, entry) => Math.max(value, entry[1]), 0);
        const color = ["match", ["get", "iso_3166_1"]];
        for (const [code, count] of entries) color.push(code, heatColor(count, max));
        if (!entries.length) color.push("__NO_COUNTRY__", "rgba(0, 0, 0, 0)");
        color.push("rgba(0, 0, 0, 0)");
        instance.setPaintProperty(layerId, "fill-color", color);
    }

    function attachCountryHandlers(instance, container, dotNetRef) {
        tooltip = document.createElement("div");
        tooltip.className = "world-map-tooltip";
        container.appendChild(tooltip);
        instance.on("mousemove", layerId, event => {
            const properties = event.features && event.features[0] && event.features[0].properties;
            const code = properties && String(properties.iso_3166_1 || "").toUpperCase();
            const count = code && counts[code];
            instance.getCanvas().style.cursor = count ? "pointer" : "";
            if (!count) {
                hideTooltip();
                return;
            }

            if (tooltipCode !== code) {
                const title = document.createElement("div");
                title.className = "fw-semibold mb-1";
                if (/^[A-Z]{2}$/.test(code)) {
                    const flag = document.createElement("img");
                    flag.src = `https://flagcdn.com/w20/${code.toLowerCase()}.png`;
                    flag.width = 14;
                    flag.height = 10;
                    flag.alt = "";
                    flag.className = "me-1";
                    title.appendChild(flag);
                }
                title.appendChild(document.createTextNode(properties.name_en || properties.name || code));
                const detail = document.createElement("span");
                detail.className = "text-muted";
                detail.textContent = `${count.toLocaleString()} connections`;
                tooltip.replaceChildren(title, detail);
                tooltipCode = code;
                tooltip.style.display = "block";
            }
            tooltip.style.left = `${Math.max(0, Math.min(event.point.x + 14, container.clientWidth - tooltip.offsetWidth))}px`;
            tooltip.style.top = `${Math.max(0, Math.min(event.point.y + 14, container.clientHeight - tooltip.offsetHeight))}px`;
        });
        instance.on("mouseleave", layerId, () => {
            instance.getCanvas().style.cursor = "";
            hideTooltip();
        });
        instance.on("click", layerId, event => {
            const properties = event.features && event.features[0] && event.features[0].properties;
            const code = properties && String(properties.iso_3166_1 || "").toUpperCase();
            if (!code || !counts[code]) return;
            dotNetRef.invokeMethodAsync("OnCountryClicked", code).catch(error => {
                console.error("Could not filter connections by country:", error);
                dotNetRef.invokeMethodAsync("OnMapError", "Could not open country-filtered connections.")
                    .catch(reportError => console.error("Could not report Mapbox error:", reportError));
            });
        });
    }

    function readCameraState() {
        const params = new URL(window.location.href).searchParams;
        const values = ["zoom", "lat", "lng"].map(key => params.get(key));
        if (values.some(value => value === null || value.trim() === "")) return null;
        const [zoom, lat, lng] = values.map(Number);
        if (![zoom, lat, lng].every(Number.isFinite) || zoom < 2 || zoom > 12 ||
            lat < -90 || lat > 90 || lng < -180 || lng > 180) return null;
        return { zoom, lat, lng };
    }

    function writeCameraState(url, instance) {
        const center = instance.getCenter();
        const lng = ((center.lng + 180) % 360 + 360) % 360 - 180;
        url.searchParams.set("zoom", instance.getZoom().toFixed(2));
        url.searchParams.set("lat", center.lat.toFixed(4));
        url.searchParams.set("lng", lng.toFixed(4));
    }

    function updateCameraUrl(instance) {
        const url = new URL(window.location.href);
        if (url.searchParams.get("tab") !== "worldview") return;
        writeCameraState(url, instance);
        window.history.replaceState(window.history.state, "", url);
    }

    function stopRealtime() {
        if (!live) return;
        if (live.frame !== null) cancelAnimationFrame(live.frame);
        live.observer.disconnect();
        live.canvas.remove();
        live = null;
    }

    function animateRealtime(now) {
        if (!live || !map) return;
        const { canvas, context, server, pulses } = live;
        live.frame = null;
        context.clearRect(0, 0, canvas.clientWidth, canvas.clientHeight);
        if (!canvas.clientWidth || !canvas.clientHeight) {
            pulses.length = 0;
            return;
        }

        for (let i = pulses.length - 1; i >= 0; i--) {
            if (now - pulses[i].started >= 2500) pulses.splice(i, 1);
        }
        if (!pulses.length) return;

        const serverLng = server[1] + Math.round((map.getCenter().lng - server[1]) / 360) * 360;
        const dest = map.project([serverLng, server[0]]);
        for (const pulse of pulses) {
            const sourceLng = serverLng + ((pulse.coords[1] - server[1] + 540) % 360) - 180;
            const src = map.project([sourceLng, pulse.coords[0]]);
            const dx = dest.x - src.x;
            const dy = dest.y - src.y;
            const distance = Math.hypot(dx, dy);
            const height = Math.min(Math.max(distance * 0.35, 20), 150);
            const cx = (src.x + dest.x) / 2 - (dy / (distance || 1)) * height;
            const cy = (src.y + dest.y) / 2 + (dx / (distance || 1)) * height - (distance ? 0 : height);
            const progress = Math.max(0, Math.min((now - pulse.started) / 2500, 1));
            const head = Math.min(progress / 0.7, 1);
            const fade = progress > 0.7 ? (progress - 0.7) / 0.3 : 0;
            const start = Math.max(0, head - 0.35);
            const point = t => ({
                x: (1 - t) * (1 - t) * src.x + 2 * (1 - t) * t * cx + t * t * dest.x,
                y: (1 - t) * (1 - t) * src.y + 2 * (1 - t) * t * cy + t * t * dest.y
            });
            const from = point(start);
            const to = point(head);
            context.beginPath();
            context.moveTo(from.x, from.y);
            context.quadraticCurveTo(
                from.x + ((1 - start) * (cx - src.x) + start * (dest.x - cx)) * (head - start),
                from.y + ((1 - start) * (cy - src.y) + start * (dest.y - cy)) * (head - start),
                to.x, to.y);
            context.strokeStyle = `rgba(0, 200, 83, ${fade > 0 ? 1 - fade : 0.8})`;
            context.lineWidth = 2;
            context.stroke();

            if (head < 1) {
                context.beginPath();
                context.arc(to.x, to.y, 8, 0, Math.PI * 2);
                context.fillStyle = "rgba(0, 230, 64, 0.25)";
                context.fill();
                context.beginPath();
                context.arc(to.x, to.y, 4, 0, Math.PI * 2);
                context.fillStyle = "rgba(0, 230, 64, 0.95)";
                context.fill();
            } else {
                context.beginPath();
                context.arc(dest.x, dest.y, 15 * fade, 0, Math.PI * 2);
                context.strokeStyle = `rgba(0, 200, 83, ${(1 - fade) * 0.8})`;
                context.stroke();
            }
        }
        context.beginPath();
        context.arc(dest.x, dest.y, 5, 0, Math.PI * 2);
        context.fillStyle = "rgba(0, 200, 83, 0.6)";
        context.fill();
        live.frame = requestAnimationFrame(animateRealtime);
    }

    return {
        init(containerId, accessToken, dotNetRef) {
            if (initialization) return initialization;
            if (!accessToken) return Promise.reject(new Error("Mapbox access token is missing."));
            if (!window.mapboxgl) return Promise.reject(new Error("Mapbox GL JS did not load."));
            const container = document.getElementById(containerId);
            if (!container) return Promise.reject(new Error("World View map container was not found."));

            const camera = readCameraState();
            const instance = new mapboxgl.Map({
                accessToken,
                container,
                style: "mapbox://styles/mapbox/dark-v11",
                center: camera ? [camera.lng, camera.lat] : [0, 20],
                zoom: camera ? camera.zoom : 2,
                minZoom: 2,
                maxZoom: 12,
                attributionControl: true,
                dragRotate: false,
                keyboard: false
            });
            map = instance;
            initialization = new Promise((resolve, reject) => {
                let settled = false;
                let reportedError = false;
                const reportError = message => {
                    dotNetRef.invokeMethodAsync("OnMapError", message)
                        .catch(error => console.error("Could not report Mapbox error:", error));
                };
                instance.on("style.load", () => {
                    if (!settled || map !== instance) return;
                    try {
                        addCountryLayer(instance);
                        applyCountryData(instance);
                    } catch (error) {
                        console.error("Could not restore the country heatmap:", error);
                        reportError("Could not restore the country heatmap after changing map style.");
                    }
                });
                instance.on("moveend", () => updateCameraUrl(instance));
                const timeoutId = setTimeout(() => {
                    if (settled) return;
                    settled = true;
                    if (map === instance) disposeMap();
                    reject(new Error("Mapbox did not finish loading within 30 seconds."));
                }, 30000);

                instance.once("load", () => {
                    if (settled) return;
                    try {
                        addCountryLayer(instance);
                        attachCountryHandlers(instance, container, dotNetRef);
                        mapResizeObserver = new ResizeObserver(() => {
                            if (map === instance && container.clientWidth && container.clientHeight) instance.resize();
                        });
                        mapResizeObserver.observe(container);
                        updateCameraUrl(instance);
                        settled = true;
                        clearTimeout(timeoutId);
                        resolve(true);
                    } catch (error) {
                        settled = true;
                        clearTimeout(timeoutId);
                        if (map === instance) disposeMap();
                        reject(error);
                    }
                });
                instance.on("error", () => {
                    if (!settled) {
                        settled = true;
                        clearTimeout(timeoutId);
                        if (map === instance) disposeMap();
                        reject(new Error("Could not load the Mapbox map. Check the token and network connection."));
                    } else if (map === instance && !reportedError) {
                        reportedError = true;
                        reportError("Mapbox could not load a map resource. Check the token and network connection.");
                    }
                });
            });
            return initialization;
        },

        setCountryData(data) {
            if (!map) throw new Error("Country heatmap is not available.");
            counts = Object.create(null);
            for (const row of data) {
                const code = (row.countryCode || "").trim().toUpperCase();
                const count = Number(row.connectionCount);
                if (/^[A-Z]{2}$/.test(code) && Number.isFinite(count) && count > 0)
                    counts[code] = (counts[code] || 0) + count;
            }
            applyCountryData(map);
            hideTooltip();
        },

        setStyle(dark) {
            if (!map) throw new Error("Mapbox map is not available.");
            hideTooltip();
            map.getCanvas().style.cursor = "";
            map.setStyle(`mapbox://styles/mapbox/${dark ? "dark" : "light"}-v11`);
        },

        startRealtime(serverCountryCode) {
            if (!map) throw new Error("Mapbox map is not available.");
            if (live) return;
            const code = String(serverCountryCode || "").trim().toUpperCase();
            const server = /^[A-Z]{2}$/.test(code) && countryCoordinates[code];
            if (!server) throw new Error("ServerLocation:CountryCode must be a supported two-letter country code.");

            const container = map.getContainer();
            const canvas = document.createElement("canvas");
            canvas.style.cssText = "position:absolute;inset:0;width:100%;height:100%;pointer-events:none;z-index:1;";
            const context = canvas.getContext("2d");
            if (!context) throw new Error("The browser could not create the live map canvas.");
            const resize = () => {
                const ratio = Math.min(window.devicePixelRatio || 1, 2);
                canvas.width = Math.round(container.clientWidth * ratio);
                canvas.height = Math.round(container.clientHeight * ratio);
                context.setTransform(ratio, 0, 0, ratio, 0, 0);
            };
            const observer = new ResizeObserver(resize);
            observer.observe(container);
            resize();
            container.appendChild(canvas);
            live = { canvas, context, observer, server, pulses: [], frame: null };
        },

        stopRealtime,

        addPulse(countryCode) {
            if (!live || !map) return;
            const code = String(countryCode || "").trim().toUpperCase();
            const coords = /^[A-Z]{2}$/.test(code) && countryCoordinates[code];
            if (!coords) return;
            if (live.pulses.length >= 64) live.pulses.shift();
            live.pulses.push({ coords, started: performance.now() });
            if (live.frame === null) live.frame = requestAnimationFrame(animateRealtime);
        },

        replaceDashboardUrl(path, worldViewActive) {
            const url = new URL(path, window.location.href);
            if (worldViewActive) {
                if (map) {
                    writeCameraState(url, map);
                } else {
                    const camera = readCameraState();
                    if (camera) {
                        url.searchParams.set("zoom", camera.zoom.toFixed(2));
                        url.searchParams.set("lat", camera.lat.toFixed(4));
                        url.searchParams.set("lng", camera.lng.toFixed(4));
                    }
                }
            }
            window.history.replaceState(window.history.state, "", url);
        },

        resize() {
            if (map) map.resize();
            hideTooltip();
        },

        dispose() {
            disposeMap();
        }
    };
})();
