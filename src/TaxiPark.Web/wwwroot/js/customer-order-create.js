(function () {
    'use strict';

    const form = document.getElementById('order-form');
    const mapElement = document.getElementById('order-map');
    if (!form || !mapElement || typeof L === 'undefined') {
        return;
    }

    const defaultCenter = [52.0456, 47.3794];
    const map = L.map(mapElement, { zoomControl: false, zoomSnap: 0.1 }).setView(defaultCenter, 14);
    L.tileLayer('https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png', {
        maxZoom: 19,
        attribution: '&copy; OpenStreetMap'
    }).addTo(map);
    L.control.zoom({ position: 'topright' }).addTo(map);

    const summaryPrice = document.getElementById('summary-price');
    const summaryTime = document.getElementById('summary-time');
    const summaryDistance = document.getElementById('summary-distance');
    const button = document.getElementById('create-order-btn');
    const boostSelect = document.getElementById('BoostAmount');
    const boostBlock = boostSelect ? boostSelect.closest('div') : null;
    const tariffStrip = document.getElementById('tariff-strip');
    const errorBox = document.getElementById('order-form-error');
    const routeWarning = document.getElementById('route-warning');
    const noDriversBanner = document.getElementById('no-drivers-banner');
    const noDriversBannerClose = document.getElementById('no-drivers-banner-close');

    const inputs = {
        pickup: document.getElementById('PickupAddress'),
        dropoff: document.getElementById('DropoffAddress')
    };
    const hidden = {
        pickup: { lat: document.getElementById('PickupLatitude'), lng: document.getElementById('PickupLongitude') },
        dropoff: { lat: document.getElementById('DropoffLatitude'), lng: document.getElementById('DropoffLongitude') }
    };
    const suggestionBoxes = {
        pickup: document.getElementById('pickup-suggestions'),
        dropoff: document.getElementById('dropoff-suggestions')
    };

    const state = {
        pickup: { lat: null, lng: null, address: inputs.pickup?.value || '' },
        dropoff: { lat: null, lng: null, address: inputs.dropoff?.value || '' }
    };

    let activeTarget = 'pickup';
    let previewSequence = 0;
    let previewTimer = null;
    let previewResult = null;
    let previewReady = false;
    let initialBoostInitialized = false;
    const searchTimers = { pickup: null, dropoff: null };
    const searchControllers = { pickup: null, dropoff: null };
    const markers = { pickup: null, dropoff: null };
    let routeLine = null;

    function readInitialPoint(target) {
        const lat = Number(hidden[target].lat?.value);
        const lng = Number(hidden[target].lng?.value);
        if (!Number.isFinite(lat) || !Number.isFinite(lng) || (lat === 0 && lng === 0)) {
            return;
        }

        state[target].lat = lat;
        state[target].lng = lng;
        state[target].address = inputs[target]?.value || '';
    }

    readInitialPoint('pickup');
    readInitialPoint('dropoff');

    function createPin(target) {
        const label = target === 'pickup' ? 'A' : 'B';
        return L.divIcon({
            className: '',
            html: `<div class="map-marker ${target === 'dropoff' ? 'map-marker--dropoff' : ''}"><span class="map-marker__inner">${label}</span></div>`,
            iconSize: [28, 28],
            iconAnchor: [14, 28]
        });
    }

    function upsertMarker(target) {
        const point = state[target];
        if (point.lat === null || point.lng === null) {
            if (markers[target]) {
                map.removeLayer(markers[target]);
                markers[target] = null;
            }
            return;
        }

        if (!markers[target]) {
            markers[target] = L.marker([point.lat, point.lng], { icon: createPin(target), keyboard: false }).addTo(map);
        } else {
            markers[target].setLatLng([point.lat, point.lng]);
        }
    }

    function setRouteWarning(visible) {
        if (routeWarning) {
            routeWarning.classList.toggle('d-none', !visible);
        }
    }

    function updateRoute() {
        setRouteWarning(false);
        const points = [];
        if (state.pickup.lat !== null && state.pickup.lng !== null) {
            points.push([state.pickup.lat, state.pickup.lng]);
        }
        if (state.dropoff.lat !== null && state.dropoff.lng !== null) {
            points.push([state.dropoff.lat, state.dropoff.lng]);
        }

        if (routeLine) {
            map.removeLayer(routeLine);
            routeLine = null;
        }

        if (points.length === 2) {
            routeLine = L.polyline(points, { color: '#0d6efd', weight: 5, opacity: 0.72 }).addTo(map);
            fitRoute(points);
        } else if (points.length === 1) {
            map.setView(points[0], 16, { animate: true });
        }
    }

    const sheetElement = document.getElementById('order-sheet');
    const sheetHandle = document.getElementById('sheet-drag-handle');
    const mapScreen = sheetElement ? sheetElement.closest('.map-screen') : null;
    let sheetState = 'normal';
    let lastRoutePoints = [];
    let isDraggingSheet = false;
    let suppressSheetClick = false;

    function fitRoute(points) {
        if (!sheetElement || points.length === 0) {
            return;
        }

        lastRoutePoints = points.map(function (point) { return [point[0], point[1]]; });

        const size = map.getSize();
        const topbar = document.querySelector('.map-topbar');
        const topInset = Math.max(60, (topbar ? topbar.getBoundingClientRect().bottom : 0) + 12);
        const sheetHeight = sheetElement.getBoundingClientRect().height;
        const visibleHeight = Math.max(80, size.y - topInset - sheetHeight - 10);
        const targetHeight = visibleHeight * 0.7;
        const targetWidth = size.x * 0.7;
        const topPadding = topInset + (visibleHeight - targetHeight) / 2;
        const bottomPadding = size.y - targetHeight - topPadding;
        const sidePadding = (size.x - targetWidth) / 2;

        map.fitBounds(L.latLngBounds(points), {
            animate: true,
            paddingTopLeft: [sidePadding, topPadding],
            paddingBottomRight: [sidePadding, bottomPadding]
        });
    }

    function getSheetBottomInset() {
        return parseFloat(window.getComputedStyle(sheetElement).paddingBottom) || 0;
    }

    function getSheetAnchors() {
        const viewportHeight = window.innerHeight;
        const bottomInset = getSheetBottomInset();
        return [
            { name: 'collapsed', height: 56 + bottomInset },
            { name: 'normal', height: viewportHeight * 0.3 },
            { name: 'expanded', height: viewportHeight }
        ];
    }

    const mapHandlers = [map.dragging, map.scrollWheelZoom, map.touchZoom, map.doubleClickZoom, map.boxZoom, map.keyboard];

    function setMapInteraction(enabled) {
        mapHandlers.forEach(function (handler) {
            if (!handler) {
                return;
            }
            if (enabled) {
                handler.enable();
            } else {
                handler.disable();
            }
        });
    }

    function updateSheetAria() {
        if (sheetHandle) {
            sheetHandle.setAttribute('aria-expanded', sheetState === 'expanded' ? 'true' : 'false');
        }
    }

    function setSheetState(state, refit) {
        const anchors = getSheetAnchors();
        const anchor = anchors.find(function (item) { return item.name === state; }) || anchors[1];
        sheetState = state;
        sheetElement.classList.toggle('is-collapsed', state === 'collapsed');
        sheetElement.classList.toggle('is-expanded', state === 'expanded');
        sheetElement.style.maxHeight = 'none';
        sheetElement.style.height = anchor.height + 'px';
        if (mapScreen) {
            mapScreen.style.setProperty('--create-sheet-height', anchor.height + 'px');
        }

        setMapInteraction(state !== 'expanded');
        updateSheetAria();
        if (refit && state !== 'expanded' && lastRoutePoints.length > 1) {
            fitRoute(lastRoutePoints);
        }
    }

    function nearestAnchor(height) {
        return getSheetAnchors().reduce(function (best, candidate) {
            return Math.abs(candidate.height - height) < Math.abs(best.height - height) ? candidate : best;
        });
    }

    function snapAfterDrag(height, velocity) {
        const anchors = getSheetAnchors();
        let target = nearestAnchor(height);
        if (Math.abs(velocity) >= 0.35) {
            const currentIndex = anchors.findIndex(function (item) { return item.name === target.name; });
            const direction = velocity > 0 ? 1 : -1;
            const nextIndex = Math.max(0, Math.min(anchors.length - 1, currentIndex + direction));
            target = anchors[nextIndex];
        }
        setSheetState(target.name, true);
    }

    function cycleSheetState() {
        const order = ['normal', 'expanded', 'collapsed'];
        const index = order.indexOf(sheetState);
        setSheetState(order[(index + 1) % order.length], true);
    }

    if (sheetHandle) {
        sheetHandle.addEventListener('click', function (event) {
            event.preventDefault();
            if (suppressSheetClick) {
                suppressSheetClick = false;
                return;
            }
            cycleSheetState();
        });

        let dragStartY = 0;
        let dragStartHeight = 0;
        let dragStartTime = 0;
        let lastY = 0;
        let lastTime = 0;
        let dragMoved = false;
        let activePointer = null;

        sheetHandle.addEventListener('pointerdown', function (event) {
            if (event.pointerType === 'mouse' && event.button !== 0) {
                return;
            }

            activePointer = event.pointerId;
            dragStartY = event.clientY;
            lastY = event.clientY;
            dragStartHeight = sheetElement.getBoundingClientRect().height;
            dragStartTime = performance.now();
            lastTime = dragStartTime;
            dragMoved = false;
            try {
                sheetHandle.setPointerCapture(event.pointerId);
            } catch (error) {
                // Pointer capture is optional; the gesture still works without it.
            }
        });

        sheetHandle.addEventListener('pointermove', function (event) {
            if (activePointer !== event.pointerId) {
                return;
            }

            const delta = dragStartY - event.clientY;
            if (Math.abs(delta) > 5) {
                dragMoved = true;
            }
            lastY = event.clientY;
            lastTime = performance.now();
            if (!dragMoved) {
                return;
            }

            event.preventDefault();
            isDraggingSheet = true;
            setMapInteraction(false);
            const anchors = getSheetAnchors();
            const minHeight = anchors[0].height;
            const maxHeight = anchors[2].height;
            const height = Math.max(minHeight, Math.min(maxHeight, dragStartHeight + delta));
            sheetElement.style.height = height + 'px';
            sheetElement.style.maxHeight = 'none';
            sheetElement.classList.toggle('is-collapsed', height <= minHeight + 2);
            sheetElement.classList.toggle('is-expanded', height >= maxHeight - 64);
            if (mapScreen) {
                mapScreen.style.setProperty('--create-sheet-height', height + 'px');
            }
        });

        function finishDrag(event) {
            if (activePointer !== event.pointerId) {
                return;
            }

            const height = sheetElement.getBoundingClientRect().height;
            const elapsed = Math.max(1, lastTime - dragStartTime);
            const velocity = (dragStartY - lastY) / elapsed;
            activePointer = null;
            try {
                sheetHandle.releasePointerCapture(event.pointerId);
            } catch (error) {
                // Ignore release failures.
            }

            if (!dragMoved) {
                isDraggingSheet = false;
                return;
            }

            suppressSheetClick = true;
            window.setTimeout(function () { suppressSheetClick = false; }, 350);
            isDraggingSheet = false;
            snapAfterDrag(height, velocity);
        }

        sheetHandle.addEventListener('pointerup', finishDrag);
        sheetHandle.addEventListener('pointercancel', finishDrag);
    }

    window.addEventListener('resize', function () {
        if (!sheetElement || isDraggingSheet) {
            return;
        }
        setSheetState(sheetState, sheetState !== 'expanded');
    });

    function setTarget(target) {
        if (target !== 'pickup' && target !== 'dropoff') {
            return;
        }

        activeTarget = target;
        document.querySelectorAll('[data-address-field]').forEach(function (field) {
            field.classList.toggle('is-target', field.dataset.addressField === target);
        });
    }

    function setError(message) {
        if (!errorBox) {
            return;
        }

        if (!message) {
            errorBox.textContent = '';
            errorBox.classList.add('d-none');
            return;
        }

        errorBox.textContent = message;
        errorBox.classList.remove('d-none');
    }

    function setSummary(text) {
        [summaryPrice, summaryTime, summaryDistance].forEach(function (element) {
            if (element) {
                element.textContent = text;
            }
        });
    }

    function formatMoney(value) {
        return new Intl.NumberFormat('ru-RU', { maximumFractionDigits: 2 }).format(Number(value)) + ' ₽';
    }

    function formatDistance(meters) {
        if (Number(meters) >= 1000) {
            return new Intl.NumberFormat('ru-RU', { maximumFractionDigits: 1 }).format(Number(meters) / 1000) + ' км';
        }

        return Math.round(Number(meters)) + ' м';
    }

    function formatMinutes(minutes) {
        return Math.max(1, Math.round(Number(minutes))) + ' мин';
    }

    function isPointReady(target) {
        return state[target].lat !== null && state[target].lng !== null;
    }

    function getSelectedTariffId() {
        const checked = form.querySelector('input[name="TariffId"]:checked');
        return checked ? checked.value : null;
    }

    function updateButton() {
        const addressesReady = (inputs.pickup?.value || '').trim().length > 0 &&
            (inputs.dropoff?.value || '').trim().length > 0;
        const ready = previewReady && addressesReady && previewResult && previewResult.insideCity && !previewResult.error;
        if (button) {
            button.disabled = !ready;
            button.classList.toggle('is-ready', ready);
        }
    }

    function updateBoostOptions(max, step, currentValue) {
        if (!boostSelect) {
            return;
        }

        const maxValue = Math.max(0, Number(max) || 0);
        const stepValue = Math.max(1, Number(step) || 50);
        const previous = boostSelect.dataset.userChanged === 'true'
            ? Number(boostSelect.value) || 0
            : (initialBoostInitialized ? Number(boostSelect.value) || 0 : Number(boostSelect.dataset.initialBoost) || 0);
        const options = [];
        const first = document.createElement('option');
        first.value = '0';
        first.textContent = 'Без надбавки';
        options.push(first);

        for (let value = stepValue; value <= maxValue + 0.001; value += stepValue) {
            const option = document.createElement('option');
            option.value = String(value);
            option.textContent = `+${new Intl.NumberFormat('ru-RU', { maximumFractionDigits: 0 }).format(value)} ₽`;
            options.push(option);
        }

        boostSelect.replaceChildren(...options);
        let chosen = previous;
        if (!Number.isFinite(chosen) || chosen < 0 || chosen > maxValue || chosen % stepValue !== 0) {
            chosen = 0;
        }
        boostSelect.value = String(chosen);
        initialBoostInitialized = true;
    }

    function applyPreview(result) {
        previewResult = result;
        previewReady = true;
        setError('');
        setSummary('');

        if (summaryPrice) {
            summaryPrice.textContent = formatMoney(result.totalPrice);
        }
        if (summaryTime) {
            summaryTime.textContent = formatMinutes(result.etaMinutes);
        }
        if (summaryDistance) {
            summaryDistance.textContent = formatDistance(result.distanceMeters);
        }

        if (tariffStrip && Array.isArray(result.tariffs)) {
            const priceByTariff = new Map();
            result.tariffs.forEach(function (tariff) {
                priceByTariff.set(tariff.id, tariff.price);
                const priceElement = tariffStrip.querySelector(`[data-tariff-price="${tariff.id}"]`);
                if (priceElement) {
                    priceElement.textContent = formatMoney(tariff.price);
                }
            });

            const cards = Array.from(tariffStrip.querySelectorAll('.tariff-card'));
            cards.sort(function (left, right) {
                const leftId = left.querySelector('input')?.value;
                const rightId = right.querySelector('input')?.value;
                return (priceByTariff.get(leftId) ?? Number.MAX_SAFE_INTEGER) -
                    (priceByTariff.get(rightId) ?? Number.MAX_SAFE_INTEGER);
            });
            cards.forEach(function (card) { tariffStrip.appendChild(card); });

            if (!getSelectedTariffId() && result.selectedTariffId) {
                const target = tariffStrip.querySelector(`input[value="${result.selectedTariffId}"]`);
                if (target) {
                    target.checked = true;
                }
            }
        }

        if (Array.isArray(result.routeGeometry) && result.routeGeometry.length > 1) {
            if (routeLine) {
                map.removeLayer(routeLine);
                routeLine = null;
            }
            const routePoints = result.routeGeometry.map(function (point) {
                return [point.latitude, point.longitude];
            });
            routeLine = L.polyline(routePoints, {
                color: '#0d6efd',
                weight: 5,
                opacity: 0.76,
                dashArray: result.routeIsFallback ? '7 7' : null
            }).addTo(map);
            setRouteWarning(Boolean(result.routeIsFallback));
            fitRoute(routePoints);
        }

        updateBoostOptions(result.boostMax, result.boostStep);
        updateButton();
    }

    function resetPreview() {
        previewSequence++;
        previewReady = false;
        previewResult = null;
        updateButton();
    }

    function setLoadingIfPossible() {
        if (isPointReady('pickup') && isPointReady('dropoff')) {
            setSummary('...');
        } else {
            setSummary('???');
        }
    }

    function requestPreview() {
        window.clearTimeout(previewTimer);
        previewTimer = window.setTimeout(performPreview, 220);
    }

    async function performPreview() {
        if (!isPointReady('pickup') || !isPointReady('dropoff')) {
            resetPreview();
            setSummary('???');
            return;
        }

        if (!boostSelect) {
            return;
        }

        const sequence = ++previewSequence;
        previewReady = false;
        setLoadingIfPossible();
        updateButton();
        setError('');

        const body = {
            pickupLatitude: state.pickup.lat,
            pickupLongitude: state.pickup.lng,
            dropoffLatitude: state.dropoff.lat,
            dropoffLongitude: state.dropoff.lng,
            tariffId: getSelectedTariffId(),
            boostAmount: Number(boostSelect.value) || 0
        };

        try {
            const response = await fetch('/api/customer/orders/preview', {
                method: 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify(body)
            });
            const result = await response.json();
            if (sequence !== previewSequence) {
                return;
            }

            if (!response.ok || !result || result.error || !result.insideCity) {
                previewReady = false;
                previewResult = null;
                setSummary('???');
                setError((result && result.error) || 'Не удалось рассчитать маршрут.');
                updateButton();
                return;
            }

            applyPreview(result);
        } catch (error) {
            if (sequence !== previewSequence) {
                return;
            }

            previewReady = false;
            previewResult = null;
            setSummary('???');
            setError('Сервис расчёта временно недоступен. Попробуйте ещё раз.');
            updateButton();
        }
    }

    function setPoint(target, latitude, longitude) {
        state[target].lat = latitude;
        state[target].lng = longitude;
        hidden[target].lat.value = String(latitude);
        hidden[target].lng.value = String(longitude);
        upsertMarker(target);
        updateRoute();
    }

    function clearPoint(target) {
        state[target].lat = null;
        state[target].lng = null;
        hidden[target].lat.value = '';
        hidden[target].lng.value = '';
        upsertMarker(target);
        updateRoute();
    }

    function hideSuggestions(target) {
        const box = suggestionBoxes[target];
        if (box) {
            box.replaceChildren();
            inputs[target]?.setAttribute('aria-expanded', 'false');
        }
    }

    function renderSuggestions(target, suggestions) {
        const box = suggestionBoxes[target];
        if (!box) {
            return;
        }

        box.replaceChildren();
        inputs[target]?.setAttribute('aria-expanded', 'true');
        suggestions.forEach(function (suggestion) {
            const buttonElement = document.createElement('button');
            buttonElement.type = 'button';
            buttonElement.className = 'address-suggestion';
            buttonElement.textContent = suggestion.displayName;
            buttonElement.addEventListener('click', function () {
                inputs[target].value = suggestion.displayName;
                state[target].address = suggestion.displayName;
                setPoint(target, suggestion.latitude, suggestion.longitude);
                hideSuggestions(target);
                setTarget(target);
                requestPreview();
            });
            box.appendChild(buttonElement);
        });

        if (suggestions.length === 0) {
            const empty = document.createElement('div');
            empty.className = 'address-suggestion';
            empty.textContent = 'Ничего не найдено в пределах Вольска';
            box.appendChild(empty);
        }
    }

    async function searchAddress(target, query) {
        if (searchControllers[target]) {
            searchControllers[target].abort();
        }

        const controller = new AbortController();
        searchControllers[target] = controller;
        try {
            const response = await fetch('/api/customer/geocode?query=' + encodeURIComponent(query), {
                signal: controller.signal
            });
            if (!response.ok) {
                return;
            }

            const suggestions = await response.json();
            if (!controller.signal.aborted) {
                renderSuggestions(target, suggestions);
            }
        } catch (error) {
            if (error && error.name !== 'AbortError') {
                console.error('Geocoding failed', error);
            }
        }
    }

    function requestSearch(target, query) {
        window.clearTimeout(searchTimers[target]);
        if (!query || query.trim().length < 3) {
            hideSuggestions(target);
            return;
        }

        searchTimers[target] = window.setTimeout(function () {
            searchAddress(target, query.trim());
        }, 400);
    }

    function onAddressInput(target) {
        const input = inputs[target];
        if (!input) {
            return;
        }

        input.addEventListener('focus', function () {
            setTarget(target);
        });

        input.addEventListener('input', function () {
            state[target].address = input.value;
            if (state[target].lat !== null || state[target].lng !== null) {
                clearPoint(target);
            }
            resetPreview();
            setSummary('???');
            requestSearch(target, input.value);
            updateButton();
        });
    }

    onAddressInput('pickup');
    onAddressInput('dropoff');

    map.on('click', async function (event) {
        if (sheetState !== 'normal' || isDraggingSheet) {
            return;
        }

        const target = activeTarget;
        const input = inputs[target];
        if (!input) {
            return;
        }

        setTarget(target);
        hideSuggestions('pickup');
        hideSuggestions('dropoff');
        setPoint(target, event.latlng.lat, event.latlng.lng);
        input.value = 'Определяем адрес…';
        resetPreview();
        requestPreview();

        try {
            const response = await fetch(`/api/customer/reverse?latitude=${encodeURIComponent(event.latlng.lat)}&longitude=${encodeURIComponent(event.latlng.lng)}`);
            const data = await response.json();
            if (data && data.address) {
                input.value = data.address;
                state[target].address = data.address;
            } else {
                input.value = '';
                state[target].address = '';
                setError('Не удалось определить адрес. Попробуйте выбрать точку ещё раз.');
            }
        } catch (error) {
            input.value = '';
            state[target].address = '';
            setError('Не удалось определить адрес. Попробуйте выбрать точку ещё раз.');
        }

        updateButton();
    });

    form.addEventListener('change', function (event) {
        if (event.target && event.target.name === 'TariffId') {
            resetPreview();
            requestPreview();
        }
    });

    if (boostSelect) {
        boostSelect.addEventListener('change', function () {
            boostSelect.dataset.userChanged = 'true';
            resetPreview();
            requestPreview();
        });
    }

    if (button) {
        button.disabled = true;
    }

    if (initialBoostInitialized === false) {
        setSummary('???');
    }

    document.querySelectorAll('[data-address-field]').forEach(function (field) {
        field.addEventListener('click', function () {
            setTarget(field.dataset.addressField);
        });
    });

    if (state.pickup.lat !== null) {
        upsertMarker('pickup');
    }
    if (state.dropoff.lat !== null) {
        upsertMarker('dropoff');
    }
    updateRoute();
    if (sheetElement) {
        setSheetState('normal', false);
    }

    if (isPointReady('pickup') && isPointReady('dropoff')) {
        requestPreview();
    } else {
        setSummary('???');
        updateButton();
    }

    form.addEventListener('submit', function (event) {
        const submitter = event.submitter;
        const waitingSubmit = submitter && submitter.name === 'WaitForDrivers' && submitter.value === 'true';
        if (!previewReady && !waitingSubmit) {
            event.preventDefault();
            return;
        }

        if (submitter) {
            submitter.disabled = true;
            if (submitter.id === 'create-order-btn') {
                submitter.textContent = 'Создаём…';
            }
        }
    });

    const warning = document.getElementById('no-drivers-warning');
    const warningCancel = document.getElementById('no-drivers-cancel');
    if (warning && warningCancel) {
        warningCancel.addEventListener('click', function () {
            warning.remove();
        });
    }

    if (noDriversBanner) {
        if (sessionStorage.getItem('noDriversBannerDismissed') === '1') {
            noDriversBanner.remove();
        }

        if (noDriversBannerClose) {
            noDriversBannerClose.addEventListener('click', function () {
                sessionStorage.setItem('noDriversBannerDismissed', '1');
                noDriversBanner.remove();
            });
        }
    }
})();
