(function () {
    'use strict';

    document.querySelectorAll('[data-rating-form]').forEach(function (form) {
        const input = form.querySelector('[data-rating-input]');
        const buttons = Array.from(form.querySelectorAll('.rating-star'));
        const submit = form.querySelector('button[type="submit"]');
        if (!input || buttons.length === 0) {
            return;
        }

        buttons.forEach(function (button) {
            button.addEventListener('click', function () {
                const value = Number(button.dataset.value);
                if (!Number.isFinite(value)) {
                    return;
                }

                input.value = String(value);
                buttons.forEach(function (item) {
                    item.classList.toggle('is-filled', Number(item.dataset.value) <= value);
                });

                if (submit) {
                    submit.disabled = false;
                }
            });
        });
    });

    document.querySelectorAll('[data-last-order-expires]').forEach(function (element) {
        const expiresAt = new Date(element.dataset.lastOrderExpires);
        if (Number.isNaN(expiresAt.getTime())) {
            return;
        }

        const delay = expiresAt.getTime() - Date.now();
        if (delay <= 0) {
            window.location.reload();
            return;
        }

        window.setTimeout(function () {
            window.location.reload();
        }, delay + 1000);
    });

    document.querySelectorAll('[data-wait-timer]').forEach(function (element) {
        const freeUntil = parseDate(element.dataset.freeUntil);
        const paidUntil = parseDate(element.dataset.paidUntil);

        function parseDate(value) {
            if (!value) {
                return null;
            }

            const date = new Date(value);
            return Number.isNaN(date.getTime()) ? null : date;
        }

        function formatRemaining(milliseconds) {
            const totalSeconds = Math.max(0, Math.floor(milliseconds / 1000));
            const minutes = Math.floor(totalSeconds / 60);
            const seconds = totalSeconds % 60;
            return `${String(minutes).padStart(2, '0')}:${String(seconds).padStart(2, '0')}`;
        }

        function tick() {
            const now = Date.now();
            if (freeUntil && now < freeUntil.getTime()) {
                element.textContent = 'Бесплатное ожидание: ' + formatRemaining(freeUntil.getTime() - now);
            } else if (paidUntil && now < paidUntil.getTime()) {
                element.textContent = 'Платное ожидание: ' + formatRemaining(paidUntil.getTime() - now);
            } else {
                element.textContent = 'Время ожидания истекло';
            }
        }

        tick();
        window.setInterval(tick, 1000);
    });
})();
