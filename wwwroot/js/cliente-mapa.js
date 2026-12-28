window.eForVetsMapa = (function () {
    const mapas = {};

    function crearIconoPin() {
        return L.divIcon({
            className: 'efv-map-pin-wrap',
            html: '<div style="width:28px;height:28px;display:flex;align-items:center;justify-content:center;filter:drop-shadow(0 2px 4px rgba(0,0,0,.35));">' +
                '<svg viewBox="0 0 24 24" width="28" height="28" fill="#dc2626" xmlns="http://www.w3.org/2000/svg">' +
                '<path d="M12 2C8.13 2 5 5.13 5 9c0 5.25 7 13 7 13s7-7.75 7-13c0-3.87-3.13-7-7-7zm0 9.5A2.5 2.5 0 1 1 12 6.5a2.5 2.5 0 0 1 0 5z"/>' +
                '<circle cx="12" cy="9" r="2.1" fill="#ffffff"/>' +
                '</svg></div>',
            iconSize: [28, 28],
            iconAnchor: [14, 27]
        });
    }

    function dispose(elementId) {
        const entry = mapas[elementId];
        if (entry) {
            try {
                entry.map.remove();
            } catch (_) { }
            delete mapas[elementId];
        }
    }

    function init(elementId, lat, lng, zoom, editable, dotNetRef) {
        dispose(elementId);
        const el = document.getElementById(elementId);
        if (!el || typeof L === 'undefined') return false;

        const map = L.map(el, {
            center: [lat, lng],
            zoom: zoom || 15,
            zoomControl: true
        });

        L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png', {
            maxZoom: 19,
            attribution: '&copy; OpenStreetMap'
        }).addTo(map);

        const icon = crearIconoPin();
        let marker = L.marker([lat, lng], {
            icon: icon,
            draggable: !!editable
        }).addTo(map);

        function notificar(newLat, newLng) {
            if (dotNetRef && typeof dotNetRef.invokeMethodAsync === 'function') {
                dotNetRef.invokeMethodAsync('OnMapaPuntoSeleccionado', Number(newLat.toFixed(7)), Number(newLng.toFixed(7)));
            }
        }

        if (editable) {
            marker.on('dragend', function () {
                const pos = marker.getLatLng();
                notificar(pos.lat, pos.lng);
            });

            map.on('click', function (e) {
                marker.setLatLng(e.latlng);
                notificar(e.latlng.lat, e.latlng.lng);
            });
        }

        mapas[elementId] = { map: map, marker: marker, editable: !!editable, dotNetRef: dotNetRef };

        setTimeout(function () {
            if (mapas[elementId]) {
                try { mapas[elementId].map.invalidateSize(); } catch (_) { }
            }
        }, 120);
        setTimeout(function () {
            if (mapas[elementId]) {
                try { mapas[elementId].map.invalidateSize(); } catch (_) { }
            }
        }, 380);

        return true;
    }

    function setMarker(elementId, lat, lng, zoom) {
        const entry = mapas[elementId];
        if (!entry) return;
        entry.marker.setLatLng([lat, lng]);
        entry.map.setView([lat, lng], zoom || Math.max(entry.map.getZoom(), 16), { animate: true });
        setTimeout(function () {
            try { entry.map.invalidateSize(); } catch (_) { }
        }, 100);
    }

    function invalidate(elementId) {
        const entry = mapas[elementId];
        if (entry) {
            try { entry.map.invalidateSize(); } catch (_) { }
        }
    }

    let lockCount = 0;
    let savedScrollState = null;

    function lockBodyScroll() {
        lockCount++;
        if (lockCount > 1) return;
        const targets = [document.documentElement, document.body];
        document.querySelectorAll('.patient-modal-body, .summary-expediente-body, .content, main').forEach(function (el) {
            targets.push(el);
        });
        savedScrollState = targets.map(function (el) {
            return { el: el, overflow: el.style.overflow, overscroll: el.style.overscrollBehavior };
        });
        targets.forEach(function (el) {
            el.style.overflow = 'hidden';
            el.style.overscrollBehavior = 'contain';
        });
    }

    function unlockBodyScroll() {
        if (lockCount <= 0) return;
        lockCount--;
        if (lockCount > 0 || !savedScrollState) return;
        savedScrollState.forEach(function (item) {
            item.el.style.overflow = item.overflow;
            item.el.style.overscrollBehavior = item.overscroll;
        });
        savedScrollState = null;
    }

    return {
        init: init,
        setMarker: setMarker,
        invalidate: invalidate,
        dispose: dispose,
        lockBodyScroll: lockBodyScroll,
        unlockBodyScroll: unlockBodyScroll
    };
})();
