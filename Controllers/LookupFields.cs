using Microsoft.AspNetCore.Mvc;

namespace CARDIS.Controllers
{
    /// <summary>
    /// Lookup-backed code fields (číselníky) are typed into type-ahead inputs, not picked
    /// from a dropdown, so whatever the user wrote arrives at the controller as-is. Every
    /// such field goes through here to be checked against its lookup table and normalised
    /// to the spelling that table stores, so a lowercase or oddly cased entry still ends up
    /// saved canonically.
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
    }
}
