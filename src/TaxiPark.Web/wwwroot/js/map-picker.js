(function () {
    'use strict';

    const mapElement = document.getElementById('order-map');
    const pickupLatitude = document.getElementById('PickupLatitude');
    const pickupLongitude = document.getElementById('PickupLongitude');
    const dropoffLatitude = document.getElementById('DropoffLatitude');
    const dropoffLongitude = document.getElementById('DropoffLongitude');

    if (!mapElement || !pickupLatitude || !pickupLongitude || !dropoffLatitude || !dropoffLongitude) {
        return;
    }

    const pickupButton = document.getElementById('pick-pickup');
    const dropoffButton = document.getElementById('pick-dropoff');

    let activeTarget = 'pickup';

    function numberOr(value, fallback) {
        const parsed = Number(value);
        return Number.isFinite(parsed) ? parsed : fallback;
    }

    const defaultLatitude = 52.0456;
    const defaultLongitude = 47.3794;

    const map = L.map(mapElement).setView([defaultLatitude, defaultLongitude], 13);

    L.tileLayer('https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png', {
        maxZoom: 19,
        attribution: '&copy; OpenStreetMap'
    }).addTo(map);

    const pickupMarker = L.circleMarker([defaultLatitude, defaultLongitude], {
        radius: 9,
        color: '#0d6efd',
        fillColor: '#0d6efd',
        fillOpacity: 0.85,
        weight: 2
    }).addTo(map).bindTooltip('Посадка');

    const dropoffMarker = L.circleMarker([defaultLatitude, defaultLongitude], {
        radius: 9,
        color: '#dc3545',
        fillColor: '#dc3545',
        fillOpacity: 0.85,
        weight: 2
    }).addTo(map).bindTooltip('Высадка');

    function setMarkerFromInputs(marker, latitudeInput, longitudeInput) {
        const latitude = numberOr(latitudeInput.value, defaultLatitude);
        const longitude = numberOr(longitudeInput.value, defaultLongitude);
        marker.setLatLng([latitude, longitude]);
    }

    function setActiveTarget(target) {
        activeTarget = target;
        pickupButton.classList.toggle('active', target === 'pickup');
        dropoffButton.classList.toggle('active', target === 'dropoff');
    }

    pickupButton.addEventListener('click', function () { setActiveTarget('pickup'); });
    dropoffButton.addEventListener('click', function () { setActiveTarget('dropoff'); });

    map.on('click', function (event) {
        if (activeTarget === 'pickup') {
            pickupLatitude.value = event.latlng.lat.toFixed(6);
            pickupLongitude.value = event.latlng.lng.toFixed(6);
            pickupMarker.setLatLng(event.latlng);
        } else {
            dropoffLatitude.value = event.latlng.lat.toFixed(6);
            dropoffLongitude.value = event.latlng.lng.toFixed(6);
            dropoffMarker.setLatLng(event.latlng);
        }
    });

    setMarkerFromInputs(pickupMarker, pickupLatitude, pickupLongitude);
    setMarkerFromInputs(dropoffMarker, dropoffLatitude, dropoffLongitude);

    const points = [pickupMarker.getLatLng(), dropoffMarker.getLatLng()];
    map.fitBounds(L.latLngBounds(points).pad(0.25));
})();
