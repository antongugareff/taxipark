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

    function initTimers(root) {
        const scope = root || document;
        scope.querySelectorAll('[data-search-deadline]').forEach(function (element) {
            const deadline = new Date(element.dataset.searchDeadline);
            if (Number.isNaN(deadline.getTime())) {
                return;
            }

            function tickSearch() {
                const left = Math.max(0, Math.floor((deadline.getTime() - Date.now()) / 1000));
                const minutes = Math.floor(left / 60);
                const seconds = left % 60;
                element.textContent = 'До автоотмены: ' + String(minutes).padStart(2, '0') + ':' + String(seconds).padStart(2, '0');
                if (left <= 0) {
                    window.setTimeout(function () { window.location.reload(); }, 1500);
                    return;
                }
                window.setTimeout(tickSearch, 1000);
            }

            tickSearch();
        });

        scope.querySelectorAll('[data-wait-driver-until]').forEach(function (element) {
            const until = new Date(element.dataset.waitDriverUntil);
            if (!Number.isNaN(until.getTime()) && until.getTime() > Date.now()) {
                window.setTimeout(function () { window.location.reload(); }, until.getTime() - Date.now() + 600);
            }
        });

        scope.querySelectorAll('[data-wait-timer]').forEach(function (element) {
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
    }

    initTimers(document);
    window.customerApp = { initTimers: initTimers };
})();
