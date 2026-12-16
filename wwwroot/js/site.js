// Please see documentation at https://learn.microsoft.com/aspnet/core/client-side/bundling-and-minification
// for details on configuring this project to bundle and minify static web assets.

(function () {
    'use strict';

    // Any form marked data-confirm asks before it posts. One delegated listener, so a card
    // does not have to carry an inline onsubmit for every destructive button.
    //
    // A document card's own forms are asked about by document-autosave.js instead, which
    // has to finish the pending header save between the question and the post; it calls
    // preventDefault() before asking, which is what this handler reads to stay out of its
    // way. The same read keeps a form with its own inline question from being asked twice.
    document.addEventListener('submit', function (event) {
        if (event.defaultPrevented) {
            return;
        }

        var form = event.target;

        if (!form || !form.dataset) {
            return;
        }

        var question = form.dataset.confirm;

        if (question && !window.confirm(question)) {
            event.preventDefault();
        }
    });
})();
