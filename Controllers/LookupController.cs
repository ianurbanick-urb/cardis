using CARDIS.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CARDIS.Controllers
{
    /// <summary>
    /// The one endpoint every code field reads from.
    ///
    /// Signing in is all it asks for. Picking a customer is not reading the customer
    /// module - a parts seller with no rights to Zákazníci still has to be able to name one
    /// on an invoice - so module rights are deliberately not checked here. What the data
    /// itself is allowed to show (blocked records, the user's locations) is enforced inside
    /// each lookup's query instead.
    /// </summary>
    [Authorize]
    public class LookupController : Controller
    {
        private readonly LookupService _lookups;

        public LookupController(LookupService lookups)
        {
            _lookups = lookups;
        }

        [HttpGet]
        public async Task<IActionResult> Search(string entity, string? q = null, int skip = 0,
            int take = LookupService.DefaultSuggestionCount, string? filter = null)
        {
            var definition = LookupService.Find(entity);

            if (definition == null)
            {
                return NotFound(new { error = $"Číselník '{entity}' není registrován." });
            }

            skip = Math.Max(skip, 0);
            take = Math.Clamp(take, 1, LookupService.ModalPageSize);

            // One row over the asked-for page, so the window knows whether to keep loading
            // without a second count query.
            var rows = await _lookups.SearchAsync(definition, q, skip, take + 1, filter);
            var hasMore = rows.Count > take;

            return Json(new
            {
                title = definition.Title,
                columns = definition.Columns.Select(c => new { field = c.Field, title = c.Title }),
                hasMore,
                items = rows.Take(take).Select(r => new
                {
                    code = r.Code,
                    description = r.Description,
                    extra = r.Extra,
                    extra2 = r.Extra2,
                    number = r.Number
                })
            });
        }
    }
}
