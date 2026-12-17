// Filling a document from what was just picked.
//
// The <lookup> element raises lookup:selected with the row it matched. On a document card
// that is the moment the header should take the customer's groups and payment details, or
// a line should take the item's description, unit and VAT rate.
//
// Nothing here decides anything. The same values are applied again by the server when the
// document is saved, so a document written by import or by a direct post - with none of
// this running - ends up with the same fields filled. This only saves the user from
// looking at an empty form until the next save comes back.
//
// Wiring is by data attribute, so a card opts in without this file knowing which cards
// exist:
//   data-defaults="customer"            on the Customer_No lookup input
//   data-defaults="vendor"              on the Buy_from_Vendor_No lookup input
//   data-defaults="line"                on a line's No. input
//   data-defaults-target="<selector>"   where line values are written (default: the form)
//   data-party-fact="<key>"             a read-only value belonging to the partner, not to
//                                       the document (IČ, DIČ): text, not a field, and
//                                       rewritten here when the partner changes
(function () {
    'use strict';

    // Where a value from the server goes. Everything not named here is the document's own
    // business and is left alone.
    var HEADER_FIELDS = [
        'Sell_to_Customer_Name', 'Bill_to_Customer_Name', 'Buy_from_Vendor_Name',
        'Pay_to_Vendor_No', 'General_Group_Code', 'VAT_Group_Code',
        'Customer_Posting_Group', 'Vendor_Posting_Group',
        'Payment_Terms_Code', 'Payment_Method_Code', 'Currency_Code', 'Salesperson_Code'
    ];

    // What belongs to the partner rather than to the document: shown on the card, kept
    // nowhere on it. Searched across the page, not inside the form, because these are not
    // fields and need not sit in one.
    function partyFacts(defaults) {
        document.querySelectorAll('[data-party-fact]').forEach(function (element) {
            var key = element.dataset.partyFact;

            if (key in defaults) {
                var value = defaults[key];

                // An em dash, like the server writes when there is nothing - a blank box
                // would read as "still loading" rather than "this customer has none".
                element.textContent = value === null || value === undefined || value === ''
                    ? '\u2014'
                    : value;
            }
        });
    }

    function fieldIn(scope, name) {
        return scope.querySelector('[name="' + name + '"]');
    }

    // Writing a value has to look like the user wrote it: the lookup element keeps its grey
    // description in step through its own change handler, and autosave listens for the same
    // event. Setting .value alone would leave both behind.
    function setValue(input, value) {
        if (!input) {
            return false;
        }

        // A lookup is told, not typed into. Writing the value and firing 'input' would
        // make it behave as though the user were still mid-word: it would forget the value
        // was checked, drop the description, and reopen the suggestions - a field that has
        // just been filled in correctly sitting there asking to be picked again.
        var field = window.CardisLookup && window.CardisLookup.fieldFor
            ? window.CardisLookup.fieldFor(input)
            : null;

        if (field) {
            return field.fill(value);
        }

        var text = value === null || value === undefined ? '' : String(value);

        if (input.value === text) {
            return false;
        }

        input.value = text;
        input.dispatchEvent(new Event('input', { bubbles: true }));
        input.dispatchEvent(new Event('change', { bubbles: true }));

        return true;
    }

    function dueDateFrom(form, days) {
        if (days === null || days === undefined) {
            return;
        }

        var documentDate = fieldIn(form, 'Document_Date');
        var dueDate = fieldIn(form, 'Due_Date');

        if (!documentDate || !dueDate || !documentDate.value) {
            return;
        }

        // Counted in UTC, and formatted from UTC parts. A local-time date turned into an
        // ISO string comes back a day early for everyone east of Greenwich, which is where
        // this runs - and a due date one day short is a real invoice sent wrong.
        var parts = documentDate.value.split('-');
        var date = new Date(Date.UTC(Number(parts[0]), Number(parts[1]) - 1, Number(parts[2])));

        if (isNaN(date.getTime())) {
            return;
        }

        date.setUTCDate(date.getUTCDate() + days);
        setValue(dueDate, date.toISOString().slice(0, 10));
    }

    function showHeaderError(form, message) {
        var status = document.querySelector('[data-save-status]');

        if (status) {
            status.textContent = message;
            status.classList.add('is-error');
        } else {
            window.alert(message);
        }
    }

    // ---- the header -------------------------------------------------------

    function wireHeader(input, kind) {
        var form = input.closest('form');

        if (!form) {
            return;
        }

        input.addEventListener('lookup:selected', function (event) {
            var code = event.detail && event.detail.code;

            if (!code) {
                return;
            }

            fetch('/Defaults/' + kind + '?no=' + encodeURIComponent(code), {
                credentials: 'same-origin'
            }).then(function (response) {
                if (!response.ok) {
                    return response.json().then(function (body) {
                        throw new Error(body && body.message);
                    });
                }

                return response.json();
            }).then(function (defaults) {
                // A partner has just been chosen, so the document takes their values
                // wholesale rather than keeping whatever stood there for the last one.
                HEADER_FIELDS.forEach(function (name) {
                    if (name in defaults) {
                        setValue(fieldIn(form, name), defaults[name]);
                    }
                });

                partyFacts(defaults);

                dueDateFrom(form, defaults.Due_Date_Days);

                // The price band belongs to the customer, not to the header, so there is
                // no field on the page holding it. The add-line form carries it instead,
                // and it is refreshed here because picking a customer changes who is
                // buying and the attribute was written when the page was rendered.
                if ('Item_Sales_Price_Group' in defaults) {
                    document.querySelectorAll('[data-price-target]').forEach(function (lineForm) {
                        lineForm.dataset.salesPriceGroup = defaults.Item_Sales_Price_Group || '';
                    });
                }
            }).catch(function (error) {
                showHeaderError(form, error.message || 'Výchozí hodnoty se nepodařilo načíst.');
            });
        });
    }

    /// Reads a header field off the page rather than off the line's form, so a line added
    /// after the customer was changed uses the groups the header has now.
    function headerValue(name) {
        var field = document.querySelector('[data-autosave-url] [name="' + name + '"], form[data-document-header] [name="' + name + '"]');

        return field ? field.value : '';
    }

    // ---- a line -----------------------------------------------------------

    function wireLine(input) {
        // input.form first: a field in a table row reaches its form by form="" rather than
        // by being inside it, and a <form> cannot be nested in a <tr>. For a field that is
        // inside its form the two answers are the same.
        var form = input.form || input.closest('form');

        if (!form) {
            return;
        }

        input.addEventListener('lookup:selected', function (event) {
            var code = event.detail && event.detail.code;

            if (!code) {
                return;
            }

            var scope = input.dataset.defaultsTarget
                ? document.querySelector(input.dataset.defaultsTarget) || form
                : form;

            // The rate depends on the header's general group, so the line has to say which
            // document it belongs to. The header's own field is read first, because picking
            // a customer changes it on the open page and the form's attribute, written when
            // the page was rendered, would still carry the group from before.
            var context = {
                no: code,
                type: input.dataset.type || 'Item',
                generalGroup: headerValue('General_Group_Code') || form.dataset.generalGroup || '',
                location: headerValue('Location_Code') || form.dataset.location || ''
            };

            // The card says which field it wants priced; without that the server works out
            // no price at all. The pick of an item is exactly the moment a price belongs on
            // the line - a later change of quantity never comes through here.
            if (form.dataset.priceTarget) {
                context.priceTarget = form.dataset.priceTarget;
                context.salesPriceGroup = form.dataset.salesPriceGroup || '';
                context.purchOrderType = headerValue('Purch_Order_Type') || form.dataset.purchOrderType || '';
                context.documentDate = headerValue('Document_Date') || '';
            }

            var query = Object.keys(context).map(function (key) {
                return key + '=' + encodeURIComponent(context[key]);
            }).join('&');

            fetch('/Defaults/Item?' + query, { credentials: 'same-origin' })
                .then(function (response) {
                    return response.json().then(function (body) {
                        // A blocked part answers 404 with the reason; it is shown where the
                        // filled-in values would have gone, so the line explains itself.
                        if (!response.ok) {
                            throw new Error(body && body.message);
                        }

                        return body;
                    });
                })
                .then(function (defaults) {
                    // Only what the user has not written themselves - the same rule the
                    // server applies to an empty Description.
                    [
                        ['description', defaults.Description],
                        ['description2', defaults.Description_2],
                        ['productGroupCode', defaults.Product_Group_Code],
                        ['vatProdPostingGroup', defaults.VAT_Prod_Posting_Group],
                        ['unitOfMeasure', defaults.Unit_of_Measure],
                        ['locationCode', defaults.Location_Code]
                    ].forEach(function (pair) {
                        var target = fieldIn(scope, pair[0]);

                        if (target && !target.value) {
                            setValue(target, pair[1]);
                        }
                    });

                    // The price goes in only when the field is still empty, the same rule
                    // the rest of the defaults follow: what somebody typed stays.
                    if (defaults.Price != null) {
                        var priceField = fieldIn(scope, form.dataset.priceField || 'unitPrice');

                        if (priceField && !priceField.value) {
                            setValue(priceField, defaults.Price);
                        }
                    }

                    showLineWarning(scope, defaults.Warning);
                })
                .catch(function (error) {
                    showLineWarning(scope, error.message || 'Výchozí hodnoty se nepodařilo načíst.');
                });
        });
    }

    function showLineWarning(scope, message) {
        var warning = scope.querySelector('[data-defaults-warning]')
            || document.querySelector('[data-defaults-warning]');

        if (warning) {
            warning.textContent = message || '';
            warning.hidden = !message;
        }
    }

    function init(root) {
        (root || document).querySelectorAll('[data-defaults]').forEach(function (input) {
            if (input.dataset.defaultsWired) {
                return;
            }

            input.dataset.defaultsWired = '1';

            var kind = input.dataset.defaults;

            if (kind === 'customer') {
                wireHeader(input, 'Customer');
            } else if (kind === 'vendor') {
                wireHeader(input, 'Vendor');
            } else if (kind === 'line') {
                wireLine(input);
            }
        });
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', function () { init(document); });
    } else {
        init(document);
    }

    window.CardisDocumentDefaults = { init: init };
})();
