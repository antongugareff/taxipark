(function () {
    'use strict';

    const latinToCyrillic = {
        A: 'А', B: 'В', E: 'Е', K: 'К', M: 'М', H: 'Н',
        O: 'О', P: 'Р', C: 'С', T: 'Т', Y: 'У', X: 'Х'
    };

    function normalizePlate(value) {
        return value
            .toUpperCase()
            .replace(/\s+/g, '')
            .split('')
            .map(function (char) { return latinToCyrillic[char] || char; })
            .join('')
            .replace(/^(.{6})(.+)$/, '$1 $2');
    }

    function isPlate(value) {
        return /^[АВЕКМНОРСТУХ]\d{3}[АВЕКМНОРСТУХ]{2}\s\d{2,3}$/.test(normalizePlate(value));
    }

    function isLadaModel(control) {
        const listId = control.dataset.validateLada;
        const list = document.getElementById(listId);
        if (!list) {
            return true;
        }

        return Array.from(list.options).some(function (option) {
            return option.value.localeCompare(control.value.trim(), 'ru', { sensitivity: 'accent' }) === 0;
        });
    }

    function isJson(value) {
        try {
            JSON.parse(value);
            return true;
        } catch (error) {
            return false;
        }
    }

    function messageFor(control) {
        const validity = control.validity;
        if (validity.valueMissing) {
            return control.dataset.messageRequired || 'Заполните поле.';
        }
        if (validity.typeMismatch && control.type === 'email') {
            return 'Введите корректный адрес электронной почты.';
        }
        if (validity.badInput) {
            return 'Введите число.';
        }
        if (validity.rangeUnderflow) {
            return 'Значение должно быть не меньше ' + control.min + '.';
        }
        if (validity.rangeOverflow) {
            return 'Значение должно быть не больше ' + control.max + '.';
        }
        if (validity.stepMismatch) {
            return 'Значение указано с недопустимым шагом.';
        }
        if (validity.patternMismatch) {
            return control.dataset.messagePattern || 'Проверьте формат значения.';
        }
        if (validity.tooLong) {
            return 'Не более ' + control.maxLength + ' символов.';
        }
        if (validity.tooShort) {
            return 'Не менее ' + control.minLength + ' символов.';
        }
        if (control.dataset.validatePlate !== undefined && control.value.trim() && !isPlate(control.value)) {
            return 'Введите номер в формате А123ВС 77.';
        }
        if (control.dataset.validateLada !== undefined && control.value.trim() && !isLadaModel(control)) {
            return 'Выберите модель из списка LADA.';
        }
        if (control.dataset.validateJson !== undefined && control.value.trim() && !isJson(control.value)) {
            return 'Введите корректный JSON.';
        }

        return '';
    }

    function setupForm(form) {
        form.noValidate = true;
        const controls = Array.from(form.querySelectorAll('input, select, textarea')).filter(function (control) {
            return control.type !== 'hidden' &&
                control.type !== 'submit' &&
                control.type !== 'button' &&
                control.type !== 'reset' &&
                control.type !== 'file' &&
                control.type !== 'checkbox' &&
                control.type !== 'radio' &&
                !control.disabled &&
                !control.dataset.clientIgnore;
        });
        const feedback = new Map();
        const touched = new Set();
        let submitted = false;

        function feedbackFor(control) {
            if (feedback.has(control)) {
                return feedback.get(control);
            }

            const element = document.createElement('div');
            element.className = 'client-validation-feedback text-danger small mt-1';
            element.id = 'validation-' + Math.random().toString(36).slice(2);
            control.insertAdjacentElement('afterend', element);
            control.setAttribute('aria-describedby', element.id);
            feedback.set(control, element);
            return element;
        }

        function validate(control, show) {
            const message = messageFor(control);
            const element = feedbackFor(control);
            const invalid = message.length > 0;
            control.classList.toggle('is-invalid', invalid && show);
            control.setAttribute('aria-invalid', invalid && show ? 'true' : 'false');
            element.textContent = show ? message : '';
            element.classList.toggle('d-none', !show || !invalid);
            return !invalid;
        }

        function validateAll() {
            let firstInvalid = null;
            controls.forEach(function (control) {
                touched.add(control);
                if (!validate(control, true) && !firstInvalid) {
                    firstInvalid = control;
                }
            });
            return firstInvalid;
        }

        controls.forEach(function (control) {
            control.addEventListener('focusout', function () {
                touched.add(control);
                validate(control, true);
            });
            control.addEventListener('input', function () {
                if (touched.has(control) || submitted) {
                    validate(control, true);
                }
            });
            control.addEventListener('change', function () {
                if (touched.has(control) || submitted) {
                    validate(control, true);
                }
            });
        });

        form.addEventListener('submit', function (event) {
            submitted = true;
            const firstInvalid = validateAll();
            if (firstInvalid) {
                event.preventDefault();
                event.stopImmediatePropagation();
                firstInvalid.focus({ preventScroll: false });
                firstInvalid.scrollIntoView({ block: 'center', behavior: 'smooth' });
            }
        }, true);
    }

    document.querySelectorAll('form[data-client-validate]').forEach(setupForm);
})();
