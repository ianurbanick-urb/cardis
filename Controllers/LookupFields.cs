using CARDIS.Services;
using Microsoft.AspNetCore.Mvc;

namespace CARDIS.Controllers
{
    /// <summary>What a document line's No. turned out to be.</summary>
    public class LineNoResult
    {
        /// <summary>True when the line can go ahead with <see cref="Code"/>.</summary>
        public bool IsKnown { get; set; }

        /// <summary>The code as its table spells it.</summary>
        public string? Code { get; set; }

        /// <summary>Why the line cannot go ahead, in words for the user.</summary>
        public string? Error { get; set; }

        /// <summary>Something that happened on the way and is worth saying.</summary>
        public string? Notice { get; set; }

        public List<string> Warnings { get; } = new();
    }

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
        /// A document line's No., checked the way the card's own type-ahead checks it, and
        /// for an item not stocked yet, created out of the manufacturer's catalogue.
        ///
        /// This is the server having the last word. The browser creates the item before it
        /// fills the line in, but a form posted with no scripting at all - or by an import,
        /// or by hand - arrives here with nothing created, and has to come out the same.
        /// The one case it cannot settle alone is a number the catalogue holds under more
        /// than one make: nobody can guess which, so it is refused and says so.
        ///
        /// <paramref name="entity"/> is already mapped from the line's type by the caller,
        /// because which types a document offers differs by document: a purchase line may
        /// name a vehicle model, a service line may name labour, and neither of those means
        /// anything on the other.
        /// </summary>
        public static async Task<LineNoResult> ResolveLineEntityAsync(
            this Controller controller, string? entity, string? typedNo)
        {
            if (entity == null)
            {
                // A line type with no code table behind it - a comment line - keeps
                // whatever was typed.
                return new LineNoResult
                {
                    IsKnown = true,
                    Code = string.IsNullOrWhiteSpace(typedNo) ? null : typedNo
                };
            }

            var (isKnown, code) = await LookupsOf(controller).ResolveAsync(entity, typedNo, null);

            if (isKnown || entity != "Item")
            {
                return new LineNoResult { IsKnown = isKnown, Code = code };
            }

            var fromMaster = controller.HttpContext.RequestServices
                .GetRequiredService<IItemFromMasterService>();

            var resolved = await fromMaster.ResolveTypedNumberAsync(typedNo);

            var result = new LineNoResult();

            result.Warnings.AddRange(resolved.Warnings);

            switch (resolved.Outcome)
            {
                case TypedNumberOutcome.Known:
                    result.IsKnown = true;
                    result.Code = resolved.Item!.Code;
                    break;

                case TypedNumberOutcome.Created:
                    result.IsKnown = true;
                    result.Code = resolved.Item!.Code;
                    result.Notice = resolved.Message;
                    break;

                case TypedNumberOutcome.NotFound:
                    // Left to the caller's own wording, which names the lookup.
                    result.IsKnown = false;
                    break;

                default:
                    result.Error = resolved.Message;
                    break;
            }

            return result;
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
