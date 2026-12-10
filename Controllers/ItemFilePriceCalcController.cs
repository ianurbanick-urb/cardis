using CARDIS.Authorization;
using CARDIS.Data;
using CARDIS.Models;
using CARDIS.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Controllers
{
    /// <summary>
    /// Setup → Cenotvorba: the rules that turn the manufacturer's catalogue into the
    /// prices on an item card. Also where a whole make is recalculated from, because the
    /// moment to re-run the calculation is right after changing what it does.
    /// </summary>
    [HasPermission(Permissions.SetupPricingView)]
    public class ItemFilePriceCalcController : Controller
    {
        private readonly CardisDbContext _context;
        private readonly IItemPriceCalcService _priceCalc;

        public ItemFilePriceCalcController(CardisDbContext context, IItemPriceCalcService priceCalc)
        {
            _context = context;
            _priceCalc = priceCalc;
        }

        public async Task<IActionResult> Index(string? make)
        {
            var makes = await _context.Makes.OrderBy(m => m.Code).Select(m => m.Code).ToListAsync();
            var selected = string.IsNullOrWhiteSpace(make) ? makes.FirstOrDefault() : make.Trim();

            ViewBag.Makes = makes;
            ViewBag.SelectedMake = selected;
            ViewBag.Groups = string.IsNullOrWhiteSpace(selected)
                ? new List<string>()
                : await _context.ItemGroups
                    .Where(g => g.Make_Code == selected)
                    .OrderBy(g => g.Code)
                    .Select(g => g.Code)
                    .ToListAsync();
            ViewBag.Categories = await _context.ItemPriceCategories
                .OrderBy(c => c.Code)
                .Select(c => c.Code)
                .ToListAsync();

            var rules = string.IsNullOrWhiteSpace(selected)
                ? new List<ItemFilePriceCalc>()
                : await _context.ItemFilePriceCalcs
                    .Where(r => r.Make_Code == selected)
                    .OrderBy(r => r.Item_Price_Base)
                    .ThenBy(r => r.Item_Group)
                    .ThenByDescending(r => r.Valid_From_Date)
                    .ThenBy(r => r.From_Old_Price)
                    .ToListAsync();

            return View(rules);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.SetupPricingEdit)]
        public async Task<IActionResult> Create(
            string make,
            string itemPriceBase,
            string? itemGroup,
            decimal fromOldPrice,
            DateOnly validFromDate,
            string itemPriceCategory,
            string calculationType,
            decimal factorPercent)
        {
            // An empty group is the rule's way of saying "every group", so a blank stays
            // blank rather than becoming a null the comparisons would have to allow for.
            var group = (itemGroup ?? "").Trim();

            var error = await ValidateAsync(make, itemPriceBase, itemPriceCategory, calculationType, factorPercent);

            if (error == null
                && await _context.ItemFilePriceCalcs.AnyAsync(r =>
                    r.Item_Price_Base == itemPriceBase
                    && r.Make_Code == make
                    && r.Item_Group == group
                    && r.From_Old_Price == fromOldPrice
                    && r.Valid_From_Date == validFromDate))
            {
                error = "Takové pravidlo už existuje - stejný cíl, skupina, pásmo i datum.";
            }

            if (error != null)
            {
                TempData["Error"] = error;

                return RedirectToAction(nameof(Index), new { make });
            }

            _context.ItemFilePriceCalcs.Add(new ItemFilePriceCalc
            {
                Item_Price_Base = itemPriceBase,
                Make_Code = make.Trim(),
                Item_Group = group,
                From_Old_Price = fromOldPrice,
                Valid_From_Date = validFromDate,
                Item_Price_Category = itemPriceCategory.Trim(),
                Calculation_Type = calculationType,
                Factor_Percent = factorPercent
            });

            await _context.SaveChangesAsync();

            return RedirectToAction(nameof(Index), new { make });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.SetupPricingEdit)]
        public async Task<IActionResult> Update(
            string make,
            string itemPriceBase,
            string? itemGroup,
            decimal fromOldPrice,
            DateOnly validFromDate,
            string itemPriceCategory,
            string calculationType,
            decimal factorPercent)
        {
            var group = (itemGroup ?? "").Trim();

            var rule = await _context.ItemFilePriceCalcs.FirstOrDefaultAsync(r =>
                r.Item_Price_Base == itemPriceBase
                && r.Make_Code == make
                && r.Item_Group == group
                && r.From_Old_Price == fromOldPrice
                && r.Valid_From_Date == validFromDate);

            if (rule == null)
            {
                return RedirectToAction(nameof(Index), new { make });
            }

            var error = await ValidateAsync(make, itemPriceBase, itemPriceCategory, calculationType, factorPercent);

            if (error != null)
            {
                TempData["Error"] = error;

                return RedirectToAction(nameof(Index), new { make });
            }

            rule.Item_Price_Category = itemPriceCategory.Trim();
            rule.Calculation_Type = calculationType;
            rule.Factor_Percent = factorPercent;

            await _context.SaveChangesAsync();

            return RedirectToAction(nameof(Index), new { make });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.SetupPricingEdit)]
        public async Task<IActionResult> Delete(
            string make, string itemPriceBase, string? itemGroup, decimal fromOldPrice, DateOnly validFromDate)
        {
            var group = (itemGroup ?? "").Trim();

            var rule = await _context.ItemFilePriceCalcs.FirstOrDefaultAsync(r =>
                r.Item_Price_Base == itemPriceBase
                && r.Make_Code == make
                && r.Item_Group == group
                && r.From_Old_Price == fromOldPrice
                && r.Valid_From_Date == validFromDate);

            if (rule != null)
            {
                _context.ItemFilePriceCalcs.Remove(rule);

                await _context.SaveChangesAsync();
            }

            return RedirectToAction(nameof(Index), new { make });
        }

        /// <summary>
        /// Re-runs the calculation over every item of the make. Its own right: changing one
        /// rule can move the price of fifty thousand parts.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.PricingRecalcMake)]
        public async Task<IActionResult> RecalculateMake(string make)
        {
            if (string.IsNullOrWhiteSpace(make))
            {
                return RedirectToAction(nameof(Index));
            }

            var result = await _priceCalc.RecalculateMakeAsync(make);

            TempData["Result"] = $"Značka {make}: prošlo {result.Examined} zboží, "
                + $"změněno {result.Changed}.";

            if (result.Warnings.Count > 0)
            {
                TempData["Error"] = "Upozornění: " + string.Join(" ", result.Warnings);
            }

            return RedirectToAction(nameof(Index), new { make });
        }

        private async Task<string?> ValidateAsync(
            string make, string itemPriceBase, string itemPriceCategory,
            string calculationType, decimal factorPercent)
        {
            if (string.IsNullOrWhiteSpace(make))
            {
                return "Vyberte značku.";
            }

            if (!ItemFilePriceCalc.PriceBases.Contains(itemPriceBase))
            {
                return "Neznámý cíl výpočtu.";
            }

            if (!ItemFilePriceCalc.CalculationTypes.Contains(calculationType))
            {
                return "Neznámý typ výpočtu.";
            }

            if (factorPercent < 0m)
            {
                return "Faktor nemůže být záporný - pro slevu zvolte Reduction.";
            }

            if (!await _context.ItemPriceCategories.AnyAsync(c => c.Code == itemPriceCategory))
            {
                return $"Cenová kategorie '{itemPriceCategory}' neexistuje.";
            }

            return null;
        }
    }
}
