(function () {
    'use strict';

    document.querySelectorAll('[data-password-toggle]').forEach(function (toggle) {
        const fields = (toggle.dataset.passwordToggle || '')
            .split(',')
            .map(function (name) { return name.trim(); })
            .filter(Boolean)
            .map(function (name) { return document.getElementById(name); })
            .filter(Boolean);

        if (fields.length === 0) {
            return;
        }

        toggle.addEventListener('change', function () {
            fields.forEach(function (field) {
                field.type = toggle.checked ? 'text' : 'password';
            });
        });
    });
})();
