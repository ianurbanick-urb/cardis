// Autosave for document cards.
//
// A card's header form carries data-autosave-url; every change to a field is sent there
// (debounced) and the answer comes back as JSON. There is no Save button: the bar above the
// card says "Ukládám… / Uloženo", and validation errors land next to the field that caused
// them, the same places the server-rendered errors used to appear.
//
// Actions that change the document (Účtovat and friends) carry data-requires-save on their
// form. They wait for a pending save to finish and do not run if it failed, so nothing is
// ever posted from a document whose header did not make it to the database.
//
// A document that cannot be edited any more simply does not render data-autosave-url, so
// nothing here starts.
(function () {
    'use strict';

    var SAVE_DELAY_MS = 500;

    // The form tag helper renders data-autosave-url="" rather than dropping the attribute
    // when the card passes no URL, so an empty value is what "not editable" looks like here.
    var form = document.querySelector('[data-autosave-url]');

    if (form && !form.dataset.autosaveUrl) {
        form = null;
    }

    var statusElement = document.querySelector('[data-save-status]');

    var timer = null;
    var inFlight = null;
    var dirty = false;
    var lastSaveOk = true;

    function setStatus(text, state) {
        if (!statusElement) {
            return;
        }

        statusElement.textContent = text;
        statusElement.classList.remove('is-error', 'is-saved');

        if (state) {
            statusElement.classList.add(state);
        }
    }

    function clearFieldErrors() {
        if (!form) {
            return;
        }

        form.querySelectorAll('[data-valmsg-for]').forEach(function (span) {
            span.textContent = '';
        });

        form.querySelectorAll('.is-invalid').forEach(function (input) {
            input.classList.remove('is-invalid');
        });
    }

    function showFieldErrors(errors) {
        if (!errors || !form) {
            return;
        }

        Object.keys(errors).forEach(function (field) {
            var span = form.querySelector('[data-valmsg-for="' + field + '"]');

            if (span) {
                span.textContent = errors[field];
            }

            var input = form.querySelector('[name="' + field + '"]');

            if (input) {
                input.classList.add('is-invalid');
            }
        });
    }

    // Fields the server owns - the totals computed from the lines, and lookup codes it
    // normalized. The field being typed in is left alone so the cursor is not disturbed.
    function applyServerFields(fields) {
        if (!fields || !form) {
            return;
        }

        Object.keys(fields).forEach(function (field) {
            var input = form.querySelector('[name="' + field + '"]');

            if (!input || input === document.activeElement) {
                return;
            }

            input.value = fields[field] === null ? '' : fields[field];
        });
    }

    function save() {
        dirty = false;
        setStatus('Ukládám…');

        var request = fetch(form.dataset.autosaveUrl, {
            method: 'POST',
            body: new FormData(form),
            headers: { 'X-Requested-With': 'fetch' },
            credentials: 'same-origin'
        }).then(function (response) {
            return response.json().catch(function () {
                return { saved: false, message: 'Chyba při ukládání' };
            }).then(function (data) {
                return { ok: response.ok, data: data };
            });
        }).then(function (result) {
            clearFieldErrors();

            if (result.ok && result.data && result.data.saved) {
                applyServerFields(result.data.fields);
                setStatus('Uloženo', 'is-saved');
                lastSaveOk = true;
                return true;
            }

            showFieldErrors(result.data && result.data.errors);
            setStatus(
                (result.data && result.data.message) || 'Chyba při ukládání',
                'is-error');
            lastSaveOk = false;
            return false;
        }).catch(function () {
            setStatus('Chyba při ukládání', 'is-error');
            lastSaveOk = false;
            return false;
        }).then(function (ok) {
            inFlight = null;
            return ok;
        });

        inFlight = request;

        return request;
    }

    function schedule() {
        if (!form) {
            return;
        }

        dirty = true;
        window.clearTimeout(timer);
        timer = window.setTimeout(function () {
            timer = null;
            save();
        }, SAVE_DELAY_MS);
    }

    // Finishes whatever is outstanding and reports whether the header is safely stored.
    // Without autosave on the page there is nothing to wait for, so actions run as before.
    function flush() {
        if (!form) {
            return Promise.resolve(true);
        }

        window.clearTimeout(timer);
        timer = null;

        var pending = inFlight || Promise.resolve(lastSaveOk);

        return pending.then(function (ok) {
            if (dirty) {
                return save();
            }

            return ok !== false && lastSaveOk;
        });
    }

    if (form) {
        form.addEventListener('change', function (event) {
            if (event.target.matches('input, select, textarea')) {
                schedule();
            }
        });

        // Typing counts too, so a field left by clicking an action button is not lost - the
        // debounce keeps it to one request per pause.
        form.addEventListener('input', function (event) {
            if (event.target.matches('input, select, textarea')) {
                schedule();
            }
        });

        // Without a Save button, Enter in a field would post the whole form and reload the
        // page; saving on the spot keeps the card where it is.
        form.addEventListener('submit', function (event) {
            event.preventDefault();
            flush();
        });
    }

    // Actions wait for the save. form.submit() is used deliberately: it does not re-run this
    // handler, so the confirmation is asked exactly once.
    document.querySelectorAll('form[data-requires-save]').forEach(function (actionForm) {
        actionForm.addEventListener('submit', function (event) {
            if (event.defaultPrevented) {
                return;
            }

            event.preventDefault();

            var question = actionForm.dataset.confirm;

            if (question && !window.confirm(question)) {
                return;
            }

            flush().then(function (ok) {
                if (!ok) {
                    setStatus('Chyba při ukládání', 'is-error');
                    return;
                }

                actionForm.submit();
            });
        });
    });

    window.cardisDocumentAutosave = {
        flush: flush,
        isActive: !!form
    };
})();
