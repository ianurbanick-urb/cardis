// The one behaviour behind every <lookup> field: suggestions as you type, a search window
// behind F4 or the magnifier, and a check on leaving the field that the code exists.
//
// Nothing here knows which table it is driving. The element carries its lookup's key, how
// much must be typed before suggesting, and any narrowing the page imposes; the server
// answers all of it from /Lookup/Search.
(function () {
    'use strict';

    var DEBOUNCE_MS = 200;
    var SUGGESTION_LIMIT = 10;
    var PAGE_SIZE = 50;

    var modal = null;

    function text(value) {
        return value === null || value === undefined ? '' : String(value);
    }

    function formatNumber(value) {
        if (value === null || value === undefined) {
            return '';
        }

        return Number(value).toLocaleString('cs-CZ', { maximumFractionDigits: 2 });
    }

    function cellOf(row, field) {
        if (field === 'number') {
            return formatNumber(row.number);
        }

        return text(row[field.toLowerCase()]);
    }

    // The two parameters a card adds when it sends someone back to the document it came
    // from. They are an instruction carried out once, so they are taken out of the address
    // as soon as they have been: a reload must not pick the customer a second time, and the
    // address a user bookmarks or copies should be the document's own.
    var RETURN_FIELD = 'lookupField';
    var RETURN_VALUE = 'lookupValue';

    function stripReturn(url) {
        var parts = String(url).split('?');

        if (parts.length < 2) {
            return url;
        }

        var kept = new URLSearchParams(parts[1]);
        kept.delete(RETURN_FIELD);
        kept.delete(RETURN_VALUE);

        var query = kept.toString();

        return query.length > 0 ? parts[0] + '?' + query : parts[0];
    }

    /// Finds an input by its name without building a selector out of it: the name arrives
    /// in a query string, and a selector interpolated from one is a selector a visitor
    /// writes.
    function inputNamed(name) {
        var found = null;

        document.querySelectorAll('input[name], select[name]').forEach(function (element) {
            if (!found && element.name === name) {
                found = element;
            }
        });

        return found;
    }

    function search(entity, query, skip, take, filter, scope) {
        var url = '/Lookup/Search?entity=' + encodeURIComponent(entity)
            + '&q=' + encodeURIComponent(query || '')
            + '&skip=' + skip + '&take=' + take;

        if (filter) {
            url += '&filter=' + encodeURIComponent(filter);
        }

        if (scope) {
            url += '&scope=' + encodeURIComponent(scope);
        }

        return fetch(url, { headers: { 'Accept': 'application/json' }, credentials: 'same-origin' })
            .then(function (response) {
                if (!response.ok) {
                    throw new Error('Lookup ' + entity + ' selhal: ' + response.status);
                }

                return response.json();
            });
    }

    // The antiforgery token every page carries (the sign-out form has one), so a POST
    // from here is no weaker than one from a form.
    function antiforgeryToken() {
        var field = document.querySelector('input[name="__RequestVerificationToken"]');

        return field ? field.value : '';
    }

    function post(url, values) {
        var body = new URLSearchParams(values);
        body.set('__RequestVerificationToken', antiforgeryToken());

        return fetch(url, {
            method: 'POST',
            credentials: 'same-origin',
            headers: {
                'Content-Type': 'application/x-www-form-urlencoded',
                'Accept': 'application/json'
            },
            body: body.toString()
        }).then(function (response) {
            if (!response.ok) {
                throw new Error('POST ' + url + ' selhalo: ' + response.status);
            }

            return response.json();
        });
    }

    // A line of feedback that is not an error: an item was created, and the stock list
    // just gained a row. Shown above the field and taken away on its own.
    function notice(group, message, variant) {
        if (!message) {
            return;
        }

        var host = group.closest('form') || group.parentNode;
        var node = host.querySelector('.lookup-notice');

        if (!node) {
            node = document.createElement('div');
            node.className = 'lookup-notice alert py-1 px-2 mt-1 mb-0 small';
            host.appendChild(node);
        }

        node.className = 'lookup-notice alert py-1 px-2 mt-1 mb-0 small alert-'
            + (variant || 'info');
        node.textContent = message;

        window.clearTimeout(node.dataset.timer);
        node.dataset.timer = window.setTimeout(function () {
            node.remove();
        }, 8000);
    }

    // ---------------------------------------------------------------- the field

    function Field(group) {
        this.group = group;
        this.input = group.querySelector('.lookup-input');
        this.description = group.querySelector('[data-lookup-description]');
        this.list = group.querySelector('.lookup-suggestions');
        this.button = group.querySelector('.lookup-open');

        this.entity = group.dataset.lookupEntity;
        this.title = group.dataset.lookupTitle || this.entity;
        this.minChars = parseInt(group.dataset.lookupMin || '1', 10);

        this.rows = [];
        this.columns = [];

        // Rows offered from somewhere other than the table - a catalogue part not stocked
        // yet - and where to post to create one. Both come from the server with the
        // suggestions, so the field never has to be told which lookups have them.
        this.catalogue = [];
        this.catalogueLabel = null;
        this.createFrom = null;

        this.activeIndex = -1;
        this.timer = null;
        this.lastChecked = null;
        this.searching = false;

        // So a page that fills this field in can reach the field rather than poke at the
        // input behind its back - see fill() and window.CardisLookup.fieldFor.
        group.cardisLookupField = this;

        this.bind();
    }

    Field.prototype.filter = function () {
        if (this.group.dataset.lookupFilter) {
            return this.group.dataset.lookupFilter;
        }

        var selector = this.group.dataset.lookupFilterFrom;

        if (!selector) {
            return null;
        }

        var source = document.querySelector(selector);

        return source ? source.value : null;
    };

    // The code decides how wide its own box is. The tag helper sets `size` from the value
    // it renders; this keeps it in step while somebody is typing, so a number longer than
    // the one the field started with is never cut off halfway.
    Field.prototype.fitToCode = function () {
        if (!this.input.hasAttribute('size')) {
            return;
        }

        var wanted = Math.max(8, (this.input.value || '').length + 1);

        if (String(wanted) !== this.input.getAttribute('size')) {
            this.input.setAttribute('size', wanted);
        }
    };

    Field.prototype.bind = function () {
        var self = this;

        this.input.addEventListener('input', function () {
            self.fitToCode();
            self.invalidateCheck();
            self.scheduleSuggest();
        });

        this.input.addEventListener('change', function () {
            self.fitToCode();
        });

        this.input.addEventListener('keydown', function (event) {
            self.onKeyDown(event);
        });

        this.input.addEventListener('blur', function () {
            // Let a click on a suggestion land before the field decides it is wrong.
            window.setTimeout(function () {
                if (!self.group.contains(document.activeElement)) {
                    self.close();

                    // Leaving for the search window is not leaving the field unfinished:
                    // the user is on their way to pick a value, so judging what is typed
                    // now would flash an error at them for doing the right thing.
                    if (!self.searching) {
                        self.validate();
                    }
                }
            }, 150);
        });

        if (this.button) {
            this.button.addEventListener('click', function () {
                self.openModal();
            });
        }
    };

    Field.prototype.scheduleSuggest = function () {
        var self = this;

        window.clearTimeout(this.timer);

        this.timer = window.setTimeout(function () {
            self.suggest();
        }, DEBOUNCE_MS);
    };

    Field.prototype.suggest = function () {
        var self = this;
        var query = this.input.value.trim();

        if (query.length < this.minChars) {
            this.close();
            return;
        }

        search(this.entity, query, 0, SUGGESTION_LIMIT, this.filter())
            .then(function (data) {
                // A slower earlier request must not overwrite what the user is on now.
                if (self.input.value.trim() !== query) {
                    return;
                }

                self.rows = data.items || [];
                self.columns = data.columns || [];
                self.catalogue = data.catalogue || [];
                self.catalogueLabel = data.catalogueLabel;
                self.createFrom = data.createFrom;
                self.render();
            })
            .catch(function (error) {
                console.error(error);
                self.close();
            });
    };

    // The rows the keyboard walks through: the table's own first, then the ones that
    // would be created. Kept as one list so Up and Down do not have to know the difference.
    Field.prototype.allRows = function () {
        return this.rows.concat(this.catalogue || []);
    };

    Field.prototype.render = function () {
        var self = this;

        this.list.innerHTML = '';
        this.activeIndex = -1;

        var catalogue = this.catalogue || [];

        if (this.rows.length === 0 && catalogue.length === 0) {
            this.close();
            return;
        }

        this.allRows().forEach(function (row, index) {
            if (row.isCatalogue && index === self.rows.length) {
                var heading = document.createElement('li');
                heading.className = 'lookup-suggestion-heading text-muted small px-2 pt-1';
                heading.textContent = self.catalogueLabel || 'bude založeno';
                self.list.appendChild(heading);
            }

            var item = document.createElement('li');
            item.className = 'lookup-suggestion'
                + (row.isCatalogue ? ' lookup-suggestion-catalogue' : '');
            item.id = self.list.id + '__' + index;
            item.setAttribute('role', 'option');
            item.setAttribute('aria-selected', 'false');
            item.dataset.index = String(index);

            var code = document.createElement('span');
            code.className = 'lookup-suggestion-code';
            code.textContent = row.code;
            item.appendChild(code);

            var description = document.createElement('span');
            description.className = 'lookup-suggestion-description';
            description.textContent = text(row.description);
            item.appendChild(description);

            // A catalogue row's own second fact is its make: without it, two rows with
            // the same number are indistinguishable.
            var second = row.isCatalogue
                ? text(row.extra)
                : (self.columns.length > 0 ? cellOf(row, self.columns[0].field) : '');

            if (second) {
                var extra = document.createElement('span');
                extra.className = 'lookup-suggestion-extra';
                extra.textContent = second;
                item.appendChild(extra);
            }

            item.addEventListener('mousedown', function (event) {
                // mousedown, not click: blur would close the list first.
                event.preventDefault();
                self.choose(row);
            });

            self.list.appendChild(item);
        });

        var all = document.createElement('li');
        all.className = 'lookup-suggestion lookup-suggestion-all';
        all.setAttribute('role', 'option');
        all.setAttribute('aria-selected', 'false');
        all.id = this.list.id + '__all';
        all.dataset.index = String(this.allRows().length);
        all.textContent = 'Zobrazit vše\u2026';

        all.addEventListener('mousedown', function (event) {
            event.preventDefault();
            self.openModal();
        });

        this.list.appendChild(all);

        this.list.hidden = false;
        this.input.setAttribute('aria-expanded', 'true');
    };

    Field.prototype.close = function () {
        this.list.hidden = true;
        this.list.innerHTML = '';
        this.activeIndex = -1;
        this.input.setAttribute('aria-expanded', 'false');
        this.input.removeAttribute('aria-activedescendant');
    };

    Field.prototype.move = function (step) {
        var items = this.list.querySelectorAll('.lookup-suggestion');

        if (items.length === 0) {
            return;
        }

        if (this.activeIndex >= 0 && items[this.activeIndex]) {
            items[this.activeIndex].classList.remove('active');
            items[this.activeIndex].setAttribute('aria-selected', 'false');
        }

        this.activeIndex += step;

        if (this.activeIndex < 0) {
            this.activeIndex = items.length - 1;
        } else if (this.activeIndex >= items.length) {
            this.activeIndex = 0;
        }

        var active = items[this.activeIndex];
        active.classList.add('active');
        active.setAttribute('aria-selected', 'true');
        active.scrollIntoView({ block: 'nearest' });
        this.input.setAttribute('aria-activedescendant', active.id);
    };

    Field.prototype.onKeyDown = function (event) {
        var self = this;

        if (event.key === 'F4' || (event.altKey && event.key === 'ArrowDown')) {
            event.preventDefault();
            this.openModal();
            return;
        }

        if (event.key === 'ArrowDown') {
            event.preventDefault();

            if (this.list.hidden) {
                this.suggest();
            } else {
                this.move(1);
            }

            return;
        }

        if (event.key === 'ArrowUp') {
            event.preventDefault();
            this.move(-1);
            return;
        }

        if (event.key === 'Escape') {
            if (!this.list.hidden) {
                event.preventDefault();
                this.close();
            }

            return;
        }

        if (event.key === 'Enter') {
            if (!this.list.hidden && this.activeIndex >= 0) {
                event.preventDefault();

                var walkable = this.allRows();

                if (this.activeIndex >= walkable.length) {
                    this.openModal();
                } else {
                    this.choose(walkable[this.activeIndex]);
                }
            }

            return;
        }

        if (event.key === 'Tab') {
            // Tab accepts the one exact match without asking, and otherwise leaves the
            // field as typed for the blur check to judge.
            var typed = this.input.value.trim().toLowerCase();

            // Tab accepts a stock row outright. A catalogue row is deliberately not
            // accepted by Tab: creating an item is not something to do by brushing past
            // the field.
            var exact = this.rows.filter(function (row) {
                return row.code.toLowerCase() === typed;
            });

            if (exact.length === 1) {
                this.choose(exact[0], true);
            } else {
                this.close();
            }
        }
    };

    // Picking a catalogue row means creating the record before the line can be filled in
    // from it. Everything after that is the ordinary path, so the page's own filling-in
    // does not have to know where the item came from.
    Field.prototype.choose = function (row, keepFocus) {
        var self = this;

        if (row.isCatalogue && this.createFrom) {
            this.close();

            post(this.createFrom, { makeCode: text(row.extra), no: row.code })
                .then(function (data) {
                    if (!data.ok) {
                        self.markInvalid();
                        notice(self.group, data.message, 'danger');
                        return;
                    }

                    notice(self.group, data.message, 'info');

                    (data.warnings || []).forEach(function (warning) {
                        console.info('Zakládání z katalogu: ' + warning);
                    });

                    self.accept(data.item, keepFocus);
                })
                .catch(function (error) {
                    console.error(error);
                    notice(self.group, 'Zboží se nepodařilo založit.', 'danger');
                });

            return;
        }

        this.accept(row, keepFocus);
    };

    Field.prototype.accept = function (row, keepFocus) {
        this.input.value = row.code;
        this.setDescription(row.description);
        this.close();
        this.markValid();
        this.lastChecked = row.code.toLowerCase();

        var target = this.group.dataset.lookupDescriptionTarget;

        if (target) {
            var element = document.querySelector(target);

            if (element && !element.value) {
                element.value = text(row.description);
                element.dispatchEvent(new Event('input', { bubbles: true }));
                element.dispatchEvent(new Event('change', { bubbles: true }));
            }
        }

        // Pages hang their own filling-in off this - a part's group and unit, a customer's
        // terms. The plain change event goes too, so anything written before the lookup
        // existed still fires.
        this.input.dispatchEvent(new CustomEvent('lookup:selected', { bubbles: true, detail: row }));
        this.input.dispatchEvent(new Event('change', { bubbles: true }));

        if (!keepFocus) {
            this.input.focus();
        }
    };

    /// A value the page filled in from somewhere that already settled it - a part's group
    /// copied off the item's card. It is not something the user typed, so it must not
    /// reopen the suggestions or drop the field back to unchecked: that reads as the field
    /// asking to be picked again, when the answer is already in it. The code goes in
    /// quietly and validate() only fetches the name to show beside it.
    Field.prototype.fill = function (value) {
        var wanted = text(value);

        if (this.input.value === wanted) {
            return false;
        }

        window.clearTimeout(this.timer);

        this.input.value = wanted;
        this.close();
        this.markValid();
        this.lastChecked = null;
        this.setDescription('');

        if (wanted === '') {
            this.input.dispatchEvent(new Event('change', { bubbles: true }));

            return true;
        }

        // Settles the description and marks it checked, without ever opening the list.
        this.validate();

        return true;
    };

    Field.prototype.setDescription = function (value) {
        if (this.description) {
            this.description.textContent = text(value);
        }
    };

    Field.prototype.invalidateCheck = function () {
        this.lastChecked = null;
        this.markValid();
        this.setDescription('');
    };

    Field.prototype.errorNode = function () {
        var node = this.group.parentNode.querySelector('.lookup-error');

        if (!node) {
            node = document.createElement('div');
            // The message is not a sibling of the input - it sits after the whole input
            // group - so Bootstrap's own .is-invalid ~ .invalid-feedback rule never
            // reaches it. d-block is what shows and hides it; the hidden attribute would
            // lose to that class's !important.
            node.className = 'invalid-feedback lookup-error';
            node.textContent = 'Hodnota neexistuje';
            this.group.parentNode.insertBefore(node, this.group.nextSibling);
        }

        return node;
    };

    Field.prototype.markValid = function () {
        this.input.classList.remove('is-invalid');
        this.errorNode().classList.remove('d-block');
    };

    Field.prototype.markInvalid = function () {
        this.input.classList.add('is-invalid');
        this.errorNode().classList.add('d-block');
    };

    Field.prototype.validate = function () {
        var self = this;
        var typed = this.input.value.trim();

        if (typed === '') {
            this.markValid();
            this.setDescription('');
            return Promise.resolve(true);
        }

        if (this.lastChecked === typed.toLowerCase()) {
            return Promise.resolve(true);
        }

        return search(this.entity, typed, 0, 1, this.filter())
            .then(function (data) {
                var rows = data.items || [];
                var exact = rows.filter(function (row) {
                    return row.code.toLowerCase() === typed.toLowerCase();
                });

                if (exact.length === 1) {
                    // Accepted, and rewritten to the spelling the table uses.
                    self.input.value = exact[0].code;
                    self.setDescription(exact[0].description);
                    self.markValid();
                    self.lastChecked = exact[0].code.toLowerCase();
                    self.input.dispatchEvent(new CustomEvent('lookup:selected', { bubbles: true, detail: exact[0] }));
                    self.input.dispatchEvent(new Event('change', { bubbles: true }));
                    return true;
                }

                // Not in the table - but it may be a part the dealer simply does not
                // stock yet, which the server will settle. Only lookups that said they
                // can create ask; the rest are wrong and say so.
                if (data.createFrom) {
                    self.createFrom = data.createFrom;

                    return self.resolveTyped(typed);
                }

                self.markInvalid();
                return false;
            })
            .catch(function (error) {
                console.error(error);
                return true;
            });
    };

    // What the server makes of a number nobody could find in the table. One make in the
    // catalogue and it is created without further asking; several and the search window
    // opens on it, where the makes are rows to pick from.
    Field.prototype.resolveTyped = function (typed) {
        var self = this;

        return post('/ItemFromMaster/ResolveTyped', { no: typed })
            .then(function (data) {
                if (data.outcome === 'known' || data.outcome === 'created') {
                    notice(self.group, data.message, 'info');
                    self.accept(data.item, true);
                    return true;
                }

                if (data.outcome === 'ambiguous') {
                    notice(self.group, data.message, 'warning');
                    self.openModal();
                    return false;
                }

                self.markInvalid();
                notice(self.group, data.message, 'warning');

                return false;
            })
            .catch(function (error) {
                console.error(error);
                self.markInvalid();
                return false;
            });
    };

    Field.prototype.openModal = function () {
        this.close();
        this.searching = true;
        modal.open(this);
    };

    // ---------------------------------------------------------------- the window

    function Modal(root) {
        this.root = root;
        this.bootstrap = new bootstrap.Modal(root);
        this.titleNode = root.querySelector('.lookup-modal-title');
        this.searchNode = root.querySelector('.lookup-modal-search');
        this.scrollNode = root.querySelector('.lookup-modal-scroll');
        this.headNode = root.querySelector('.lookup-modal-head');
        this.bodyNode = root.querySelector('.lookup-modal-body');
        this.emptyNode = root.querySelector('.lookup-modal-empty');
        this.footerNode = root.querySelector('.lookup-modal-footer');
        this.createNode = root.querySelector('.lookup-modal-create');
        this.createErrorNode = root.querySelector('.lookup-modal-create-error');

        this.field = null;
        this.rows = [];
        this.ownRows = 0;
        this.columns = [];
        this.activeIndex = -1;
        this.hasMore = false;
        this.loading = false;
        this.timer = null;

        // What the server last said about making one of these by hand. Per lookup, and
        // per user: a lookup with a card behind it still hides the button from someone
        // who may not use it.
        this.allowCreate = false;
        this.createUrl = null;
        this.createLabel = null;

        this.bind();
    }

    Modal.prototype.bind = function () {
        var self = this;

        this.searchNode.addEventListener('input', function () {
            window.clearTimeout(self.timer);
            self.timer = window.setTimeout(function () {
                self.reload();
            }, DEBOUNCE_MS);
        });

        this.searchNode.addEventListener('keydown', function (event) {
            if (event.key === 'ArrowDown') {
                event.preventDefault();
                self.move(1);
            } else if (event.key === 'ArrowUp') {
                event.preventDefault();
                self.move(-1);
            } else if (event.key === 'Enter') {
                event.preventDefault();
                self.take();
            } else if (event.key === 'Escape') {
                // Handled here rather than left to Bootstrap: the dismiss listener sits on
                // the dialog, and a focused text field eats the key before it gets there.
                event.preventDefault();
                self.bootstrap.hide();
            }
        });

        this.scrollNode.addEventListener('scroll', function () {
            var reachedEnd = self.scrollNode.scrollTop + self.scrollNode.clientHeight
                >= self.scrollNode.scrollHeight - 40;

            if (reachedEnd && self.hasMore && !self.loading) {
                self.load(false);
            }
        });

        if (this.createNode) {
            this.createNode.addEventListener('click', function () {
                self.create();
            });
        }

        this.root.addEventListener('shown.bs.modal', function () {
            self.searchNode.focus();
            self.searchNode.select();
        });

        this.root.addEventListener('hidden.bs.modal', function () {
            // Esc or a pick both put the user back where they were typing. Twice, and
            // deferred: closing by Esc leaves Bootstrap's own dismiss handler still
            // unwinding the dialog's focus after this event, and a single immediate call
            // loses to it.
            if (self.field) {
                var field = self.field;
                field.searching = false;

                var restore = function () {
                    if (document.activeElement !== field.input) {
                        field.input.focus();
                    }
                };

                window.setTimeout(restore, 0);
                window.setTimeout(restore, 80);
            }
        });
    };

    Modal.prototype.open = function (field) {
        this.field = field;
        this.titleNode.textContent = field.title;
        this.searchNode.value = field.input.value.trim();
        this.reload();
        this.bootstrap.show();
    };

    Modal.prototype.reload = function () {
        this.rows = [];
        this.ownRows = 0;
        this.catalogue = [];
        this.activeIndex = -1;
        this.bodyNode.innerHTML = '';
        this.scrollNode.scrollTop = 0;
        this.load(true);
    };

    Modal.prototype.load = function (first) {
        var self = this;

        if (!this.field) {
            return;
        }

        this.loading = true;

        // scope=modal: here a catalogue of millions of rows may also be searched by
        // description, which is too much work to do on every keystroke in the field.
        search(this.field.entity, this.searchNode.value.trim(), this.ownRows, PAGE_SIZE,
            this.field.filter(), 'modal')
            .then(function (data) {
                self.loading = false;
                self.columns = data.columns || [];
                self.hasMore = !!data.hasMore;
                self.field.createFrom = data.createFrom;
                self.allowCreate = !!data.allowCreate;
                self.createUrl = data.createUrl || null;
                self.createLabel = data.createLabel || null;

                if (first) {
                    self.renderHead();
                }

                (data.items || []).forEach(function (row) {
                    self.ownRows += 1;
                    self.rows.push(row);
                    self.bodyNode.appendChild(self.renderRow(row, self.rows.length - 1));
                });

                // The catalogue comes with the first page only and goes at the bottom,
                // under a row saying what it is. Paging the table's own rows must not
                // bury it, so it is re-appended each time more arrive.
                if (data.catalogue) {
                    self.catalogue = data.catalogue;
                    self.catalogueLabel = data.catalogueLabel;
                }

                var catalogue = self.hasMore ? [] : (self.catalogue || []);

                if (catalogue.length > 0) {
                    self.catalogue = [];
                    self.bodyNode.appendChild(self.renderCatalogueHeading(
                        self.catalogueLabel || 'bude založeno'));

                    catalogue.forEach(function (row) {
                        self.rows.push(row);
                        self.bodyNode.appendChild(self.renderRow(row, self.rows.length - 1));
                    });
                }

                self.emptyNode.hidden = self.rows.length > 0;
                self.renderFooter();
            })
            .catch(function (error) {
                self.loading = false;
                console.error(error);
            });
    };

    /// The button, and what it says. Plain while there are rows to pick from; once a
    /// search has come back empty the typed text goes into the label, because at that
    /// point making the record is the only thing left to do and the text is what it
    /// would be made from.
    Modal.prototype.renderFooter = function () {
        if (!this.footerNode || !this.createNode) {
            return;
        }

        this.footerNode.hidden = !this.allowCreate;

        if (!this.allowCreate) {
            return;
        }

        var typed = this.searchNode.value.trim();
        var label = this.createLabel || 'Nový záznam';

        this.createNode.textContent = this.rows.length === 0 && typed.length > 0
            ? label + ': ' + typed
            : label;
    };

    Modal.prototype.createError = function (message) {
        if (!this.createErrorNode) {
            return;
        }

        this.createErrorNode.textContent = message || '';
        this.createErrorNode.hidden = !message;
    };

    /// Leaves for the card that makes one of these. The document being filled in is saved
    /// first: the user is about to navigate away from a header they have been typing into,
    /// and coming back to a blank one would be worse than not going. A header that will not
    /// save keeps them here with the reason, rather than quietly losing it.
    Modal.prototype.create = function () {
        var self = this;

        if (!this.allowCreate || !this.createUrl || !this.field) {
            return;
        }

        this.createError('');
        this.createNode.disabled = true;

        var leave = function () {
            window.location.href = self.createTarget();
        };

        var autosave = window.cardisDocumentAutosave;

        if (!autosave || !autosave.isActive) {
            leave();
            return;
        }

        autosave.flush().then(function (ok) {
            if (!ok) {
                self.createNode.disabled = false;
                self.createError('Doklad se nepodařilo uložit, opravte hlášku u pole a zkuste to znovu.');
                return;
            }

            leave();
        }).catch(function () {
            self.createNode.disabled = false;
            self.createError('Doklad se nepodařilo uložit.');
        });
    };

    /// Where to go, and how to get back. returnField names the input to fill in on
    /// return, so the card does not have to know which document sent it; the typed text
    /// goes along as a head start - all digits reads as an IČO, anything else as a name.
    Modal.prototype.createTarget = function () {
        var typed = this.searchNode.value.trim();
        var here = window.location.pathname + window.location.search;

        var url = this.createUrl
            + (this.createUrl.indexOf('?') >= 0 ? '&' : '?')
            + 'returnUrl=' + encodeURIComponent(stripReturn(here))
            + '&returnField=' + encodeURIComponent(this.field.input.name || '');

        if (typed.length > 0) {
            url += /^[0-9]+$/.test(typed)
                ? '&registrationNo=' + encodeURIComponent(typed)
                : '&name=' + encodeURIComponent(typed);
        }

        return url;
    };

    Modal.prototype.renderHead = function () {
        this.headNode.innerHTML = '';

        var row = document.createElement('tr');
        ['Kód', 'Popis'].concat(this.columns.map(function (column) {
            return column.title;
        })).forEach(function (title) {
            var cell = document.createElement('th');
            cell.scope = 'col';
            cell.textContent = title;
            row.appendChild(cell);
        });

        this.headNode.appendChild(row);
    };

    Modal.prototype.renderCatalogueHeading = function (label) {
        var tr = document.createElement('tr');
        var cell = document.createElement('td');

        cell.colSpan = 2 + this.columns.length;
        cell.className = 'text-muted small fw-semibold';
        cell.textContent = label;

        tr.appendChild(cell);

        return tr;
    };

    Modal.prototype.renderRow = function (row, index) {
        var self = this;
        var tr = document.createElement('tr');
        tr.dataset.index = String(index);
        tr.tabIndex = -1;

        if (row.isCatalogue) {
            tr.classList.add('table-warning');
        }

        // A catalogue row's make goes where the table's own second column would be: two
        // rows carrying the same number differ only by it.
        var values = row.isCatalogue
            ? [row.code, text(row.description)].concat(this.columns.map(function (column, position) {
                return position === 0 ? text(row.extra) : '';
            }))
            : [row.code, text(row.description)].concat(this.columns.map(function (column) {
                return cellOf(row, column.field);
            }));

        values.forEach(function (value) {
            var cell = document.createElement('td');
            cell.textContent = value;
            tr.appendChild(cell);
        });

        tr.addEventListener('dblclick', function () {
            self.select(index);
        });

        tr.addEventListener('click', function () {
            self.highlight(index);
        });

        return tr;
    };

    Modal.prototype.highlight = function (index) {
        // Selected by data-index, not by position: the catalogue heading is a row of the
        // table too, and counting it would offset every row below it.
        this.bodyNode.querySelectorAll('tr').forEach(function (row) {
            row.classList.remove('table-active');
        });

        var active = index >= 0
            ? this.bodyNode.querySelector('tr[data-index="' + index + '"]')
            : null;

        if (active) {
            active.classList.add('table-active');
            active.scrollIntoView({ block: 'nearest' });
        }

        this.activeIndex = index;
    };

    Modal.prototype.move = function (step) {
        if (this.rows.length === 0) {
            return;
        }

        var next = this.activeIndex + step;

        if (next < 0) {
            next = 0;
        } else if (next >= this.rows.length) {
            next = this.rows.length - 1;
        }

        this.highlight(next);
    };

    Modal.prototype.take = function () {
        if (this.activeIndex < 0 && this.rows.length === 1) {
            this.activeIndex = 0;
        }

        this.select(this.activeIndex);
    };

    Modal.prototype.select = function (index) {
        if (index < 0 || !this.rows[index] || !this.field) {
            return;
        }

        this.field.choose(this.rows[index], true);
        this.bootstrap.hide();
    };

    // ---------------------------------------------------------------- wiring

    function init(root) {
        (root || document).querySelectorAll('[data-lookup]').forEach(function (group) {
            if (!group.dataset.lookupReady) {
                group.dataset.lookupReady = '1';
                new Field(group);
            }
        });
    }

    document.addEventListener('DOMContentLoaded', function () {
        var modalRoot = document.getElementById('lookupModal');

        if (modalRoot) {
            modal = new Modal(modalRoot);
        }

        init(document);
        applyReturn();
    });

    /// A value a card made and sent back. It is put in the same way picking a row from the
    /// window puts one - the row is fetched so the description comes with it, and
    /// lookup:selected fires - because everything that hangs off choosing a customer (the
    /// document's defaults, then autosave storing them) listens for exactly that.
    function applyReturn() {
        var params = new URLSearchParams(window.location.search);
        var name = params.get(RETURN_FIELD);
        var code = params.get(RETURN_VALUE);

        if (!name || !code) {
            return;
        }

        if (window.history && window.history.replaceState) {
            window.history.replaceState(null, '',
                stripReturn(window.location.pathname + window.location.search));
        }

        var input = inputNamed(name);

        if (!input) {
            return;
        }

        var field = fieldFor(input);

        if (!field) {
            // Not a lookup after all - write it in and let the page's own handlers see it.
            input.value = code;
            input.dispatchEvent(new Event('change', { bubbles: true }));
            return;
        }

        search(field.entity, code, 0, SUGGESTION_LIMIT, field.filter(), 'modal')
            .then(function (data) {
                var match = (data.items || []).filter(function (row) {
                    return String(row.code).toLowerCase() === code.toLowerCase();
                });

                if (match.length === 1) {
                    field.accept(match[0], true);
                    return;
                }

                // The record exists - it was just made - but this field will not have it:
                // a vendor lookup narrowed elsewhere, or one blocked on the way back. Put
                // the code in and let the field say what is wrong with it.
                field.input.value = code;
                field.validate();
            })
            .catch(function (error) {
                console.error(error);
            });
    }

    /// The lookup behind an input, if it has one. A page filling fields in asks this
    /// before writing a value, so a lookup gets fill() and a plain input gets written.
    function fieldFor(input) {
        if (!input || !input.closest) {
            return null;
        }

        var group = input.closest('[data-lookup]');

        return group ? group.cardisLookupField || null : null;
    }

    // Rows added after load (a new document line) get the behaviour too.
    window.CardisLookup = { init: init, fieldFor: fieldFor };
})();
