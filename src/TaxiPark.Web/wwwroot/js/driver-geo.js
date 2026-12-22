(function () {
    'use strict';

    const config = window.driverGeoConfig || {};
    const overlay = document.getElementById('driver-geo-warning');
    const message = document.getElementById('driver-geo-message');
    const title = document.getElementById('driver-geo-title');
    const retry = document.getElementById('driver-geo-retry');
    const close = document.getElementById('driver-geo-close');
    const offlineForm = document.getElementById('driver-go-offline-form');
    let watchId = null;
    let lastSentAt = 0;
    let retryHandler = null;

    if (!overlay) {
        return;
    }

    function showWarning(text, handler, heading) {
        if (title) title.textContent = heading || 'Геолокация недоступна';
        if (message) message.textContent = text;
        retryHandler = handler || null;
        if (retry) {
            retry.classList.toggle('d-none', !retryHandler);
        }
        overlay.classList.remove('d-none');
    }

    function hideWarning() {
        overlay.classList.add('d-none');
    }

    if (close) {
        close.addEventListener('click', hideWarning);
    }

    if (retry) {
        retry.addEventListener('click', function () {
            hideWarning();
            if (retryHandler) {
                retryHandler();
            }
        });
    }

    function supported() {
        return 'geolocation' in navigator;
    }

    function secure() {
        return window.isSecureContext;
    }

    async function permissionState() {
        if (!navigator.permissions || !navigator.permissions.query) {
            return 'unknown';
        }

        try {
            const result = await navigator.permissions.query({ name: 'geolocation' });
            return result.state;
        } catch (error) {
            return 'unknown';
        }
    }

    function currentPosition() {
        return new Promise(function (resolve, reject) {
            navigator.geolocation.getCurrentPosition(resolve, reject, {
                enableHighAccuracy: true,
                maximumAge: 2000,
                timeout: 15000
            });
        });
    }

    async function ensurePermission() {
        if (!secure()) {
            throw new Error('Геолокация работает только по HTTPS (или на localhost).');
        }

        if (!supported()) {
            throw new Error('Этот браузер не поддерживает геолокацию.');
        }

        const state = await permissionState();
        if (state === 'denied') {
            throw new Error('Доступ к геолокации запрещён. Разрешите его в настройках браузера.');
        }

        return currentPosition();
    }

    function sendPosition(position) {
        const now = Date.now();
        if (now - lastSentAt < 3000) {
            return;
        }

        lastSentAt = now;
        const body = {
            latitude: position.coords.latitude,
            longitude: position.coords.longitude,
            accuracyMeters: position.coords.accuracy ?? null,
            speedKmh: position.coords.speed != null ? position.coords.speed * 3.6 : null,
            headingDegrees: position.coords.heading ?? null,
            recordedAtUtc: position.timestamp ? new Date(position.timestamp).toISOString() : null
        };

        window.dispatchEvent(new CustomEvent('driver-position', { detail: body }));

        fetch('/api/tracking/positions', {
            method: 'POST',
            credentials: 'same-origin',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify(body)
        }).catch(function () {
            // A temporary network error should not force the driver offline.
        });
    }

    function startWatch(initialPosition) {
        if (watchId != null) {
            return;
        }

        if (initialPosition) {
            sendPosition(initialPosition);
        }

        watchId = navigator.geolocation.watchPosition(
            sendPosition,
            function (error) {
                const text = error.code === error.PERMISSION_DENIED
                    ? 'Доступ к геолокации запрещён. Разрешите его в настройках браузера.'
                    : 'Не удалось определить местоположение. Проверьте, что геолокация включена.';
                showWarning(text, config.hasActiveOrder ? null : resumeOnline, 'Геолокация отключена');
                if (error.code === error.PERMISSION_DENIED && !config.hasActiveOrder) {
                    goOffline();
                }
            },
            { enableHighAccuracy: true, maximumAge: 2000, timeout: 15000 });
    }

    function stopWatch() {
        if (watchId != null && supported()) {
            navigator.geolocation.clearWatch(watchId);
            watchId = null;
        }
    }

    function resumeOnline() {
        ensurePermission()
            .then(function (position) {
                hideWarning();
                if (config.online) {
                    startWatch(position);
                } else {
                    const form = document.getElementById('driver-online-form');
                    if (form) {
                        form.submit();
                    }
                }
            })
            .catch(function (error) {
                showWarning(error.message || 'Не удалось включить геолокацию.', resumeOnline);
            });
    }

    async function goOffline() {
        if (config.hasActiveOrder || !offlineForm) {
            return;
        }

        try {
            const response = await fetch(config.goOfflineUrl, {
                method: 'POST',
                credentials: 'same-origin',
                body: new FormData(offlineForm)
            });
            if (response.ok) {
                stopWatch();
                sessionStorage.setItem('driverGeoWarning', 'lost');
                window.location.reload();
            }
        } catch (error) {
            showWarning('Не удалось снять вас с линии. Проверьте соединение.', resumeOnline);
        }
    }

    const onlineForm = document.getElementById('driver-online-form');
    if (onlineForm) {
        onlineForm.addEventListener('submit', function (event) {
            const isGoingOnline = onlineForm.querySelector('input[name="isOnline"]')?.value === 'true';
            if (!isGoingOnline) {
                return;
            }

            event.preventDefault();
            ensurePermission()
                .then(function (position) {
                    hideWarning();
                    startWatch(position);
                    onlineForm.submit();
                })
                .catch(function (error) {
                    showWarning(error.message || 'Без геолокации нельзя выйти на линию.', resumeOnline);
                });
        });
    }

    if (config.online) {
        ensurePermission()
            .then(function (position) {
                startWatch(position);
            })
            .catch(function (error) {
                showWarning(error.message || 'Геолокация недоступна.', resumeOnline);
                if (!config.hasActiveOrder) {
                    goOffline();
                }
            });
    }

    if (!config.online && sessionStorage.getItem('driverGeoWarning') === 'lost') {
        sessionStorage.removeItem('driverGeoWarning');
        showWarning('Связь с геолокацией потеряна, поэтому вы были сняты с линии. Включите её и выйдите на линию снова.',
            resumeOnline, 'Геолокация отключена');
    }
})();
