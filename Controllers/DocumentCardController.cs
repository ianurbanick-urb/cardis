using Microsoft.AspNetCore.Mvc;

namespace CARDIS.Controllers
{
    /// <summary>
    /// The shared base of the document cards (Purchase, Sales, Service - and with them the
    /// vehicle documents, which are ordinary purchase orders and sales invoices living on
    /// those same cards). It holds the rules a card's header follows, so none of them can be
    /// forgotten in one document type:
    ///
    /// - the header is read from the database and only the fields the form actually sent are
    ///   written back (<see cref="PostedHeaderFields"/>). An action that carries the line's
    ///   own fields, or a post written by hand, therefore cannot blank the rest of the header;
    /// - fields the card locks (the No., the branch, the location, the totals) are never
    ///   copied from the form, whatever it sends;
    /// - the autosave endpoint answers in one shape - the shape
    ///   wwwroot/js/document-autosave.js expects - so every card's header saves itself the
    ///   same way and the line actions can wait for that save.
    /// </summary>
    public abstract class DocumentCardController : Controller
    {
        /// <summary>
        /// The names of the header fields this request carried. A field the form did not send
        /// is left as the database has it; a field sent empty is the user clearing it.
        /// </summary>
        protected PostedFields PostedHeaderFields() =>
            new PostedFields(Request.HasFormContentType ? Request.Form.Keys : null);

        /// <summary>
        /// The header was stored; the fields the server owns go back to the card.
        /// A warning is for a change that went through but has a consequence the user cannot
        /// see from the header alone - swapping the customer under priced lines, say. It is
        /// not an error: the save happened, and the card says so as well as showing this.
        /// Reload asks for more than a patch: the save changed something the posted fields
        /// cannot carry back - a line's price, say, or a payer the page has no input for -
        /// so the browser re-fetches the whole card instead of writing values into it.
        /// </summary>
        protected IActionResult HeaderSaved(Dictionary<string, string?> fields, string? warning = null, bool reload = false) =>
            Json(new { saved = true, fields, warning, reload });

        /// <summary>A value the card refuses, reported next to the field that carried it.</summary>
        protected IActionResult HeaderInvalid()
        {
            var errors = ModelState
                .Where(entry => entry.Value != null && entry.Value.Errors.Count > 0)
                .ToDictionary(
                    entry => entry.Key,
                    entry => string.Join(" ", entry.Value!.Errors.Select(error => error.ErrorMessage)));

            return BadRequest(new { saved = false, message = "Chyba při ukládání", errors });
        }

        /// <summary>
        /// The change itself is refused - not because the value is unknown, but because the
        /// document no longer allows it (a partner swapped under existing lines, say).
        /// </summary>
        protected IActionResult HeaderRefused(string message, string? field = null) =>
            BadRequest(new
            {
                saved = false,
                message,
                errors = field == null
                    ? new Dictionary<string, string>()
                    : new Dictionary<string, string> { [field] = message }
            });

        protected IActionResult HeaderMissing() =>
            NotFound(new { saved = false, message = "Doklad nebyl nalezen." });

        /// <summary>The document can no longer be edited at all (posted, converted).</summary>
        protected IActionResult HeaderLocked(string message) =>
            Conflict(new { saved = false, message });
    }

    /// <summary>
    /// The field names one form post carried. Asking this before copying a value onto the
    /// stored header is what keeps a partial post from blanking the fields it says nothing
    /// about - the bug this guards against was a line action re-rendering a header whose
    /// fields the line's form never carried.
    /// </summary>
    public sealed class PostedFields
    {
        private readonly HashSet<string>? _names;

        public PostedFields(IEnumerable<string>? names)
        {
            _names = names == null
                ? null
                : new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Whether the form carried this field at all. Without a form - a GET, a body that is
        /// not a form - nothing counts as posted, so nothing is overwritten.
        /// </summary>
        public bool Has(string field) => _names != null && _names.Contains(field);
    }
}
