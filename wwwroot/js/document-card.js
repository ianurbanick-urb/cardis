// The document card's frame: the menu rail, the collapsing panels, and the lines.
//
// Three jobs, one file, because they share the same two habits: remember a choice in
// localStorage inside try/catch (private mode and a full quota both throw, and a menu that
// cannot be remembered must still open), and never let a failure here stop the page - every
// piece below degrades to what the server rendered.
//
// The lines are posted with fetch and the server answers with the table re-rendered
// (_DocumentLines), so adding a row does not reload the page, the sticky header stays put
// and the scroll position never jumps. The same forms post normally without JavaScript:
// they carry real action attributes and the server redirects as it always did.
(function () {
    'use strict';

    var NAV_KEY = 'cardis.nav.width';
    var PANEL_KEY = 'cardis.panel.';
    var SCROLL_KEY = 'cardis.scroll.';

    // ---------------------------------------------------------------- storage

    function remember(key, value) {
        try {
            window.localStorage.setItem(key, value);
        } catch (e) {
            // Nothing to do: the choice applies to this page and is simply not kept.
        }
    }

    function recall(key) {
        try {
            return window.localStorage.getItem(key);
        } catch (e) {
            return null;
        }
    }

    // ---------------------------------------------------------------- the menu

    function initNav() {
        var shell = document.querySelector('.cardis-shell');

        if (!shell) {
            return;
        }

        // Rendered full, so a page without this script shows the menu it always did.
        var mode = recall(NAV_KEY) === 'rail' ? 'rail' : 'full';

        function apply(next) {
            mode = next;
            shell.dataset.nav = next;

            var toggle = document.querySelector('[data-nav-toggle]');

            if (toggle) {
                var railed = next === 'rail';

                toggle.setAttribute('aria-label', railed ? 'Rozbalit menu' : 'Sbalit menu');

                var text = toggle.querySelector('[data-nav-toggle-text]');

                if (text) {
                    text.textContent = railed ? 'Rozbalit menu' : 'Sbalit menu';
                }
            }
        }

        apply(mode);

        document.addEventListener('click', function (event) {
            var toggle = event.target.closest('[data-nav-toggle]');

            if (toggle) {
                apply(mode === 'rail' ? 'full' : 'rail');
                remember(NAV_KEY, mode);
                return;
            }

            // Hovering opens a group in the rail; pressing its icon is the way in for a
            // keyboard or a touch screen, which have no hover to offer.
            var groupToggle = event.target.closest('[data-nav-group-toggle]');

            if (groupToggle) {
                var open = groupToggle.getAttribute('aria-expanded') === 'true';

                document.querySelectorAll('[data-nav-group-toggle]').forEach(function (other) {
                    other.setAttribute('aria-expanded', 'false');
                });

                groupToggle.setAttribute('aria-expanded', open ? 'false' : 'true');
                return;
            }

            document.querySelectorAll('[data-nav-group-toggle][aria-expanded="true"]')
                .forEach(function (other) { other.setAttribute('aria-expanded', 'false'); });
        });

        document.addEventListener('keydown', function (event) {
            if (event.key !== 'Escape') {
                return;
            }

            document.querySelectorAll('[data-nav-group-toggle][aria-expanded="true"]')
                .forEach(function (other) { other.setAttribute('aria-expanded', 'false'); });
        });
    }

    // -------------------------------------------------------------- the panels

    function initPanels() {
        document.querySelectorAll('[data-panel-key]').forEach(function (panel) {
            var key = PANEL_KEY + panel.dataset.panelKey;
            var toggle = panel.querySelector('[data-panel-toggle]');

            function apply(collapsed) {
                panel.dataset.panelCollapsed = collapsed ? '1' : '0';

                if (!toggle) {
                    return;
                }

                toggle.setAttribute('aria-expanded', collapsed ? 'false' : 'true');

                var icon = toggle.querySelector('i');
                var text = toggle.querySelector('[data-panel-toggle-text]');

                if (icon) {
                    icon.className = collapsed ? 'bi bi-chevron-down' : 'bi bi-chevron-up';
                }

                if (text) {
                    text.textContent = collapsed ? 'Rozbalit' : 'Sbalit';
                }
            }

            // What was remembered wins; a panel nobody has touched yet opens or closes as
            // the card asked for.
            var saved = recall(key);

            apply(saved === null
                ? panel.dataset.panelDefaultCollapsed === '1'
                : saved === '1');

            if (toggle) {
                toggle.addEventListener('click', function () {
                    var collapsed = panel.dataset.panelCollapsed !== '1';

                    apply(collapsed);
                    remember(key, collapsed ? '1' : '0');
                });
            }
        });
    }

    // ------------------------------------------------- scroll across a reload

    // Posting the document itself (Účtovat, Convert) really does reload the page. The
    // position is put back afterwards so the user is not returned to the top of a long
    // document they were working at the bottom of.
    function initScroll() {
        var key = SCROLL_KEY + window.location.pathname + window.location.search;

        // Two scrollers, and which one the user was in depends on the window: in the
        // application frame the page itself does not scroll at all and the rows do, so both
        // are remembered and both are put back.
        function rows() {
            return document.querySelector('.cardis-table-scroll');
        }

        try {
            var saved = window.sessionStorage.getItem(key);

            if (saved) {
                window.sessionStorage.removeItem(key);

                var parts = saved.split(',');

                window.requestAnimationFrame(function () {
                    window.scrollTo(0, parseInt(parts[0], 10) || 0);

                    var box = rows();

                    if (box) {
                        box.scrollTop = parseInt(parts[1], 10) || 0;
                    }
                });
            }
        } catch (e) {
            // No restore; the page simply opens at the top.
        }

        function remember() {
            try {
                var box = rows();

                window.sessionStorage.setItem(
                    key, window.scrollY + ',' + (box ? box.scrollTop : 0));
            } catch (e) {
                // Then it is not remembered. Nothing else depends on it.
            }
        }

        // Both ways out of the page: posting a form, and following a link such as Účtovat,
        // which is where a card most often leaves and comes back.
        window.addEventListener('submit', remember, true);
        window.addEventListener('pagehide', remember);
    }

    // -------------------------------------------------------------- the lines

    function initLines() {
        var host = document.querySelector('[data-lines-host]');

        if (!host) {
            return;
        }

        var messages = document.querySelector('[data-lines-messages]');
        var confirmBox = document.querySelector('[data-lines-confirm]');

        // printShipmentNo is optional: Vydat's own notice is the only one that ever carries
        // it. The link is built as its own node, never by writing the number into markup, so
        // nothing a shipment number could contain - it comes from a No. Series, never from a
        // user - needs escaping in the first place.
        function say(kind, text, printShipmentNo) {
            if (!messages) {
                return;
            }

            messages.innerHTML = '';

            if (!text) {
                return;
            }

            var box = document.createElement('div');

            box.className = 'cardis-line-message cardis-line-message-' + kind;
            box.appendChild(document.createTextNode(text));
            box.setAttribute('data-test', 'line-message');

            if (printShipmentNo) {
                var shipForm = document.querySelector('[data-ship-form]');
                var base = shipForm ? shipForm.dataset.printUrl : null;

                if (base) {
                    var link = document.createElement('a');

                    link.href = base + '?no=' + encodeURIComponent(printShipmentNo);
                    link.target = '_blank';
                    link.rel = 'noopener';
                    link.className = 'cardis-line-message-action';
                    link.textContent = 'Tisk';
                    link.setAttribute('data-test', 'print-shipment-notice');
                    box.appendChild(link);
                }
            }

            messages.appendChild(box);
        }

        // Asked on the page rather than with window.confirm: a modal dialog blocks the
        // browser outright, and the question is more useful next to the rows it is about.
        function ask(question, onYes) {
            if (!confirmBox) {
                onYes();
                return;
            }

            confirmBox.innerHTML = '';
            confirmBox.hidden = false;

            var text = document.createElement('span');

            text.textContent = question;

            var actions = document.createElement('span');

            actions.className = 'cardis-confirm-actions';

            var yes = document.createElement('button');

            yes.type = 'button';
            yes.className = 'btn btn-sm btn-success';
            yes.textContent = 'Potvrdit';
            yes.setAttribute('data-test', 'confirm-yes');

            var no = document.createElement('button');

            no.type = 'button';
            no.className = 'btn btn-sm btn-outline-secondary';
            no.textContent = 'Zrušit';
            no.setAttribute('data-test', 'confirm-no');

            function close() {
                confirmBox.hidden = true;
                confirmBox.innerHTML = '';
            }

            yes.addEventListener('click', function () { close(); onYes(); });
            no.addEventListener('click', close);

            actions.appendChild(yes);
            actions.appendChild(no);
            confirmBox.appendChild(text);
            confirmBox.appendChild(actions);
            yes.focus();
        }

        function totals(amount, inclVat) {
            document.querySelectorAll('[data-total="amount"]').forEach(function (element) {
                element.textContent = amount === null || amount === undefined ? '' : amount;
            });

            document.querySelectorAll('[data-total="amountInclVat"]').forEach(function (element) {
                element.textContent = inclVat === null || inclVat === undefined ? '' : inclVat;
            });
        }

        // The status chip beside the title (see _DocumentTitleBar's [data-doc-status]) is
        // text and a CSS class, not markup worth asking the server to render - Vydat is the
        // only action that can move it, and only this far along is that known.
        function swapStatus(text, variant) {
            // undefined means this answer says nothing about the status - most actions
            // don't move it - so the chip already on the page is left exactly as it is.
            // null or '' is the server actually saying there is none, which does clear it.
            if (text === undefined) {
                return;
            }

            var host = document.querySelector('[data-doc-status]');

            if (!host) {
                return;
            }

            host.innerHTML = '';

            if (!text) {
                return;
            }

            var chip = document.createElement('span');

            chip.className = 'cardis-chip cardis-chip-' + variant;
            chip.setAttribute('data-test', 'document-status');
            chip.textContent = text;
            host.appendChild(chip);
        }

        // Vydat's own label never changes with the tick boxes - only shipping something
        // moves it - so it is written once from the server's counts and left alone until the
        // next answer, unlike [data-scope-label] which retitle() redraws on every tick.
        function swapShipAvailability(available, outstanding) {
            if (available === undefined || outstanding === undefined) {
                return;
            }

            var button = document.querySelector('[data-ship-main]');

            if (!button) {
                return;
            }

            button.dataset.shipAvailable = available;
            button.dataset.shipTotal = outstanding;
            button.textContent = 'Vydat (dostupné: ' + available + ' z ' + outstanding + ' řádků)';
        }

        // The table that came back from the server replaces the one on the page, and the
        // two scripts that wire fields up are asked to look at it - a lookup or a defaults
        // hook in fresh markup has nobody listening until they do.
        // The action bar can change with the rows: cancelling the last reservation is what
        // makes Smazat possible again. The server sends it back redrawn, so the card never
        // has to work out for itself what is allowed now.
        function swapActions(html) {
            var list = document.querySelector('[data-doc-action-list]');

            if (list && typeof html === 'string') {
                list.innerHTML = html;
            }
        }

        function swap(html) {
            // The table is replaced whole, and with it the box that was scrolled - so
            // deleting row 20 would otherwise jump the user back to row 1.
            var was = host.querySelector('.cardis-table-scroll');
            var at = was ? was.scrollTop : 0;

            host.innerHTML = html;

            var now = host.querySelector('.cardis-table-scroll');

            if (now) {
                now.scrollTop = at;
            }

            if (window.CardisLookup && window.CardisLookup.init) {
                window.CardisLookup.init(host);
            }

            if (window.CardisDocumentDefaults && window.CardisDocumentDefaults.init) {
                window.CardisDocumentDefaults.init(host);
            }

            retitle();
            typeChanged();
        }

        function flushHeader() {
            // AddLine reads the stored header - its general group decides the VAT rate - so
            // whatever is still pending above has to be in the database first.
            if (window.cardisDocumentAutosave && window.cardisDocumentAutosave.isActive) {
                return window.cardisDocumentAutosave.flush();
            }

            return Promise.resolve(true);
        }

        function post(form, extra) {
            var body = new FormData(form);

            if (extra) {
                Object.keys(extra).forEach(function (key) { body.append(key, extra[key]); });
            }

            return fetch(form.action, {
                method: 'POST',
                body: body,
                headers: { 'X-Requested-With': 'fetch' },
                credentials: 'same-origin'
            }).then(function (response) {
                return response.json()
                    .catch(function () {
                        return { ok: false, error: 'Akci se nepodařilo provést.' };
                    })
                    .then(function (data) {
                        // A refusal the server answers with HTML - the 403 page, a session
                        // that timed out - is not a JSON answer, and reporting it as "the
                        // action failed" would hide which of the two happened.
                        if (!response.ok && !data.error) {
                            data.error = response.status === 403
                                ? 'K této akci nemáte oprávnění.'
                                : 'Akci se nepodařilo provést.';
                        }

                        return data;
                    });
            });
        }

        function report(data) {
            if (data.error) {
                say('error', data.error);
            } else if (data.warning) {
                say('warning', data.warning);
            } else if (data.notice) {
                say('info', data.notice, data.noticeShipmentNo);
            } else {
                say('info', null);
            }
        }

        // One flag per form, so a second press - or a double click - does nothing until the
        // first answer is in. The server is idempotent on its own, this only keeps the user
        // from being told the same thing twice.
        function busy(form, value) {
            if (value) {
                form.dataset.busy = '1';
            } else {
                delete form.dataset.busy;
            }

            form.querySelectorAll('button[type="submit"]').forEach(function (button) {
                button.disabled = value;
            });

            document.querySelectorAll('button[form="' + form.id + '"]').forEach(function (button) {
                button.disabled = value;
            });
        }

        function run(form, extra, onDone) {
            if (form.dataset.busy === '1') {
                return;
            }

            busy(form, true);

            flushHeader().then(function (saved) {
                if (!saved) {
                    busy(form, false);
                    say('error', 'Hlavička se neuložila, řádek se proto neposlal.');
                    return;
                }

                return post(form, extra).then(function (data) {
                    busy(form, false);
                    report(data);

                    if (data.ok && typeof data.html === 'string') {
                        swap(data.html);
                    }

                    if (data.ok) {
                        swapActions(data.actionsHtml);
                    }

                    // Reserving answers with its own account of what it did, per line. It
                    // goes above the rows it is about, where the card puts it after a full
                    // reload too.
                    var summaryHost = document.querySelector('[data-lines-summary]');

                    if (summaryHost) {
                        summaryHost.innerHTML = typeof data.summaryHtml === 'string'
                            ? data.summaryHtml
                            : '';
                    }

                    totals(data.amount, data.amountInclVat);

                    if (data.ok) {
                        swapStatus(data.statusText, data.statusVariant);
                        swapShipAvailability(data.shipAvailable, data.shipOutstanding);
                    }

                    if (onDone) {
                        onDone(data);
                    }
                });
            }).catch(function () {
                busy(form, false);
                say('error', 'Akci se nepodařilo provést.');
            });
        }

        // ---- adding a row

        function focusNewNo() {
            var input = host.querySelector('#addLineRow .line-no-input:not([disabled])')
                || host.querySelector('#addLineRow input:not([disabled])');

            if (input) {
                input.focus();
            }

            // The row just added is at the bottom of a table that scrolls inside itself, so
            // without this the typist would be filling in a row they cannot see. Harmless
            // where the table does not scroll: there is nothing to move.
            var box = host.querySelector('.cardis-table-scroll');

            if (box) {
                box.scrollTop = box.scrollHeight;
            }
        }

        // ---- the insert row's No. field follows the chosen type

        function typeChanged() {
            var select = host.querySelector('#lineType');
            var placeholder = host.querySelector('#lineNoPlaceholder');

            if (!select) {
                return;
            }

            var any = false;

            host.querySelectorAll('.line-no-input').forEach(function (input) {
                // Each No. field sits inside a lookup wrapper, so showing and hiding has to
                // move the whole thing - magnifier and all - not just the input.
                var box = input.closest('.lookup') || input;
                var matches = input.dataset.type === select.value;

                box.hidden = !matches;
                input.hidden = !matches;
                input.disabled = !matches;

                if (matches) {
                    any = true;
                }
            });

            if (placeholder) {
                placeholder.hidden = any;
            }
        }

        // ---- ticks and the labels that count them

        function ticked() {
            return Array.prototype.filter.call(
                host.querySelectorAll('[data-reserve-line]'),
                function (box) { return box.checked; }).length;
        }

        function countLines(n) {
            if (n === 1) {
                return '1 řádek';
            }

            return n < 5 ? n + ' řádky' : n + ' řádků';
        }

        function countPicked(n) {
            if (n === 1) {
                return '1 označený';
            }

            return n < 5 ? n + ' označené' : n + ' označených';
        }

        function retitle() {
            var count = ticked();
            var boxes = host.querySelectorAll('[data-reserve-line]');
            var lines = host.querySelector('[data-lines]');
            var all = lines ? parseInt(lines.dataset.selectable, 10) || 0 : 0;

            // No ticks means every line, and a button has to say which before it is pressed:
            // "Rezervovat" alone does not tell you how much it is about to do.
            document.querySelectorAll('[data-scope-label]').forEach(function (button) {
                var verb = button.dataset.scopeLabel;

                button.textContent = count > 0
                    ? verb + ' (' + countPicked(count) + ')'
                    : verb + ' (všechny: ' + all + ')';
            });

            var master = host.querySelector('[data-reserve-all]');

            if (master) {
                master.checked = count > 0 && count === boxes.length;
                master.indeterminate = count > 0 && count < boxes.length;
            }

            // Vydat vybrané always says exactly how many are ticked, 0 included - unlike
            // [data-scope-label] it never falls back to "all", because picking it with
            // nothing ticked is "ship nothing", not "ship everything". document-wide, like
            // [data-scope-label] above: the button lives in the toolbar above the table,
            // which is outside host ([data-lines-host] wraps only the table itself).
            var shipSelected = document.querySelector('[data-ship-selected-label]');

            if (shipSelected) {
                shipSelected.textContent = 'Vydat vybrané (' + count + ')';
            }
        }

        // ---- Vydat: every checked [data-reserve-line], read off the page rather than
        // through a form - the boxes already belong to reserveForm (one checkbox cannot
        // carry two form="" attributes), so shipForm collects them itself.
        function tickedLineNos() {
            return Array.prototype.map.call(
                host.querySelectorAll('[data-reserve-line]:checked'),
                function (box) { return box.value; });
        }

        function lineWord(n) {
            return n === 1 ? 'řádek' : n < 5 ? 'řádky' : 'řádků';
        }

        // Vydat cannot reuse run()'s own ask-then-run: the confirmation has to say what the
        // plan actually is (count, quantity, why a line was left out), and that is only
        // known after asking the server, not before. PreviewShip writes nothing and locks
        // nothing, so asking twice - once to show the plan, once more inside run() to post it
        // - costs nothing but a round trip, and keeps the browser from ever trusting a plan
        // it built itself.
        function previewAndConfirmShip(form, mode, lineNos) {
            if (form.dataset.busy === '1') {
                return;
            }

            busy(form, true);

            var body = new FormData();
            var noField = form.querySelector('[name="no"]');

            body.append('no', noField ? noField.value : '');
            body.append('mode', mode);
            lineNos.forEach(function (n) { body.append('lineNos', n); });

            var token = form.querySelector('input[name="__RequestVerificationToken"]');

            if (token) {
                body.append('__RequestVerificationToken', token.value);
            }

            fetch(form.dataset.previewUrl, {
                method: 'POST',
                body: body,
                headers: { 'X-Requested-With': 'fetch' },
                credentials: 'same-origin'
            }).then(function (response) {
                return response.json().catch(function () {
                    return { ok: false, error: 'Náhled výdeje se nepodařilo získat.' };
                });
            }).then(function (data) {
                busy(form, false);

                if (!data.ok) {
                    say('error', data.error || 'Náhled výdeje se nepodařilo získat.');
                    return;
                }

                if (data.lineCount === 0) {
                    say('info', data.skipped && data.skipped.length
                        ? 'Nic k vydání - vše bylo přeskočeno.'
                        : 'Nic k vydání.');
                    return;
                }

                var question = 'Vydat ' + data.lineCount + ' ' + lineWord(data.lineCount)
                    + ', celkem ' + data.totalQty + '.';

                if (data.skipped && data.skipped.length) {
                    question += ' Přeskočeno: ' + data.skipped.map(function (s) {
                        return 'řádek ' + s.lineNo + ' (' + s.reason + ')';
                    }).join('; ') + '.';
                }

                ask(question, function () {
                    run(form, { mode: mode, lineNos: lineNos.join(',') }, null);
                });
            }).catch(function () {
                busy(form, false);
                say('error', 'Náhled výdeje se nepodařilo získat.');
            });
        }

        // ---- one place for every click and change inside the table

        host.addEventListener('change', function (event) {
            var target = event.target;

            if (target.matches('#lineType')) {
                typeChanged();
                return;
            }

            if (target.matches('[data-reserve-line], [data-reserve-all]')) {
                if (target.matches('[data-reserve-all]')) {
                    host.querySelectorAll('[data-reserve-line]').forEach(function (box) {
                        box.checked = target.checked;
                    });
                }

                retitle();
                return;
            }

            // A changed cell saves itself. The answer carries the figures the server owns -
            // the line's amount, the document's totals, the cover - so the row is brought
            // up to date without re-rendering the table under the user's cursor.
            //
            // The cell may be in the row or in the detail row below it, and both carry the
            // line number; the figures are always put back on the row itself.
            var owner = target.closest('[data-line-no]');

            if (!owner || !target.name) {
                return;
            }

            var row = rowOf(owner.dataset.lineNo);
            var form = document.getElementById('line-form-' + owner.dataset.lineNo);

            if (row && form) {
                saveRow(form, row, target);
            }
        });

        function rowOf(lineNo) {
            return host.querySelector('tr.cardis-line[data-line-no="' + lineNo + '"]');
        }

        function saveRow(form, row, field) {
            if (form.dataset.busy === '1') {
                return;
            }

            busy(form, true);

            // Each cell points at the row's form, so FormData(form) already collects them
            // all: the row posts as a whole and a value somebody fixed on the way does not
            // get left behind.
            post(form, null).then(function (data) {
                busy(form, false);
                report(data);

                var cell = field && field.classList && field.tagName !== 'TR' ? field : null;

                if (!data.ok) {
                    if (cell) {
                        cell.classList.add('is-invalid');
                    }

                    return;
                }

                if (cell) {
                    cell.classList.remove('is-invalid');
                    cell.classList.add('is-saved');
                    window.setTimeout(function () { cell.classList.remove('is-saved'); }, 1200);
                }

                var amountCell = row.querySelector('[data-test^="line-amount-"]');

                if (amountCell && data.lineAmount !== undefined) {
                    amountCell.textContent = data.lineAmount === null ? '' : data.lineAmount;
                }

                if (data.coverHtml !== undefined) {
                    var coverCell = row.querySelector('.cardis-col-cover');

                    if (coverCell) {
                        coverCell.innerHTML = data.coverHtml;
                    }
                }

                // What the server normalised - a location code typed in the wrong case, a
                // quantity it rounded - goes back into the cells, except the one still being
                // typed in, so the cursor is left alone.
                if (data.fields) {
                    Object.keys(data.fields).forEach(function (name) {
                        var input = row.querySelector('[name="' + name + '"]');

                        if (input && input !== document.activeElement) {
                            input.value = data.fields[name] === null ? '' : data.fields[name];
                        }
                    });
                }

                totals(data.amount, data.amountInclVat);
            }).catch(function () {
                busy(form, false);
                say('error', 'Řádek se nepodařilo uložit.');
            });
        }

        host.addEventListener('click', function (event) {
            var expander = event.target.closest('[data-line-expand]');

            if (!expander) {
                return;
            }

            var row = expander.closest('[data-line-no]');
            var detail = host.querySelector('[data-line-detail="' + row.dataset.lineNo + '"]');
            var open = expander.getAttribute('aria-expanded') === 'true';

            expander.setAttribute('aria-expanded', open ? 'false' : 'true');

            if (detail) {
                detail.hidden = open;
            }
        });

        // Enter anywhere in the insert row adds the line; the browser would submit the form
        // on its own, and this is the same submit, caught below like every other.
        host.addEventListener('keydown', function (event) {
            if (event.key !== 'Enter') {
                return;
            }

            var inNew = event.target.closest('#addLineRow');

            if (!inNew) {
                return;
            }

            // A lookup's open suggestion list answers Enter itself - picking a row is not
            // adding a line - so the keystroke is left to it. The list is always in the
            // page; what matters is whether it is showing.
            var group = event.target.closest('[data-lookup]');
            var suggestions = group ? group.querySelector('.lookup-suggestions') : null;

            if (suggestions && !suggestions.hidden) {
                return;
            }

            event.preventDefault();

            var addForm = document.getElementById('addLineForm');

            if (addForm) {
                addForm.requestSubmit
                    ? addForm.requestSubmit()
                    : addForm.dispatchEvent(new Event('submit', { cancelable: true, bubbles: true }));
            }
        });

        // ---- every form of the lines panel, caught in one place
        //
        // On the capture phase, so this runs before the delegated data-confirm listener in
        // site.js: that one asks with window.confirm unless the event is already cancelled,
        // and the panel asks its own question on the page instead.

        document.addEventListener('submit', function (event) {
            var form = event.target;

            if (!form || !form.dataset) {
                return;
            }

            var isAdd = form.dataset.addLine !== undefined;
            var isUpdate = form.dataset.lineForm !== undefined;
            var isDelete = form.dataset.lineDelete !== undefined;
            var isReserve = form.dataset.reserveForm !== undefined;
            var isShip = form.dataset.shipForm !== undefined;

            if (!isAdd && !isUpdate && !isDelete && !isReserve && !isShip) {
                return;
            }

            event.preventDefault();

            if (isShip) {
                var shipOption = event.submitter;
                var shipMode = shipOption ? shipOption.value : 'All';
                var shipLineNos = shipMode === 'Selected' ? tickedLineNos() : [];

                previewAndConfirmShip(form, shipMode, shipLineNos);

                return;
            }

            if (isAdd) {
                run(form, null, function (data) {
                    if (data.ok) {
                        focusNewNo();
                    }
                });

                return;
            }

            if (isUpdate) {
                var updated = rowOf(form.dataset.lineForm);

                if (updated) {
                    saveRow(form, updated, updated);
                }

                return;
            }

            if (isDelete) {
                ask(form.dataset.confirm || 'Smazat řádek?', function () {
                    run(form, null, null);
                });

                return;
            }

            // Reserving: the option the user picked is the submitter, and its value has to
            // travel with the request - a plain FormData(form) would not carry it, because
            // the buttons live in the menu, not in the form.
            var option = event.submitter;
            var mode = option ? option.value : '';
            var label = option ? (option.dataset.optionLabel || option.value) : 'Rezervovat';
            var scope = ticked() || (host.querySelector('[data-lines]')
                ? parseInt(host.querySelector('[data-lines]').dataset.selectable, 10) || 0
                : 0);

            // The ticked rows ride along on their own: a checkbox carrying form="reserveForm"
            // is part of that form wherever it sits in the page, so FormData collects them
            // out of the table without anything being copied across by hand.
            ask(label + ': ' + countLines(scope) + '. Pokračovat?', function () {
                run(form, { mode: mode }, null);
            });
        }, true);

        retitle();
        typeChanged();
    }

    // The title carries the partner's name, and the lookup writes that name into a field
    // further down the card - so the title has to follow it, or picking a customer would
    // leave "zákazník nevybrán" standing above their own order until the next page load.
    function initTitle() {
        var title = document.querySelector('[data-doc-title]');
        var name = document.querySelector('[data-doc-party-name]');

        if (!title || !name) {
            return;
        }

        function retitleDoc() {
            var party = (name.value || '').trim() || title.dataset.partyMissing;

            title.textContent = title.dataset.caption + ' ' + title.dataset.documentNo
                + ' – ' + party;
        }

        // lookup.js announces the description it writes with both events, so filling the
        // customer in reaches the title the same way typing a name there would.
        name.addEventListener('change', retitleDoc);
        name.addEventListener('input', retitleDoc);
    }

    // Where the sticky pieces have to stop. The top bar and the title bar are both in the
    // page's own frame and both can change height - the title wraps in a narrow window - so
    // they are measured rather than guessed, and the stylesheet reads the result.
    function initSticky() {
        var titlebar = document.querySelector('[data-doc-titlebar]');

        if (!titlebar) {
            return;
        }

        var topbar = document.querySelector('.cardis-topbar');

        function measure() {
            var root = document.documentElement;

            if (topbar) {
                root.style.setProperty('--cardis-topbar-h', topbar.offsetHeight + 'px');
            }

            root.style.setProperty('--cardis-titlebar-h', titlebar.offsetHeight + 'px');
        }

        measure();
        window.addEventListener('resize', measure);
    }

    // A Tisk link that also puts away the panel it sits in - the shipment or reservation
    // summary above the rows. Document-wide rather than scoped to the lines host: both panels
    // (data-lines-summary) sit beside it, not inside it. The link's own target="_blank" still
    // opens the print page normally; this only hides what is left behind on the card, with no
    // request of its own - a reload already drops the panel once the Ship or Reserve answer
    // is no longer the newest thing TempData is holding.
    function initDismissCards() {
        document.addEventListener('click', function (event) {
            var trigger = event.target.closest('[data-dismiss-card]');

            if (!trigger) {
                return;
            }

            var card = trigger.closest('.card');

            if (card) {
                card.hidden = true;
            }
        });
    }

    function start() {
        initNav();
        initSticky();
        initPanels();
        initScroll();
        initLines();
        initTitle();
        initDismissCards();
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', start);
    } else {
        start();
    }
})();
