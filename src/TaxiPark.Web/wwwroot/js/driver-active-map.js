(function () {
    'use strict';

    const mapElement = document.getElementById('driver-active-map');
    const data = window.driverActiveOrderMap;
    if (!mapElement || !data || typeof L === 'undefined') {
        return;
    }

    const map = L.map(mapElement, { zoomControl: false, zoomSnap: 0.1 }).setView(data.pickup, 14);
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

    const pickup = L.marker(data.pickup, { icon: pickupIcon, keyboard: false }).addTo(map);
    const dropoff = L.marker(data.dropoff, { icon: dropoffIcon, keyboard: false }).addTo(map);
    let routeLine = null;
    let driverMarker = null;
    let lastRouteAt = 0;
    let lastRoutePoint = null;

    function setDriverPosition(position) {
        if (!position || typeof position.latitude !== 'number' || typeof position.longitude !== 'number') {
            return;
        }

        const point = [position.latitude, position.longitude];
        if (!driverMarker) {
            driverMarker = L.marker(point, { icon: carIcon, keyboard: false, zIndexOffset: 500 })
                .bindTooltip('Вы', { direction: 'top', offset: [0, -16] })
                .addTo(map);
        } else {
            driverMarker.setLatLng(point);
        }
    }

    function setRoute(points) {
        if (routeLine) {
            map.removeLayer(routeLine);
            routeLine = null;
        }

        if (!Array.isArray(points) || points.length < 2) {
            return;
        }

        routeLine = L.polyline(points, { color: '#0d6efd', weight: 5, opacity: 0.76 }).addTo(map);
    }

    function showFallbackWarning(visible) {
        const warning = document.getElementById('route-warning');
        if (warning) {
            warning.classList.toggle('d-none', !visible);
        }
    }

    function fitVisible() {
        const sheet = document.querySelector('.map-sheet');
        const topbar = document.querySelector('.map-topbar');
        const size = map.getSize();
        const topInset = Math.max(60, (topbar ? topbar.getBoundingClientRect().bottom : 0) + 12);
        const sheetHeight = sheet ? sheet.getBoundingClientRect().height : 0;
        const visibleHeight = Math.max(80, size.y - topInset - sheetHeight - 10);
        const targetHeight = visibleHeight * 0.7;
        const targetWidth = size.x * 0.7;
        const points = [data.pickup, data.dropoff];
        if (driverMarker) {
            points.push(driverMarker.getLatLng());
        }
        if (routeLine) {
            routeLine.getLatLngs().forEach(function (latlng) {
                points.push(latlng);
            });
        }

        const paddingTopLeft = [(size.x - targetWidth) / 2, topInset + (visibleHeight - targetHeight) / 2];
        const paddingBottomRight = [(size.x - targetWidth) / 2, size.y - targetHeight - paddingTopLeft[1]];
        map.fitBounds(L.latLngBounds(points), {
            animate: true,
            paddingTopLeft: paddingTopLeft,
            paddingBottomRight: paddingBottomRight
        });
    }

    if (data.driver) {
        setDriverPosition(data.driver);
    }

    const knownRoute = (data.route || []).map(function (point) {
        return [point.latitude, point.longitude];
    });
    if (data.status !== 'DriverEnRoute' && data.status !== 'Accepted') {
        if (knownRoute.length >= 2) {
            setRoute(knownRoute);
            showFallbackWarning(Boolean(data.routeIsFallback));
        } else {
            setRoute([data.pickup, data.dropoff]);
            showFallbackWarning(true);
        }
    }

    fitVisible();

    async function fetchRouteToPickup(position) {
        if (data.status !== 'DriverEnRoute') {
            return;
        }

        const now = Date.now();
        if (now - lastRouteAt < 5000) {
            return;
        }

        if (lastRoutePoint) {
            const moved = map.distance(L.latLng(lastRoutePoint.latitude, lastRoutePoint.longitude), L.latLng(position.latitude, position.longitude));
            if (moved < 40) {
                return;
            }
        }

        lastRouteAt = now;
        lastRoutePoint = position;

        try {
            const response = await fetch(`/api/tracking/orders/${data.orderId}/route-to-pickup`, {
                method: 'POST',
                credentials: 'same-origin',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify({ latitude: position.latitude, longitude: position.longitude })
            });
            if (!response.ok) {
                return;
            }

            const route = await response.json();
            const points = (route.points || []).map(function (point) {
                return [point.latitude, point.longitude];
            });
            if (points.length >= 2) {
                setRoute(points);
                showFallbackWarning(Boolean(route.isFallback));
                fitVisible();
            }
        } catch (error) {
            // Keep the last known route and let geolocation errors surface separately.
        }
    }

    window.addEventListener('driver-position', function (event) {
        const position = event.detail;
        if (!position) {
            return;
        }

        setDriverPosition(position);
        fetchRouteToPickup(position);
    });

    if (typeof signalR !== 'undefined') {
        const connection = new signalR.HubConnectionBuilder()
            .withUrl('/hubs/tracking')
            .withAutomaticReconnect()
            .build();
        connection.on('OrderChanged', function (payload) {
            if (!payload || payload.orderId === data.orderId) {
                window.location.reload();
            }
        });
        connection.start()
            .then(function () {
                return connection.invoke('SubscribeToOrder', data.orderId);
            })
            .catch(function () { });
    }
})();
