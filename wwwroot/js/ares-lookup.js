// Load from ARES: fills a customer or vendor card from the Czech business register.
//
// Both cards used to carry their own copy of this, and the copies had already drifted -
// one wrote the general business group, the other forgot to. One file, so the next
// field that joins the mapping joins it on both cards at once.
(function () {
    'use strict';

    // id on the card <- key in the answer from /Ares/Lookup. A card that has no such
    // field is skipped, so the two cards can keep different fields without this list
    // having to know which is which.
    var MAPPING = [
        { id: 'Name', key: 'name', label: 'Název' },
        { id: 'RegisteredName', key: 'registeredName', label: 'Registrovaný název' },
        { id: 'RegistrationNo', key: 'registrationNo', label: 'IČO' },
        { id: 'VATRegistrationNo', key: 'vatRegistrationNo', label: 'DIČ' },
        { id: 'AddressLine1', key: 'addressLine1', label: 'Ulice' },
        // PSČ před městem: vyplnění PSČ přepíše město podle číselníku (karta to tak
        // dělá schválně), takže město z ARES musí přijít až po něm - sídlo subjektu
        // zná registr, kdežto číselník zná k jednomu PSČ jednu reprezentativní obec.
        { id: 'PostCodeCode', key: 'postCode', label: 'PSČ' },
        { id: 'City', key: 'city', label: 'Město' },
        { id: 'CountryCode', key: 'countryCode', label: 'Země' },
        { id: 'GeneralGroupCode', key: 'generalGroupCode', label: 'Obchodní skupina' },
        { id: 'VATGroupCode', key: 'vatGroupCode', label: 'DPH skupina' }
    ];

    function text(value) {
        return value === undefined || value === null ? '' : String(value);
    }

    // The three shapes a card field comes in. This is the whole bug that was here: the
    // old code assumed a <select> and reached for .options, and CountryCode had since
    // become a lookup - an <input> - so writing the country threw, the catch below it
    // called that a failure to load, and the user was told nothing had arrived while
    // six fields sat filled in front of them.
    async function writeField(el, value) {
        var group = el.closest('[data-lookup-entity]');

        if (group && window.CardisLookup) {
            var field = window.CardisLookup.fieldFor(el);

            if (field) {
                field.fill(value);

                // fill() settles the code over a fetch and resolves false for one the
                // table does not hold, so this has to be awaited - both to know the
                // answer and so the next field is written after this one has settled.
                var accepted = await field.validate();

                return accepted ? 'filled' : 'unknown';
            }
        }

        if (el.tagName === 'SELECT') {
            var wanted = value.toLowerCase();

            for (var i = 0; i < el.options.length; i++) {
                if (el.options[i].value.toLowerCase() === wanted) {
                    el.value = el.options[i].value;
                    el.dispatchEvent(new Event('change', { bubbles: true }));

                    return 'filled';
                }
            }

            return 'unknown';
        }

        el.value = value;
        el.dispatchEvent(new Event('change', { bubbles: true }));

        return 'filled';
    }

    async function apply(data, overwrite) {
        var filled = [];
        var kept = [];
        var unknown = [];

        // What the card held before this run. "Already filled" has to mean filled by
        // the user, not filled a moment ago by this same run: writing the post code
        // rewrites the town, and judged against the live value that town would then
        // look like something of the user's that must be left alone.
        var before = {};

        MAPPING.forEach(function (entry) {
            var el = document.getElementById(entry.id);
            before[entry.id] = el ? el.value.trim() : '';
        });

        // In order, one at a time: the fields are not independent of each other.
        for (var i = 0; i < MAPPING.length; i++) {
            var entry = MAPPING[i];
            var el = document.getElementById(entry.id);

            if (!el) {
                continue;
            }

            var value = text(data[entry.key]).trim();

            if (value === '') {
                continue;
            }

            if (!overwrite && before[entry.id] !== '' && before[entry.id] !== value) {
                kept.push(entry.label);

                continue;
            }

            if (el.value.trim() === value) {
                continue;
            }

            if (await writeField(el, value) === 'filled') {
                filled.push(entry.label);
            } else {
                unknown.push(entry.label + ' (' + value + ')');
            }
        }

        // "Ponecháno beze změny" has to be true when the run ends, not just when the
        // decision was made. Writing one field can rewrite another - a post code
        // carries its town - so anything we promised to leave alone is put back.
        kept.forEach(function (label) {
            var entry = MAPPING.find(function (m) { return m.label === label; });
            var el = entry ? document.getElementById(entry.id) : null;

            if (el && el.value.trim() !== before[entry.id]) {
                el.value = before[entry.id];
                el.dispatchEvent(new Event('change', { bubbles: true }));
            }
        });

        return { filled: filled, kept: kept, unknown: unknown };
    }

    function init() {
        var button = document.getElementById('aresLookupBtn');

        if (!button) {
            return;
        }

        var icoInput = document.getElementById('RegistrationNo');
        var errorBox = document.getElementById('aresLookupError');
        var noteBox = document.getElementById('aresLookupNote');
        var overwriteBtn = document.getElementById('aresOverwriteBtn');
        var lastData = null;

        function clearMessages() {
            [errorBox, noteBox].forEach(function (box) {
                if (box) {
                    box.classList.add('d-none');
                    box.textContent = '';
                }
            });

            if (overwriteBtn) {
                overwriteBtn.classList.add('d-none');
            }
        }

        function show(box, message) {
            if (!box) {
                return;
            }

            box.textContent = message;
            box.classList.remove('d-none');
        }

        function report(outcome) {
            var parts = [];

            if (outcome.filled.length > 0) {
                parts.push('Doplněno z ARES: ' + outcome.filled.join(', ') + '.');
            }

            if (outcome.unknown.length > 0) {
                parts.push('Hodnota není v číselníku CARDIS: ' + outcome.unknown.join(', ') + '.');
            }

            if (outcome.kept.length > 0) {
                parts.push('Ponecháno beze změny, už bylo vyplněné: ' + outcome.kept.join(', ') + '.');

                if (overwriteBtn) {
                    overwriteBtn.classList.remove('d-none');
                }
            }

            if (parts.length === 0) {
                parts.push('Údaje z ARES se shodují s tím, co je na kartě.');
            }

            show(noteBox, parts.join(' '));
        }

        async function load() {
            clearMessages();

            var ico = icoInput ? icoInput.value.trim() : '';

            if (ico === '') {
                show(errorBox, 'Zadejte IČO.');

                return;
            }

            button.disabled = true;
            var originalText = button.textContent;
            button.textContent = 'Načítám…';

            var data = null;
            var serverError = null;

            try {
                var response = await fetch('/Ares/Lookup?ico=' + encodeURIComponent(ico), {
                    headers: { 'Accept': 'application/json' },
                    credentials: 'same-origin'
                });

                var payload = null;

                try {
                    payload = await response.json();
                } catch (parseError) {
                    // Not JSON: the session timed out and we were handed the login page,
                    // or something upstream broke. Either way it is not an answer.
                    serverError = response.status === 401 || response.status === 403 || response.redirected
                        ? 'Přihlášení vypršelo, načtěte stránku znovu.'
                        : 'Ze serveru přišla odpověď, které karta nerozumí (HTTP ' + response.status + ').';
                }

                if (serverError === null) {
                    if (response.ok) {
                        data = payload;
                    } else {
                        serverError = payload && payload.error
                            ? payload.error
                            : 'Dotaz do ARES selhal (HTTP ' + response.status + ').';
                    }
                }
            } catch (networkError) {
                serverError = 'Server CARDIS neodpovídá, zkontrolujte připojení.';
            } finally {
                button.disabled = false;
                button.textContent = originalText;
            }

            if (serverError !== null) {
                show(errorBox, serverError);

                return;
            }

            lastData = data;

            // Writing the fields is kept apart from fetching them on purpose: a field
            // this card does not have the way the mapping expects is a fault in CARDIS,
            // and saying "nepodařilo se načíst" about it sends the user to look at the
            // register, which answered perfectly.
            try {
                report(await apply(data, false));
            } catch (writeError) {
                show(errorBox, 'Údaje z ARES dorazily, ale nepodařilo se je zapsat do karty: '
                    + writeError.message);
                throw writeError;
            }
        }

        button.addEventListener('click', load);

        if (overwriteBtn) {
            overwriteBtn.addEventListener('click', async function () {
                if (lastData === null) {
                    return;
                }

                clearMessages();

                try {
                    report(await apply(lastData, true));
                } catch (writeError) {
                    show(errorBox, 'Nepodařilo se zapsat údaje do karty: ' + writeError.message);
                    throw writeError;
                }
            });
        }
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', init);
    } else {
        init();
    }
})();
