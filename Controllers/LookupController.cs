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
    /// itself is allowed to show (blocked records, the user's locations, a catalogue only
    /// somebody with the right to create items may pick from) is enforced inside each
    /// lookup's query instead.
    /// </summary>
    [Authorize]
    public class LookupController : Controller
    {
        /// <summary>
        /// How many rows of a second source are offered. Short on purpose: these are rows
        /// that do not exist yet, and a catalogue will happily match thousands.
        /// </summary>
        private const int CatalogueLimit = 20;

        private readonly LookupService _lookups;
        private readonly ICurrentUserService _currentUser;

        public LookupController(LookupService lookups, ICurrentUserService currentUser)
        {
            _lookups = lookups;
            _currentUser = currentUser;
        }

        [HttpGet]
        public async Task<IActionResult> Search(string entity, string? q = null, int skip = 0,
            int take = LookupService.DefaultSuggestionCount, string? filter = null,
            string? scope = null)
        {
            var definition = LookupService.Find(entity);

            if (definition == null)
            {
                return NotFound(new { error = $"Číselník '{entity}' není registrován." });
            }

            skip = Math.Max(skip, 0);
            take = Math.Clamp(take, 1, LookupService.ModalPageSize);

            // The search window searches wider than the type-ahead does, and says so.
            var wide = string.Equals(scope, "modal", StringComparison.OrdinalIgnoreCase);

            // One row over the asked-for page, so the window knows whether to keep loading
            // without a second count query.
            var rows = await _lookups.SearchAsync(definition, q, skip, take + 1, filter);
            var hasMore = rows.Count > take;

            // Rows that would be created on being picked. Only ever offered on the first
            // page: they sit under the table's own rows, not interleaved with them.
            var catalogue = definition.CatalogueQuery != null && skip == 0
                ? await _lookups.SearchCatalogueAsync(
                    definition, q, wide ? CatalogueLimit : LookupService.DefaultSuggestionCount,
                    filter, wide)
                : new List<CARDIS.Models.LookupRow>();

            // Whether this user may make one of these, decided here rather than in the
            // browser: the window only draws what it is told it may draw, and the card the
            // button leads to asks the same question again when it is opened.
            var mayCreate = definition.CreateUrl != null
                && (definition.CreatePermission == null
                    || _currentUser.HasPermission(definition.CreatePermission));

            return Json(new
            {
                title = definition.Title,
                columns = definition.Columns.Select(c => new { field = c.Field, title = c.Title }),
                hasMore,
                catalogueLabel = definition.CatalogueLabel,
                createFrom = definition.CreateFromAction,
                allowCreate = mayCreate,
                createUrl = mayCreate ? definition.CreateUrl : null,
                createLabel = mayCreate ? definition.CreateLabel : null,
                items = rows.Take(take).Select(Shape),
                catalogue = catalogue.Select(Shape)
            });
        }

        private static object Shape(CARDIS.Models.LookupRow row) => new
        {
            code = row.Code,
            description = row.Description,
            extra = row.Extra,
            extra2 = row.Extra2,
            number = row.Number,
            isCatalogue = row.IsCatalogue
        };
    }
}
