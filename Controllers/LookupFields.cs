using CARDIS.Services;
using Microsoft.AspNetCore.Mvc;

namespace CARDIS.Controllers
{
    /// <summary>
    /// Lookup-backed code fields (číselníky) are typed into the &lt;lookup&gt; element, not
    /// picked from a fixed dropdown, so whatever the user wrote arrives at the controller
    /// as-is. Every such field goes through here to be checked and normalised to the
    /// spelling its table stores.
    ///
    /// The check runs against the same <see cref="LookupDefinition"/> the field offered its
    /// suggestions from, so the two can never disagree: a blocked part or a location the
    /// user may not work at is refused here exactly because it was never offered there.
    /// </summary>
    public static class LookupFields
    {
        /// <summary>
        /// Looks <paramref name="typed"/> up with <paramref name="findCode"/>. An empty value
        /// is valid and resolves to null; a value the lookup does not know gives IsKnown =
        /// false, with Code left null.
        /// </summary>
        public static async Task<(bool IsKnown, string? Code)> ResolveAsync(string? typed, Func<string, Task<string?>> findCode)
        {
            if (string.IsNullOrWhiteSpace(typed))
            {
                return (true, null);
            }

            var code = await findCode(typed.Trim());

            return (code != null, code);
        }

        /// <summary>The same, against a registered lookup.</summary>
        public static Task<(bool IsKnown, string? Code)> ResolveAsync(
            this Controller controller, string entityKey, string? typed, string? filter = null) =>
            LookupsOf(controller).ResolveAsync(entityKey, typed, filter);

        /// <summary>
        /// The same lookup, for a field bound to a view model: an unknown value is reported
        /// on <paramref name="field"/> in ModelState and handed back unchanged, so the card
        /// re-renders showing what the user typed next to the error.
        /// </summary>
        public static async Task<string?> ResolveOrInvalidAsync(this Controller controller, string? typed, string field, Func<string, Task<string?>> findCode)
        {
            var (isKnown, code) = await ResolveAsync(typed, findCode);

            if (!isKnown)
            {
                controller.ModelState.AddModelError(field, $"'{typed}' není v číselníku.");
                return typed;
            }

            return code;
        }

        /// <summary>
        /// The model-bound check against a registered lookup - the form the controllers
        /// use. The message names the lookup, because "není v číselníku" on its own leaves
        /// the user guessing which one.
        /// </summary>
        public static async Task<string?> ResolveOrInvalidAsync(
            this Controller controller, string? typed, string field, string entityKey, string? filter = null)
        {
            var (isKnown, code) = await LookupsOf(controller).ResolveAsync(entityKey, typed, filter);

            if (!isKnown)
            {
                var title = LookupService.Find(entityKey)?.Title ?? entityKey;

                controller.ModelState.AddModelError(field, $"'{typed}' není v číselníku {title}.");
                return typed;
            }

            return code;
        }

        /// <summary>
        /// Taken from the request rather than the constructor on purpose: validating code
        /// fields is something every card does, and threading one more dependency through
        /// nine controllers to say so would obscure more than it explains.
        /// </summary>
        private static LookupService LookupsOf(Controller controller) =>
            controller.HttpContext.RequestServices.GetRequiredService<LookupService>();
    }
}
