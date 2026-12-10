using CARDIS.Authorization;
using CARDIS.Data;
using CARDIS.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Controllers
{
    /// <summary>
    /// Setup → Cenotvorba: the rules that price a document line. Listed per make, because
    /// that is how they are written and how the group codes make sense.
    /// </summary>
    [HasPermission(Permissions.SetupPricingView)]
    public class ItemSalesPriceCalcController : Controller
    {
        private readonly CardisDbContext _context;

        public ItemSalesPriceCalcController(CardisDbContext context)
        {
            _context = context;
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
            ViewBag.PriceGroups = await _context.ItemSalesPriceGroups
                .OrderBy(g => g.Code).Select(g => g.Code).ToListAsync();
            ViewBag.OrderTypes = await _context.PurchOrderTypes
                .OrderBy(t => t.Code).Select(t => t.Code).ToListAsync();
            ViewBag.Categories = await _context.ItemPriceCategories
                .OrderBy(c => c.Code).Select(c => c.Code).ToListAsync();

            var rules = string.IsNullOrWhiteSpace(selected)
                ? new List<ItemSalesPriceCalc>()
                : await _context.ItemSalesPriceCalcs
                    .Where(r => r.Make_Code == selected)
                    .OrderBy(r => r.Price_Selection)
                    .ThenBy(r => r.Item_Sales_Price_Group)
                    .ThenBy(r => r.Item_Group)
                    .ThenByDescending(r => r.Valid_From_Date)
                    .ThenBy(r => r.From_Sales_Price)
                    .ToListAsync();

            return View(rules);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.SetupPricingEdit)]
        public async Task<IActionResult> Create(
            string make,
            string? salesPriceGroup,
            string? purchOrderType,
            string? itemGroup,
            decimal fromSalesPrice,
            DateOnly validFromDate,
            string priceSelection,
            string itemPriceBase,
            decimal surchargePercent,
            decimal discountPercent,
            DateOnly? validToDate,
            string? itemPriceCategory)
        {
            // Blank in a selector means "all of them"; the table stores that as an empty
            // string, not a null, so that is what goes in.
            var group = (salesPriceGroup ?? "").Trim();
            var orderType = (purchOrderType ?? "").Trim();
            var parts = (itemGroup ?? "").Trim();

            var error = await ValidateAsync(
                make, priceSelection, itemPriceBase, surchargePercent, discountPercent,
                validFromDate, validToDate, itemPriceCategory);

            if (error == null
                && await _context.ItemSalesPriceCalcs.AnyAsync(r =>
                    r.Item_Sales_Price_Group == group
                    && r.Make_Code == make
                    && r.Purch_Order_Type == orderType
                    && r.Item_Group == parts
                    && r.From_Sales_Price == fromSalesPrice
                    && r.Valid_From_Date == validFromDate
                    && r.Price_Selection == priceSelection))
            {
                error = "Takové pravidlo už existuje.";
            }

            if (error != null)
            {
                TempData["Error"] = error;

                return RedirectToAction(nameof(Index), new { make });
            }

            _context.ItemSalesPriceCalcs.Add(new ItemSalesPriceCalc
            {
                Item_Sales_Price_Group = group,
                Make_Code = make.Trim(),
                Purch_Order_Type = orderType,
                Item_Group = parts,
                From_Sales_Price = fromSalesPrice,
                Valid_From_Date = validFromDate,
                Price_Selection = priceSelection,
                Item_Price_Base = itemPriceBase,
                Surcharge_Percent = surchargePercent,
                Discount_Percent = discountPercent,
                Valid_To_Date = validToDate,
                Item_Price_Category = string.IsNullOrWhiteSpace(itemPriceCategory)
                    ? null
                    : itemPriceCategory.Trim()
            });

            await _context.SaveChangesAsync();

            return RedirectToAction(nameof(Index), new { make });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.SetupPricingEdit)]
        public async Task<IActionResult> Update(
            string make,
            string? salesPriceGroup,
            string? purchOrderType,
            string? itemGroup,
            decimal fromSalesPrice,
            DateOnly validFromDate,
            string priceSelection,
            string itemPriceBase,
            decimal surchargePercent,
            decimal discountPercent,
            DateOnly? validToDate,
            string? itemPriceCategory)
        {
            var group = (salesPriceGroup ?? "").Trim();
            var orderType = (purchOrderType ?? "").Trim();
            var parts = (itemGroup ?? "").Trim();

            var rule = await _context.ItemSalesPriceCalcs.FirstOrDefaultAsync(r =>
                r.Item_Sales_Price_Group == group
                && r.Make_Code == make
                && r.Purch_Order_Type == orderType
                && r.Item_Group == parts
                && r.From_Sales_Price == fromSalesPrice
                && r.Valid_From_Date == validFromDate
                && r.Price_Selection == priceSelection);

            if (rule == null)
            {
                return RedirectToAction(nameof(Index), new { make });
            }

            var error = await ValidateAsync(
                make, priceSelection, itemPriceBase, surchargePercent, discountPercent,
                validFromDate, validToDate, itemPriceCategory);

            if (error != null)
            {
                TempData["Error"] = error;

                return RedirectToAction(nameof(Index), new { make });
            }

            rule.Item_Price_Base = itemPriceBase;
            rule.Surcharge_Percent = surchargePercent;
            rule.Discount_Percent = discountPercent;
            rule.Valid_To_Date = validToDate;
            rule.Item_Price_Category = string.IsNullOrWhiteSpace(itemPriceCategory)
                ? null
                : itemPriceCategory.Trim();

            await _context.SaveChangesAsync();

            return RedirectToAction(nameof(Index), new { make });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.SetupPricingEdit)]
        public async Task<IActionResult> Delete(
            string make,
            string? salesPriceGroup,
            string? purchOrderType,
            string? itemGroup,
            decimal fromSalesPrice,
            DateOnly validFromDate,
            string priceSelection)
        {
            var group = (salesPriceGroup ?? "").Trim();
            var orderType = (purchOrderType ?? "").Trim();
            var parts = (itemGroup ?? "").Trim();

            var rule = await _context.ItemSalesPriceCalcs.FirstOrDefaultAsync(r =>
                r.Item_Sales_Price_Group == group
                && r.Make_Code == make
                && r.Purch_Order_Type == orderType
                && r.Item_Group == parts
                && r.From_Sales_Price == fromSalesPrice
                && r.Valid_From_Date == validFromDate
                && r.Price_Selection == priceSelection);

            if (rule != null)
            {
                _context.ItemSalesPriceCalcs.Remove(rule);

                await _context.SaveChangesAsync();
            }

            return RedirectToAction(nameof(Index), new { make });
        }

        private async Task<string?> ValidateAsync(
            string make, string priceSelection, string itemPriceBase,
            decimal surcharge, decimal discount,
            DateOnly validFrom, DateOnly? validTo, string? category)
        {
            if (string.IsNullOrWhiteSpace(make))
            {
                return "Vyberte značku.";
            }

            if (!ItemSalesPriceCalc.PriceSelections.Contains(priceSelection))
            {
                return "Neznámé cílové pole.";
            }

            if (!ItemSalesPriceCalc.PriceBases.Contains(itemPriceBase))
            {
                return "Neznámý základ ceny.";
            }

            if (discount is < 0m or > 100m)
            {
                return "Sleva musí být mezi 0 a 100 %.";
            }

            if (surcharge < 0m)
            {
                return "Přirážka nemůže být záporná.";
            }

            if (validTo != null && validTo < validFrom)
            {
                return "Platnost do nemůže být dřív než platnost od.";
            }

            if (!string.IsNullOrWhiteSpace(category)
                && !await _context.ItemPriceCategories.AnyAsync(c => c.Code == category))
            {
                return $"Cenová kategorie '{category}' neexistuje.";
            }

            return null;
        }
    }
}
