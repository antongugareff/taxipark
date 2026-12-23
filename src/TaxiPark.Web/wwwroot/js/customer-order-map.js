(function () {
    'use strict';

    const mapElement = document.getElementById('customer-order-map');
    const data = window.customerOrderMap;
    if (!mapElement || typeof L === 'undefined' || !data) {
        return;
    }

    const defaultCenter = [52.0456, 47.3794];
    const map = L.map(mapElement, { zoomControl: false, zoomSnap: 0.1 }).setView(defaultCenter, 14);
    L.tileLayer('https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png', {
        maxZoom: 19,
        attribution: '&copy; OpenStreetMap'
    }).addTo(map);

    const pickupIcon = L.divIcon({
        className: '',
        html: '<div class="map-marker"><span class="map-marker__inner">A</span></div>',
        iconSize: [28, 28],
        iconAnchor: [14, 28]
    });
    const dropoffIcon = L.divIcon({
        className: '',
        html: '<div class="map-marker map-marker--dropoff"><span class="map-marker__inner">B</span></div>',
        iconSize: [28, 28],
        iconAnchor: [14, 28]
    });
    const carIcon = L.divIcon({
        className: '',
        html: '<div class="car-marker" aria-hidden="true"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7"><path d="M4 15.5h16l-1.2-5.2a2 2 0 0 0-2-1.55H7.2a2 2 0 0 0-2 1.55L4 15.5Z"></path><path d="M5 15.5v2.2m14-2.2v2.2M7.2 15.5v-2.2m9.6 2.2v-2.2"></path><circle cx="7.5" cy="15.5" r="1.2"></circle><circle cx="16.5" cy="15.5" r="1.2"></circle></svg></div>',
        iconSize: [38, 38],
        iconAnchor: [19, 19]
    });

    const bounds = [];
    if (Array.isArray(data.pickup) && data.pickup.length === 2) {
        L.marker(data.pickup, { icon: pickupIcon, keyboard: false }).addTo(map);
        bounds.push(data.pickup);
    }
    if (Array.isArray(data.dropoff) && data.dropoff.length === 2) {
        L.marker(data.dropoff, { icon: dropoffIcon, keyboard: false }).addTo(map);
        bounds.push(data.dropoff);
    }
    const routePoints = Array.isArray(data.route) && data.route.length > 1
        ? data.route.map(function (point) { return [point.latitude, point.longitude]; })
        : [];
    if (routePoints.length > 1) {
        routePoints.forEach(function (point) { bounds.push(point); });
        L.polyline(routePoints, {
            color: '#0d6efd',
            weight: 5,
            opacity: 0.72,
            dashArray: data.routeIsFallback ? '7 7' : null
        }).addTo(map);
    } else if (bounds.length === 2) {
        L.polyline([data.pickup, data.dropoff], {
            color: '#0d6efd',
            weight: 5,
            opacity: 0.72,
            dashArray: '7 7'
        }).addTo(map);
    }

    if (data.routeIsFallback) {
        const warning = document.getElementById('route-warning');
        if (warning) {
            warning.classList.remove('d-none');
        }
    }

    let driverMarker = null;
    function upsertDriver(position) {
        if (!position || typeof position.latitude !== 'number' || typeof position.longitude !== 'number') {
            return;
        }

        const point = [position.latitude, position.longitude];
        if (!driverMarker) {
            driverMarker = L.marker(point, { icon: carIcon, keyboard: false, zIndexOffset: 500 })
                .bindTooltip(`${position.fullName ?? 'Водитель'} · ${position.carModel ?? ''} ${position.plateNumber ?? ''}`, { direction: 'top', offset: [0, -16] })
                .addTo(map);
        } else {
            driverMarker.setLatLng(point);
            driverMarker.setTooltipContent(`${position.fullName ?? 'Водитель'} · ${position.carModel ?? ''} ${position.plateNumber ?? ''}`);
        }

        bounds.push(point);
    }

    function removeDriverMarker() {
        if (driverMarker) {
            map.removeLayer(driverMarker);
            driverMarker = null;
        }
    }

    if (data.driver) {
        upsertDriver(data.driver);
    }

    if (bounds.length > 0) {
        const sheet = document.querySelector('.map-sheet');
        const size = map.getSize();
        const topbar = document.querySelector('.map-topbar');
        const topInset = Math.max(60, (topbar ? topbar.getBoundingClientRect().bottom : 0) + 12);
        const sheetHeight = sheet ? sheet.getBoundingClientRect().height : 0;
        const visibleHeight = Math.max(80, size.y - topInset - sheetHeight - 10);
        const targetHeight = visibleHeight * 0.7;
        const targetWidth = size.x * 0.7;
        const topPadding = topInset + (visibleHeight - targetHeight) / 2;
        const bottomPadding = size.y - targetHeight - topPadding;
        const sidePadding = (size.x - targetWidth) / 2;

        map.fitBounds(L.latLngBounds(bounds), {
            animate: true,
            paddingTopLeft: [sidePadding, topPadding],
            paddingBottomRight: [sidePadding, bottomPadding]
        });
    }

    if (!data.live || !data.orderId || typeof signalR === 'undefined') {
        return;
    }

    const toast = document.getElementById('status-toast');
    const toastText = document.getElementById('status-toast-text');
    const toastClose = document.getElementById('status-toast-close');
    let queue = [];
    let showing = false;
    let toastTimer = null;
    let refreshInFlight = false;
    let refreshAgain = false;

    function hideToast() {
        if (!toast) {
            return;
        }

        toast.classList.remove('is-visible');
        showing = false;
        if (toastTimer) {
            window.clearTimeout(toastTimer);
            toastTimer = null;
        }

        if (queue.length > 0) {
            processQueue();
        }
    }

    function processQueue() {
        if (showing || queue.length === 0 || !toast || !toastText) {
            return;
        }

        showing = true;
        const item = queue.shift();
        toastText.textContent = item.message;
        toast.classList.add('is-visible');
        toastTimer = window.setTimeout(hideToast, 5000);
    }

    function enqueue(message) {
        if (!message) {
            return;
        }

        queue.push({ message: message });
        processQueue();
    }

    if (toastClose) {
        toastClose.addEventListener('click', hideToast);
    }

    async function refreshActiveSheet() {
        if (refreshInFlight) {
            refreshAgain = true;
            return;
        }

        refreshInFlight = true;
        try {
            const response = await fetch('/Customer/ActiveSheet', {
                method: 'GET',
                credentials: 'same-origin',
                headers: { 'X-Requested-With': 'XMLHttpRequest' },
                cache: 'no-store'
            });

            if (response.status === 204) {
                window.location.reload();
                return;
            }

            if (!response.ok) {
                return;
            }

            const html = await response.text();
            const documentFragment = new DOMParser().parseFromString(html, 'text/html');
            const freshSheet = documentFragment.getElementById('active-order-sheet');
            const currentSheet = document.getElementById('active-order-sheet');
            if (freshSheet && currentSheet) {
                currentSheet.replaceWith(document.importNode(freshSheet, true));
                if (window.customerApp && window.customerApp.initTimers) {
                    window.customerApp.initTimers(document.getElementById('active-order-sheet') || document);
                }
            }
        } catch (error) {
            console.error('Failed to refresh active order', error);
        } finally {
            refreshInFlight = false;
            if (refreshAgain) {
                refreshAgain = false;
                refreshActiveSheet();
            }
        }
    }

    const connection = new signalR.HubConnectionBuilder()
        .withUrl('/hubs/tracking')
        .withAutomaticReconnect()
        .build();

    connection.on('DriverPositionUpdated', function (position) {
        if (!data.assignedDriverId || position.driverId === data.assignedDriverId) {
            upsertDriver(position);
        }
    });

    connection.on('OrderStatusEvent', function (payload) {
        if (!payload || payload.orderId === data.orderId) {
            enqueue(payload?.message);
            refreshActiveSheet();
        }
    });

    connection.on('OrderChanged', function (payload) {
        if (payload && payload.orderId && payload.orderId !== data.orderId) {
            return;
        }

        if (payload && Object.prototype.hasOwnProperty.call(payload, 'assignedDriverId')) {
            data.assignedDriverId = payload.assignedDriverId;
            if (!payload.assignedDriverId) {
                removeDriverMarker();
            }
        }

        if (payload && payload.statusEvent) {
            enqueue(payload.statusEvent);
        }

        if (payload && (payload.status === 'Completed' || payload.status === 'Cancelled')) {
            window.location.reload();
            return;
        }

        refreshActiveSheet();
    });

    connection.start()
        .then(function () {
            return connection.invoke('SubscribeToOrder', data.orderId);
        })
        .catch(function (error) {
            console.error('SignalR connection failed', error);
        });
})();
