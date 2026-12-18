(function () {
    'use strict';

    const mapElement = document.getElementById('test-map');
    if (!mapElement || typeof L === 'undefined') {
        return;
    }

    const map = L.map(mapElement).setView([52.0456, 47.3794], 13);

    L.tileLayer('https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png', {
        maxZoom: 19,
        attribution: '&copy; OpenStreetMap'
    }).addTo(map);

    const markers = new Map();

    function popupText(position) {
        const name = position.fullName || 'Водитель';
        const car = [position.carModel, position.plateNumber].filter(Boolean).join(' ');
        const time = position.recordedAtUtc ? new Date(position.recordedAtUtc).toLocaleTimeString('ru-RU') : '';
        return `<strong>${name}</strong><br>${car}<br>${time}`;
    }

    function upsertMarker(position) {
        if (!position || typeof position.latitude !== 'number' || typeof position.longitude !== 'number') {
            return;
        }

        const latLng = [position.latitude, position.longitude];
        const key = position.driverId;
        let marker = markers.get(key);

        if (marker) {
            marker.setLatLng(latLng);
            marker.setPopupContent(popupText(position));
        } else {
            marker = L.circleMarker(latLng, {
                radius: 9,
                color: '#0d6efd',
                fillColor: '#0d6efd',
                fillOpacity: 0.85,
                weight: 2
            }).addTo(map).bindPopup(popupText(position));
            markers.set(key, marker);
        }
    }

    const positions = window.testPanelPositions || [];
    positions.forEach(upsertMarker);

    if (positions.length > 0) {
        const bounds = L.latLngBounds(positions.map(item => [item.latitude, item.longitude]));
        map.fitBounds(bounds.pad(0.35));
    }

    if (typeof signalR === 'undefined') {
        return;
    }

    const connection = new signalR.HubConnectionBuilder()
        .withUrl('/hubs/tracking')
        .withAutomaticReconnect()
        .build();

    connection.on('DriverPositionUpdated', function (position) {
        upsertMarker(position);
    });

    connection.start().catch(function (error) {
        console.error('SignalR connection failed', error);
    });
})();
