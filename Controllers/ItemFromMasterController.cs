using CARDIS.Authorization;
using CARDIS.Models;
using CARDIS.Services;
using Microsoft.AspNetCore.Mvc;

namespace CARDIS.Controllers
{
    /// <summary>
    /// Creating a stock item out of the manufacturer's catalogue, from wherever an item
    /// number is being typed.
    ///
    /// Deliberately not part of the item card's controller: that one is behind Item.View,
    /// and the whole point of <see cref="ResolveTyped"/> is to answer somebody who may NOT
    /// create items with a sentence telling them so. Behind the card's permission they
    /// would get a bare 403 the field could only show as "wrong value", which is both
    /// untrue and no help.
    ///
    /// Both endpoints answer in JSON, because both are called from a code field in the
    /// middle of someone writing a document line - the page must not be navigated away
    /// from. The browser's own flow goes through these; a plain form post reaches the same
    /// service from the document controllers instead.
    /// </summary>
    public class ItemFromMasterController : Controller
    {
        private readonly IItemFromMasterService _fromMaster;

        public ItemFromMasterController(IItemFromMasterService fromMaster)
        {
            _fromMaster = fromMaster;
        }

        /// <summary>One catalogue row, picked deliberately, with the make already known.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.ItemCreateFromMaster)]
        public async Task<IActionResult> Create(string? makeCode, string? no)
        {
            var result = await _fromMaster.CreateAsync(makeCode, no);

            if (!result.Succeeded)
            {
                return Json(new
                {
                    ok = false,
                    message = result.Error,
                    warnings = result.Warnings
                });
            }

            return Json(new
            {
                ok = true,
                created = result.Created,
                message = result.Created
                    ? $"Zboží {result.Item!.Code} založeno z katalogu značky {result.Item.Make_Code}."
                    : null,
                warnings = result.Warnings,
                item = Shape(result.Item!)
            });
        }

        /// <summary>
        /// A number somebody typed that is not a stock item. One make in the catalogue and
        /// it is created without asking; several and the caller is told to choose; none and
        /// it is simply not found.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ResolveTyped(string? no)
        {
            var result = await _fromMaster.ResolveTypedNumberAsync(no);

            return Json(new
            {
                outcome = result.Outcome switch
                {
                    TypedNumberOutcome.Known => "known",
                    TypedNumberOutcome.Created => "created",
                    TypedNumberOutcome.Ambiguous => "ambiguous",
                    TypedNumberOutcome.NotAllowed => "notallowed",
                    TypedNumberOutcome.Failed => "failed",
                    _ => "notfound"
                },
                message = result.Message,
                warnings = result.Warnings,
                item = result.Item == null ? null : Shape(result.Item),
                candidates = result.Candidates.Select(c => new
                {
                    code = c.No_,
                    make = c.Make_Code,
                    description = c.Description,
                    makeDescription = c.Make_Description
                })
            });
        }

        /// <summary>
        /// The item as a lookup row, so the browser can carry on filling the line exactly
        /// as it would for one picked from the suggestions.
        /// </summary>
        private static object Shape(Item item) => new
        {
            code = item.Code,
            description = item.Description,
            extra = item.Item_Group,
            extra2 = item.Make_Code,
            number = (decimal?)null,
            isCatalogue = false
        };
    }
}
