// Autosave for document cards.
//
// A card's header form carries data-document-header and data-autosave-url (see
// TagHelpers/DocumentHeaderFormTagHelper); every change to a field is sent there (debounced)
// and the answer comes back as JSON. The bar above the card says "Ukládám… / Uloženo", and
// validation errors land next to the field that caused them, the same places the
// server-rendered errors used to appear.
//
// The header and the lines are separate forms on the same page, and the lines' form carries
// nothing of the header. So every other form on the card - Add Line, Delete, Účtovat and
// friends - waits here for a pending header save to finish, and does not run if it failed.
// That is what keeps adding a line from throwing away what was typed into the header: the
// header is in the database before the line action redirects, and the card then comes back
// showing it. Nothing has to be marked for this; a form that is not the header waits.
//
// A document that cannot be edited any more renders an empty data-autosave-url, so nothing
// here starts and the page behaves as a plain set of forms.
(function () {
    'use strict';

    var SAVE_DELAY_MS = 500;

    // The form tag helper renders data-autosave-url="" rather than dropping the attribute
    // when the card passes no URL, so an empty value is what "not editable" looks like here.
    var form = document.querySelector('[data-document-header], [data-autosave-url]');

    if (form && !form.dataset.autosaveUrl) {
        form = null;
    }

    var statusElement = document.querySelector('[data-save-status]');

    var timer = null;
    var inFlight = null;
    var dirty = false;
    var lastSaveOk = true;

    // Set while the server's own answer is being written back into the form. The events
    // that writing dispatches are for the rest of the card, not for us: without this they
    // would look like the user typing and schedule a save of what we were just told.
    var applying = false;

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

        applying = true;

        Object.keys(fields).forEach(function (field) {
            var input = form.querySelector('[name="' + field + '"]');

            if (!input || input === document.activeElement) {
                return;
            }

            var value = fields[field] === null ? '' : fields[field];

            if (input.value === value) {
                return;
            }

            input.value = value;

            // Other parts of the card listen to these fields - the title follows the
            // partner's name, for one. Setting .value fires nothing on its own, so a name
            // the server resolved would sit in a hidden field with the title still naming
            // the customer before it, until the page was loaded again.
            input.dispatchEvent(new Event('input', { bubbles: true }));
            input.dispatchEvent(new Event('change', { bubbles: true }));
        });

        applying = false;
    }

    // A change that saved but has a consequence the header does not show - a customer
    // swapped under lines that keep the old one's prices. The little status span says
    // "Uloženo" and is gone on the next keystroke, which is not where this belongs: it goes
    // into the card's alert area and stays until the user has read it. One at a time - the
    // newest warning replaces the one before it, because it describes the same field.
    function showWarning(text) {
        var host = document.querySelector('[data-header-warnings]')
            || document.querySelector('.cardis-doc')
            || document.querySelector('main');

        if (!host) {
            return;
        }

        var existing = host.querySelector('[data-test="header-warning"]');

        if (existing) {
            existing.remove();
        }

        if (!text) {
            return;
        }

        var alert = document.createElement('div');
        alert.className = 'alert alert-warning';
        alert.setAttribute('data-test', 'header-warning');
        alert.setAttribute('role', 'status');
        alert.textContent = text;

        if (host.matches('[data-header-warnings]')) {
            host.appendChild(alert);
        } else {
            host.insertBefore(alert, host.firstChild);
        }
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
                // The save changed something a field-by-field patch cannot reach - a line's
                // price, a payer the page has no input for. The card is stale in ways
                // applyServerFields was never meant to fix, so it is fetched fresh instead.
                if (result.data.reload) {
                    window.location.reload();
                    return true;
                }

                applyServerFields(result.data.fields);
                setStatus('Uloženo', 'is-saved');

                if (result.data.warning) {
                    showWarning(result.data.warning);
                }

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
        if (!form || applying) {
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

    // Everything else that posts from this card waits for the header: the lines (Add Line,
    // Delete), the actions above it (Účtovat, Convert), anything a card adds later. Opting
    // in was the mistake this replaces - a line form nobody marked went first and the header
    // never reached the database. data-requires-save="false" opts a form out explicitly.
    //
    // form.submit() is used deliberately: it does not re-run this handler, so a confirmation
    // is asked exactly once.
    //
    // Only the card itself: the page's own frame (the sign-out form in the navigation bar)
    // is left alone, so a header that will not save can never keep anyone from signing out.
    if (form) {
        var card = form.closest('main') || document;

        card.querySelectorAll('form[method="post" i]').forEach(function (actionForm) {
            if (actionForm === form || actionForm.dataset.requiresSave === 'false') {
                return;
            }

            actionForm.addEventListener('submit', function (event) {
                // An inline onsubmit that asked its own question and was answered "no".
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
    }

    window.cardisDocumentAutosave = {
        flush: flush,
        isActive: !!form
    };
})();
