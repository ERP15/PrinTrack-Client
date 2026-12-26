// Reusable frontend validation for Start Date / End Date filter forms and exports
const DateFilterValidator = (function () {
    function getTodayIso() {
        const now = new Date();
        const year = now.getFullYear();
        const month = String(now.getMonth() + 1).padStart(2, '0');
        const day = String(now.getDate()).padStart(2, '0');
        return `${year}-${month}-${day}`;
    }

    function ensureErrorElement(field, key) {
        if (!field || !field.parentElement) return null;
        let el = field.parentElement.querySelector(`.date-filter-error[data-error-for="${key}"]`);
        if (!el) {
            el = document.createElement('div');
            el.className = 'text-danger small mt-1 date-filter-error';
            el.setAttribute('data-error-for', key);
            el.style.display = 'none';
            field.insertAdjacentElement('afterend', el);
        }
        return el;
    }

    function ensureGeneralErrorElement(form) {
        if (!form) return null;
        let el = form.querySelector('.date-filter-error[data-error-for="general"]');
        if (!el) {
            el = document.createElement('div');
            el.className = 'text-danger small mt-2 date-filter-error';
            el.setAttribute('data-error-for', 'general');
            el.style.display = 'none';
            form.appendChild(el);
        }
        return el;
    }

    function setFieldError(field, errorEl, message) {
        if (field) {
            if (message) {
                field.classList.add('is-invalid');
            } else {
                field.classList.remove('is-invalid');
            }
        }
        if (errorEl) {
            errorEl.textContent = message || '';
            errorEl.style.display = message ? 'block' : 'none';
        }
    }

    function init(config) {
        const form = typeof config.form === 'string'
            ? document.querySelector(config.form)
            : config.form;

        if (!form) return null;

        const startInput = form.querySelector(config.startDateSelector || '#startDate');
        const endInput = form.querySelector(config.endDateSelector || '#endDate');
        if (!startInput || !endInput) return null;

        const otherInputs = (config.otherFilterSelectors || [])
            .map(sel => form.querySelector(sel))
            .filter(Boolean);

        const periodInput = config.periodSelector
            ? form.querySelector(config.periodSelector)
            : null;

        const clearEl = config.clearSelector
            ? (form.querySelector(config.clearSelector) || document.querySelector(config.clearSelector))
            : null;

        // Prevent selecting future dates in the date picker
        const today = getTodayIso();
        startInput.setAttribute('max', today);
        endInput.setAttribute('max', today);

        const startErrorEl = ensureErrorElement(startInput, 'startDate');
        const endErrorEl = ensureErrorElement(endInput, 'endDate');
        const generalErrorEl = ensureGeneralErrorElement(form);

        function clearAllErrors() {
            setFieldError(startInput, startErrorEl, '');
            setFieldError(endInput, endErrorEl, '');
            otherInputs.forEach(input => input.classList.remove('is-invalid'));
            if (generalErrorEl) {
                generalErrorEl.textContent = '';
                generalErrorEl.style.display = 'none';
            }
        }

        function validate(options) {
            const opts = options || {};
            const forExport = Boolean(opts.forExport);
            const todayStr = getTodayIso();
            startInput.setAttribute('max', todayStr);
            endInput.setAttribute('max', todayStr);

            const startVal = (startInput.value || '').trim();
            const endVal = (endInput.value || '').trim();
            const periodVal = periodInput ? (periodInput.value || '').trim() : '';
            const isCustomPeriod = periodInput ? periodVal === 'custom' : false;
            const hasOtherFilter = otherInputs.some(input => (input.value || '').trim() !== '') ||
                (periodInput !== null && !isCustomPeriod && periodVal !== '');

            let startErr = '';
            let endErr = '';
            let generalErr = '';

            if (isCustomPeriod && !startVal && !endVal) {
                startErr = 'Please select a Start Date.';
                endErr = 'Please select an End Date.';
            } else if (startVal && !endVal) {
                endErr = 'Please select an End Date.';
            } else if (!startVal && endVal) {
                startErr = 'Please select a Start Date.';
            }

            if (startVal && startVal > todayStr) {
                startErr = 'Start Date cannot be in the future.';
            }

            if (endVal && endVal > todayStr) {
                endErr = 'End Date cannot be in the future.';
            }

            if (startVal && endVal && endVal < startVal) {
                endErr = 'End Date cannot be earlier than Start Date.';
            }

            const requireAtLeastOne = !forExport && config.requireAtLeastOneFilter !== false;
            if (!startErr && !endErr && requireAtLeastOne && !startVal && !endVal && !hasOtherFilter) {
                generalErr = 'Please select at least one filter.';
            }

            clearAllErrors();

            if (startErr) setFieldError(startInput, startErrorEl, startErr);
            if (endErr) setFieldError(endInput, endErrorEl, endErr);

            if (generalErr) {
                startInput.classList.add('is-invalid');
                endInput.classList.add('is-invalid');
                otherInputs.forEach(input => input.classList.add('is-invalid'));
                if (generalErrorEl) {
                    generalErrorEl.textContent = generalErr;
                    generalErrorEl.style.display = 'block';
                }
            }

            return !startErr && !endErr && !generalErr;
        }

        function onFieldChange() {
            const todayStr = getTodayIso();
            const startVal = (startInput.value || '').trim();
            const endVal = (endInput.value || '').trim();

            // Clear general error as soon as any filter is provided
            if (generalErrorEl && generalErrorEl.style.display !== 'none') {
                const hasAny = Boolean(startVal || endVal || otherInputs.some(i => (i.value || '').trim() !== ''));
                if (hasAny) {
                    generalErrorEl.textContent = '';
                    generalErrorEl.style.display = 'none';
                    startInput.classList.remove('is-invalid');
                    endInput.classList.remove('is-invalid');
                    otherInputs.forEach(i => i.classList.remove('is-invalid'));
                }
            }

            // Clear startDate error when corrected
            if (startErrorEl && startErrorEl.style.display !== 'none') {
                if (!startVal && !endVal) {
                    setFieldError(startInput, startErrorEl, '');
                } else if (startVal && startVal <= todayStr) {
                    setFieldError(startInput, startErrorEl, '');
                }
            }

            // Clear endDate error when corrected
            if (endErrorEl && endErrorEl.style.display !== 'none') {
                if (!startVal && !endVal) {
                    setFieldError(endInput, endErrorEl, '');
                } else if (endVal && endVal <= todayStr && (!startVal || endVal >= startVal)) {
                    setFieldError(endInput, endErrorEl, '');
                }
            }
        }

        startInput.addEventListener('input', onFieldChange);
        startInput.addEventListener('change', onFieldChange);
        endInput.addEventListener('input', onFieldChange);
        endInput.addEventListener('change', onFieldChange);
        otherInputs.forEach(input => {
            input.addEventListener('change', onFieldChange);
            input.addEventListener('input', onFieldChange);
        });
        if (periodInput) {
            periodInput.addEventListener('change', function () {
                if (periodInput.value !== 'custom') {
                    clearAllErrors();
                } else {
                    onFieldChange();
                }
            });
        }

        form.addEventListener('submit', function (e) {
            if (!validate({ forExport: false })) {
                e.preventDefault();
            }
        });

        if (clearEl) {
            clearEl.addEventListener('click', function (e) {
                startInput.value = '';
                endInput.value = '';
                otherInputs.forEach(input => {
                    input.value = '';
                });
                if (periodInput) {
                    periodInput.value = 'today';
                }
                clearAllErrors();

                // If no query string filters are currently applied on the server, no need to reload
                if (!window.location.search) {
                    e.preventDefault();
                }
            });
        }

        const api = {
            validate: validate,
            clearErrors: clearAllErrors
        };

        form._dateFilterValidator = api;
        return api;
    }

    return {
        init: init,
        getTodayIso: getTodayIso
    };
})();
