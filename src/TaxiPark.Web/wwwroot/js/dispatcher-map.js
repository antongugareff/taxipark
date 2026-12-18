(function () {
    'use strict';

    const mapElement = document.getElementById('dispatcher-map');
    const data = window.dispatcherMap;
    if (!mapElement || !data || typeof L === 'undefined') {
        return;
    }

    const map = L.map(mapElement).setView(data.pickup, 13);
    L.tileLayer('https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png', {
        maxZoom: 19,
        attribution: '&copy; OpenStreetMap'
    }).addTo(map);

    L.polyline([data.pickup, data.dropoff], {
        color: '#6c757d',
        weight: 4,
        dashArray: '7 7'
    }).addTo(map);

    L.circleMarker(data.pickup, {
        radius: 8, color: '#0d6efd', fillColor: '#0d6efd', fillOpacity: 0.9, weight: 2
    }).addTo(map).bindPopup('Посадка');

    L.circleMarker(data.dropoff, {
        radius: 8, color: '#dc3545', fillColor: '#dc3545', fillOpacity: 0.9, weight: 2
    }).addTo(map).bindPopup('Высадка');

    const markers = new Map();

    function popupText(driver) {
        const name = driver.fullName || 'Водитель';
        const car = [driver.carModel, driver.plateNumber].filter(Boolean).join(' ');
        return `<strong>${name}</strong><br>${car}`;
    }

    function upsert(driver) {
        if (!driver || typeof driver.latitude !== 'number' || typeof driver.longitude !== 'number') {
            return;
        }

        const latLng = [driver.latitude, driver.longitude];
        let marker = markers.get(driver.driverId);
        if (marker) {
            marker.setLatLng(latLng);
            marker.setPopupContent(popupText(driver));
        } else {
            marker = L.circleMarker(latLng, {
                radius: 10, color: '#198754', fillColor: '#198754', fillOpacity: 0.85, weight: 2
            }).addTo(map).bindPopup(popupText(driver));
            markers.set(driver.driverId, marker);
        }
    }

    (data.drivers || []).forEach(upsert);

    const boundsPoints = [data.pickup, data.dropoff];
    (data.drivers || []).forEach(function (driver) {
        if (typeof driver.latitude === 'number' && typeof driver.longitude === 'number') {
            boundsPoints.push([driver.latitude, driver.longitude]);
        }
    });
    map.fitBounds(L.latLngBounds(boundsPoints).pad(0.3));

    if (typeof signalR === 'undefined') {
        return;
    }

    const connection = new signalR.HubConnectionBuilder()
        .withUrl('/hubs/tracking')
        .withAutomaticReconnect()
        .build();

    connection.on('DriverPositionUpdated', upsert);
    connection.start().catch(function (error) {
        console.error('SignalR connection failed', error);
    });
})();
