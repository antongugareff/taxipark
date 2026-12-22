(function () {
    'use strict';

    const plate = document.getElementById('carPlate');
    if (!plate) {
        return;
    }

    const latinToCyrillic = {
        A: 'А', B: 'В', E: 'Е', K: 'К', M: 'М', H: 'Н',
        O: 'О', P: 'Р', C: 'С', T: 'Т', Y: 'У', X: 'Х'
    };

    plate.addEventListener('input', function () {
        let value = plate.value.toUpperCase().replace(/\s+/g, '');
        value = value.split('').map(function (char) {
            return latinToCyrillic[char] || char;
        }).join('');

        value = value.replace(/[^АВЕКМНОРСТУХ0-9]/g, '');
        if (value.length > 6) {
            value = value.slice(0, 6) + ' ' + value.slice(6);
        }

        plate.value = value;
    });
})();
