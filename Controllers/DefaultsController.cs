using System.Text.Json;
using CARDIS.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CARDIS.Controllers
{
    /// <summary>
    /// What a document would inherit from a customer, a vendor or an item, as JSON. The
    /// card calls this the moment something is picked so the form fills without waiting
    /// for a round trip through the database, but nothing here decides anything: the same
    /// <see cref="IDocumentDefaultsService"/> runs again when the document is saved, so a
    /// document written without this endpoint ends up the same.
    ///
    /// Signed in is enough. Choosing a customer is not the same as being allowed to see
    /// the sales module, and a salesperson who may write an order must be able to pick one.
    /// </summary>
    [Authorize]
    public class DefaultsController : Controller
    {
        /// <summary>
        /// The property names go out exactly as they are written, because they are the
        /// names of the form fields the answer is meant to fill. Camel-cased they would be
        /// 'vaT_Group_Code', which matches no input on any card.
        /// </summary>
        private static readonly JsonSerializerOptions FieldNames = new() { PropertyNamingPolicy = null };

        private readonly IDocumentDefaultsService _defaults;

        public DefaultsController(IDocumentDefaultsService defaults)
        {
            _defaults = defaults;
        }

        [HttpGet]
        public async Task<IActionResult> Customer(string? no)
        {
            var defaults = await _defaults.ForCustomerAsync(no);

            if (defaults == null)
            {
                return NotFound(new { message = $"Zákazník '{no}' neexistuje nebo je blokovaný." });
            }

            return Json(defaults, FieldNames);
        }

        [HttpGet]
        public async Task<IActionResult> Vendor(string? no)
        {
            var defaults = await _defaults.ForVendorAsync(no);

            if (defaults == null)
            {
                return NotFound(new { message = $"Dodavatel '{no}' neexistuje nebo je blokovaný." });
            }

            return Json(defaults, FieldNames);
        }

        /// <summary>
        /// A line's defaults. The document's own context has to come with the request: the
        /// VAT rate is a property of the header's general group crossed with the item's VAT
        /// group, so the item alone cannot answer it.
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> Item(
            string? no, string? type, string? generalGroup, string? location,
            string? priceTarget, string? salesPriceGroup, string? purchOrderType, DateOnly? documentDate)
        {
            // The price is only worked out when the card asks for one, by naming the field
            // it wants priced. A line being re-read for its groups leaves the price alone.
            var price = string.IsNullOrWhiteSpace(priceTarget)
                ? null
                : new LinePriceContext
                {
                    Target = priceTarget,
                    Sales_Price_Group = salesPriceGroup,
                    Purch_Order_Type = purchOrderType,
                    Document_Date = documentDate
                };

            var defaults = await _defaults.ForLineAsync(
                string.IsNullOrWhiteSpace(type) ? "Item" : type, no, generalGroup, location, price);

            if (defaults.Rejected)
            {
                return NotFound(new { message = defaults.Warning });
            }

            return Json(defaults, FieldNames);
        }
    }
}
