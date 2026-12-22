(function () {
    'use strict';

    const password = document.getElementById('Password');
    const strength = document.getElementById('password-strength');
    const strengthLabel = document.getElementById('password-strength-label');
    const strengthBar = document.getElementById('password-strength-bar');

    function ruleMatches(rule, value) {
        switch (rule) {
            case 'length': return value.length >= 8 && value.length <= 100;
            case 'upper': return /\p{Lu}/u.test(value);
            case 'lower': return /\p{Ll}/u.test(value);
            case 'digit': return /\p{Nd}/u.test(value);
            case 'special': return /[^\p{L}\p{N}]/u.test(value);
            default: return false;
        }
    }

    function updatePasswordStrength() {
        if (!password || !strength) {
            return;
        }

        const value = password.value;
        if (value.length === 0) {
            strength.classList.add('d-none');
            return;
        }

        strength.classList.remove('d-none');
        const rules = Array.from(strength.querySelectorAll('[data-password-rule]'));
        let met = 0;
        rules.forEach(function (item) {
            const matched = ruleMatches(item.dataset.passwordRule, value);
            item.classList.toggle('is-met', matched);
            if (matched) {
                met++;
            }
        });

        let label = 'Слабый';
        let level = 'weak';
        if (met >= 3 && met < 5) {
            label = 'Средний';
            level = 'medium';
        } else if (met === 5) {
            label = 'Надёжный';
            level = 'strong';
        }

        if (strengthLabel) {
            strengthLabel.textContent = label;
        }

        if (strengthBar) {
            strengthBar.style.width = (met * 20) + '%';
            strengthBar.classList.remove('weak', 'medium', 'strong');
            strengthBar.classList.add(level);
        }
    }

    if (password && strength) {
        password.addEventListener('input', updatePasswordStrength);
        password.addEventListener('focus', updatePasswordStrength);
        password.addEventListener('blur', updatePasswordStrength);
        updatePasswordStrength();
    }

    const phone = document.getElementById('Phone');
    if (phone) {
        const formatPhone = function (input) {
            let digits = input.replace(/\D/g, '');
            if (!digits) {
                return '';
            }

            if (digits[0] === '8') {
                digits = '7' + digits.slice(1);
            }
            if (digits[0] !== '7') {
                digits = '7' + digits;
            }

            digits = digits.slice(0, 11);
            let result = '+7';
            if (digits.length > 1) {
                result += ' (' + digits.slice(1, 4);
            }
            if (digits.length >= 4) {
                result += digits.length > 4 ? ') ' + digits.slice(4, 7) : ')';
            }
            if (digits.length > 7) {
                result += ' ' + digits.slice(7, 9);
            }
            if (digits.length > 9) {
                result += '-' + digits.slice(9, 11);
            }

            return result;
        };

        phone.addEventListener('input', function () {
            const formatted = formatPhone(phone.value);
            phone.value = formatted;
            phone.setSelectionRange(formatted.length, formatted.length);
        });

        if (phone.value) {
            phone.value = formatPhone(phone.value);
        }
    }
})();
