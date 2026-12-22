(function () {
    'use strict';

    const mapElement = document.getElementById('customer-map');
    const data = window.customerMap;
    if (!mapElement || !data || typeof L === 'undefined') {
        return;
    }

    const map = L.map(mapElement).setView(data.pickup, 13);
    L.tileLayer('https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png', {
        maxZoom: 19,
        attribution: '&copy; OpenStreetMap'
    }).addTo(map);

    const routePoints = Array.isArray(data.route) && data.route.length > 1
        ? data.route.map(function (point) { return [point.latitude, point.longitude]; })
        : [];
    if (routePoints.length > 1) {
        L.polyline(routePoints, {
            color: '#6c757d',
            weight: 4,
            dashArray: data.routeIsFallback ? '7 7' : null
        }).addTo(map);
    } else {
        L.polyline([data.pickup, data.dropoff], {
            color: '#6c757d',
            weight: 4,
            dashArray: '7 7'
        }).addTo(map);
    }

    if (data.routeIsFallback) {
        const warning = document.getElementById('route-warning');
        if (warning) {
            warning.classList.remove('d-none');
        }
    }

    L.circleMarker(data.pickup, {
        radius: 8, color: '#0d6efd', fillColor: '#0d6efd', fillOpacity: 0.9, weight: 2
    }).addTo(map).bindPopup('Посадка');

    L.circleMarker(data.dropoff, {
        radius: 8, color: '#dc3545', fillColor: '#dc3545', fillOpacity: 0.9, weight: 2
    }).addTo(map).bindPopup('Высадка');

    let driverMarker = null;

    function popupText(position) {
        const name = position.fullName || 'Водитель';
        const car = [position.carModel, position.plateNumber].filter(Boolean).join(' ');
        return `<strong>${name}</strong><br>${car}`;
    }

    function upsert(position) {
        if (!position || typeof position.latitude !== 'number' || typeof position.longitude !== 'number') {
            return;
        }

        const latLng = [position.latitude, position.longitude];
        if (driverMarker) {
            driverMarker.setLatLng(latLng);
            driverMarker.setPopupContent(popupText(position));
        } else {
            driverMarker = L.circleMarker(latLng, {
                radius: 10, color: '#198754', fillColor: '#198754', fillOpacity: 0.9, weight: 2
            }).addTo(map).bindPopup(popupText(position));
        }

        map.panTo(latLng);
    }

    if (data.driver) {
        upsert(data.driver);
    }

    const boundsPoints = [data.pickup, data.dropoff];
    if (data.driver) {
        boundsPoints.push([data.driver.latitude, data.driver.longitude]);
    }
    map.fitBounds(L.latLngBounds(boundsPoints).pad(0.3));

    if (typeof signalR === 'undefined') {
        return;
    }

    const connection = new signalR.HubConnectionBuilder()
        .withUrl('/hubs/tracking')
        .withAutomaticReconnect()
        .build();

    connection.on('DriverPositionUpdated', function (position) {
        if (!data.assignedDriverId || position.driverId === data.assignedDriverId) {
            upsert(position);
        }
    });

    connection.on('OrderChanged', function (payload) {
        if (!payload || payload.orderId === data.orderId) {
            window.location.reload();
        }
    });

    connection.start()
        .then(function () {
            if (data.orderId) {
                return connection.invoke('SubscribeToOrder', data.orderId);
            }
        })
        .catch(function (error) {
            console.error('SignalR connection failed', error);
        });
})();
