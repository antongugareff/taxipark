(function () {
    'use strict';

    const expiresElement = document.getElementById('offer-expires-at');
    const countdownElement = document.getElementById('offerCountdown');

    function updateCountdown() {
        if (!expiresElement || !countdownElement) {
            return;
        }

        const expires = new Date(expiresElement.value);
        const seconds = Math.max(0, Math.ceil((expires.getTime() - Date.now()) / 1000));
        countdownElement.textContent = seconds;
        if (seconds === 0) {
            window.setTimeout(function () { window.location.reload(); }, 800);
            return;
        }

        window.setTimeout(updateCountdown, 500);
    }

    updateCountdown();

    const waitElement = document.getElementById('wait-timer');
    if (waitElement) {
        const start = new Date(waitElement.dataset.waitStart);
        const freeMinutes = Number(waitElement.dataset.freeMinutes || '2');
        const initialPercent = Number(waitElement.dataset.initialPercent || '5');
        const stepPercent = Number(waitElement.dataset.stepPercent || '1');
        const maxPercent = Number(waitElement.dataset.maxPercent || '20');
        const paidStart = new Date(start.getTime() + freeMinutes * 60000);
        const text = waitElement;
        function updateWait() {
            const now = Date.now();
            if (now < paidStart.getTime()) {
                const left = Math.max(0, Math.ceil((paidStart.getTime() - now) / 1000));
                text.textContent = 'Бесплатное ожидание: ' + left + ' сек.';
            } else {
                const paidSeconds = Math.floor((now - paidStart.getTime()) / 1000);
                const minutes = Math.floor(paidSeconds / 60);
                const feePercent = Math.min(maxPercent, initialPercent + minutes * stepPercent);
                text.textContent = 'Платное ожидание: ' + minutes + ' мин., ' + feePercent + '% стоимости.';
            }
            window.setTimeout(updateWait, 1000);
        }
        updateWait();
    }

    if (window.signalR) {
        const connection = new signalR.HubConnectionBuilder()
            .withUrl('/hubs/tracking')
            .withAutomaticReconnect()
            .build();

        connection.on('OfferChanged', function () { window.location.reload(); });
        connection.on('OrderChanged', function () { window.location.reload(); });
        connection.start().catch(function () { /* polling only via navigation */ });
    }
})();
