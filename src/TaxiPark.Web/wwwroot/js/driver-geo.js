(function () {
    'use strict';

    const badge = document.getElementById('geoBadge');
    const status = document.getElementById('geoStatus');
    const progress = document.getElementById('geoProgress');
    const online = window.driverOnline === true;

    if (!badge || !status) {
        return;
    }

    function setBadge(text, cssClass) {
        badge.textContent = text;
        badge.className = 'badge ' + cssClass;
    }

    if (!online) {
        setBadge('не активна', 'bg-secondary');
        status.textContent = 'Вы не на линии. Выйдите на линию, чтобы передавать геопозицию.';
        return;
    }

    if (!window.isSecureContext) {
        setBadge('нужен HTTPS', 'bg-warning text-dark');
        status.textContent = 'Браузер разрешает геолокацию только по HTTPS (или на localhost). После включения HTTPS на сайте передача заработает с телефона.';
        return;
    }

    if (!('geolocation' in navigator)) {
        setBadge('не поддерживается', 'bg-danger');
        status.textContent = 'Этот браузер не поддерживает геолокацию.';
        return;
    }

    let lastSentAt = 0;
    let watchId = null;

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

        fetch('/api/tracking/positions', {
            method: 'POST',
            credentials: 'same-origin',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify(body)
        })
            .then(function (response) {
                if (!response.ok) {
                    return response.json().catch(function () { return {}; }).then(function (data) {
                        throw new Error(data.error || 'Не удалось отправить координаты.');
                    });
                }

                setBadge('активна', 'bg-success');
                status.textContent = 'Координаты отправляются. Последняя отправка: ' + new Date().toLocaleTimeString('ru-RU');
                if (progress) {
                    progress.classList.remove('d-none');
                }
            })
            .catch(function (error) {
                setBadge('ошибка', 'bg-danger');
                status.textContent = error.message || 'Ошибка отправки координат.';
            });
    }

    function onError(error) {
        setBadge('нет доступа', 'bg-warning text-dark');
        if (error.code === error.PERMISSION_DENIED) {
            status.textContent = 'Доступ к геолокации запрещён. Разрешите его в настройках браузера.';
        } else {
            status.textContent = 'Не удалось получить геопозицию: ' + error.message;
        }
    }

    setBadge('поиск GPS', 'bg-info text-dark');
    status.textContent = 'Ожидание сигнала геолокации...';

    watchId = navigator.geolocation.watchPosition(
        sendPosition,
        onError,
        { enableHighAccuracy: true, maximumAge: 2000, timeout: 15000 });

    window.addEventListener('beforeunload', function () {
        if (watchId != null) {
            navigator.geolocation.clearWatch(watchId);
        }
    });
})();
