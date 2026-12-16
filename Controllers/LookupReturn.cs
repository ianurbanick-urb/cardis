using Microsoft.AspNetCore.Mvc;

namespace CARDIS.Controllers
{
    /// <summary>
    /// Going to a card to make a record the document needed, and coming back with it.
    ///
    /// The search window sends returnUrl and returnField; the card hands them straight back
    /// out and, once the record has a number, redirects to that address with the number on
    /// it. The browser picks the field up from there and fills it in as if the row had been
    /// chosen from the window, so none of this has to know which document asked.
    /// </summary>
    public static class LookupReturn
    {
        /// <summary>The query parameter naming the input to fill in.</summary>
        public const string FieldParameter = "lookupField";

        /// <summary>The query parameter carrying the code that was made.</summary>
        public const string ValueParameter = "lookupValue";

        /// <summary>
        /// Forgets what arrived in the query string for these two.
        ///
        /// They are action parameters as well as view-model properties, and a tag helper
        /// renders the attempted value from ModelState in preference to the model's own. So
        /// a returnUrl that <see cref="Safe"/> threw away would be rendered back into the
        /// card's hidden field and posted on - harmless, because the post checks it again,
        /// but it means the card carries a URL it has already refused. Dropping the keys
        /// leaves the tag helper reading what the controller decided.
        /// </summary>
        public static void ForgetReturnInput(this Controller controller)
        {
            controller.ModelState.Remove("returnUrl");
            controller.ModelState.Remove("returnField");
            controller.ModelState.Remove(nameof(CARDIS.ViewModels.CustomerCardViewModel.ReturnUrl));
            controller.ModelState.Remove(nameof(CARDIS.ViewModels.CustomerCardViewModel.ReturnField));
        }

        /// <summary>
        /// The address, if it is one we are willing to go to. Only a local relative path:
        /// returnUrl arrives in a link, so an absolute one would make any card on this site
        /// a redirector to somebody else's, and a user who went there would have every
        /// reason to think they were still here.
        /// </summary>
        public static string? Safe(this Controller controller, string? returnUrl)
        {
            if (string.IsNullOrWhiteSpace(returnUrl))
            {
                return null;
            }

            var trimmed = returnUrl.Trim();

            return controller.Url.IsLocalUrl(trimmed) ? trimmed : null;
        }

        /// <summary>
        /// Back to the document, with what was made. Null when there is nowhere to go back
        /// to, which is every ordinary visit to the card.
        /// </summary>
        public static string? BuildTarget(
            this Controller controller, string? returnUrl, string? returnField, string? code)
        {
            var safe = controller.Safe(returnUrl);

            if (safe == null || string.IsNullOrWhiteSpace(returnField) || string.IsNullOrWhiteSpace(code))
            {
                return safe;
            }

            var separator = safe.Contains('?') ? '&' : '?';

            return safe
                + separator
                + FieldParameter + "=" + Uri.EscapeDataString(returnField.Trim())
                + "&" + ValueParameter + "=" + Uri.EscapeDataString(code.Trim());
        }
    }
}
