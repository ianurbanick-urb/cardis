using CARDIS.Authorization;
using CARDIS.Data;
using CARDIS.Models;
using CARDIS.Services;
using CARDIS.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Controllers
{
    /// <summary>
    /// The stock item card: the part as the dealer keeps it, with the three prices the
    /// calculation fills in. The manufacturer's catalogue lives on the Item Master page;
    /// this is what was taken from it and stocked.
    ///
    /// Paged at the database the same way the catalogue is - a dealer's own item list is
    /// smaller, but there is no reason to read it whole.
    /// </summary>
    [HasPermission(Permissions.ItemView)]
    public class ItemsController : Controller
    {
        private const int PageSize = 50;

        private readonly CardisDbContext _context;
        private readonly IItemPriceCalcService _priceCalc;
        private readonly IDeletionGuard _deletionGuard;

        public ItemsController(
            CardisDbContext context, IItemPriceCalcService priceCalc, IDeletionGuard deletionGuard)
        {
            _context = context;
            _priceCalc = priceCalc;
            _deletionGuard = deletionGuard;
        }

        public async Task<IActionResult> Index(string? make, string? search, int page = 1)
        {
            if (page < 1)
            {
                page = 1;
            }

            var query = _context.Items.AsNoTracking().AsQueryable();

            if (!string.IsNullOrWhiteSpace(make))
            {
                query = query.Where(i => i.Make_Code == make);
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();

                query = query.Where(i => i.Code.StartsWith(term)
                    || (i.Description != null && i.Description.Contains(term)));
            }

            // One row past the page answers "is there more" without counting the table.
            var rows = await query
                .OrderBy(i => i.Code)
                .Skip((page - 1) * PageSize)
                .Take(PageSize + 1)
                .Select(i => new ItemListRowViewModel
                {
                    Code = i.Code,
                    Description = i.Description,
                    Make_Code = i.Make_Code,
                    Item_Group = i.Item_Group,
                    Base_Unit_of_Measure = i.Base_Unit_of_Measure,
                    Unit_Price = i.Unit_Price,
                    Unit_Cost = i.Unit_Cost,
                    List_Price = i.List_Price,
                    Blocked = i.Blocked
                })
                .ToListAsync();

            var vm = new ItemListViewModel
            {
                Make = make,
                Search = search,
                Page = page,
                HasNextPage = rows.Count > PageSize,
                Rows = rows.Take(PageSize).ToList()
            };

            ViewBag.Makes = await _context.Makes.OrderBy(m => m.Code).Select(m => m.Code).ToListAsync();

            return View(vm);
        }

        [HasPermission(Permissions.ItemEdit)]
        public IActionResult New()
        {
            return View("Card", new ItemCardViewModel { IsNew = true });
        }

        public async Task<IActionResult> Card(string code)
        {
            var item = await _context.Items.AsNoTracking().FirstOrDefaultAsync(i => i.Code == code);

            if (item == null)
            {
                return NotFound();
            }

            // Why Smazat cannot be pressed, from the same guard that would refuse the post.
            ViewBag.DeleteRefusal = (await _deletionGuard.CheckRecordAsync(
                DeletionEntities.Item, item.Code)).Message;

            return View(await ToViewModelAsync(item));
        }

        /// <summary>
        /// Takes the stock card out. Only the card: the catalogue row it was created from and
        /// the manufacturer's prices under it are not the dealer's to throw away. An item used
        /// anywhere - a document, a stock movement, a reservation, the worksheet - is refused,
        /// and the refusal offers the Blocked flag instead.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.ItemDelete)]
        public async Task<IActionResult> Delete(string code)
        {
            var outcome = await _deletionGuard.DeleteRecordAsync(DeletionEntities.Item, code);

            if (!outcome.Success)
            {
                TempData["PostError"] = outcome.Message;

                // Somebody deleted it first. Sending the user back to the card would answer
                // 404 and the message would be lost with it, so the list says what happened.
                if (outcome.TargetMissing)
                {
                    return RedirectToAction("Index");
                }

                return RedirectToAction(nameof(Card), new { code });
            }

            TempData["PostSuccess"] = outcome.Message;

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.ItemEdit)]
        public async Task<IActionResult> Card(ItemCardViewModel vm)
        {
            await ValidateLookupFieldsAsync(vm);

            var existing = string.IsNullOrWhiteSpace(vm.OriginalCode)
                ? null
                : await _context.Items.FirstOrDefaultAsync(i => i.Code == vm.OriginalCode);

            if (existing == null && await _context.Items.AnyAsync(i => i.Code == vm.Code))
            {
                ModelState.AddModelError(nameof(vm.Code), $"Zboží '{vm.Code}' už existuje.");
            }

            if (!ModelState.IsValid)
            {
                vm.CatalogPrices = await CatalogPricesAsync(vm.Make_Code, vm.Code);

                return View(vm);
            }

            var item = existing ?? new Item();

            item.Code = vm.Code.Trim();
            item.Description = vm.Description;
            item.Make_Code = vm.Make_Code;
            item.Item_Group = vm.Item_Group;
            item.Product_Group = vm.Product_Group;
            item.VAT_Group = vm.VAT_Group;
            item.Base_Unit_of_Measure = vm.Base_Unit_of_Measure;
            item.Item_Type = ItemTypes.OrDefault(vm.Item_Type);
            item.Vendor_No = vm.Vendor_No;
            item.Blocked = vm.Blocked;
            item.Unit_Price = vm.Unit_Price;
            item.Unit_Cost = vm.Unit_Cost;
            item.List_Price = vm.List_Price;

            if (existing == null)
            {
                _context.Items.Add(item);
            }

            await _context.SaveChangesAsync();

            return RedirectToAction(nameof(Card), new { code = item.Code });
        }

        /// <summary>
        /// Re-reads the manufacturer's price list and writes what came out different. Its
        /// own right, because it overwrites prices somebody may have set by hand.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.PricingRecalcItem)]
        public async Task<IActionResult> Recalculate(string code)
        {
            var item = await _context.Items.FirstOrDefaultAsync(i => i.Code == code);

            if (item == null)
            {
                return NotFound();
            }

            var result = await _priceCalc.ApplyAsync(item);

            if (result.HasChanges)
            {
                await _context.SaveChangesAsync();

                TempData["Result"] = "Přepočteno: " + string.Join(", ",
                    result.Changed.Select(c => $"{c.Key} = {c.Value:N2}"));
            }
            else
            {
                TempData["Result"] = "Přepočet neskončil žádnou změnou.";
            }

            if (result.Warnings.Count > 0)
            {
                TempData["Error"] = string.Join(" ", result.Warnings);
            }

            return RedirectToAction(nameof(Card), new { code });
        }

        private async Task<ItemCardViewModel> ToViewModelAsync(Item item)
        {
            return new ItemCardViewModel
            {
                IsNew = false,
                OriginalCode = item.Code,
                Code = item.Code,
                Description = item.Description,
                Make_Code = item.Make_Code,
                Item_Group = item.Item_Group,
                Product_Group = item.Product_Group,
                VAT_Group = item.VAT_Group,
                Base_Unit_of_Measure = item.Base_Unit_of_Measure,
                Item_Type = item.Item_Type,
                Vendor_No = item.Vendor_No,
                Blocked = item.Blocked == true,
                Unit_Price = item.Unit_Price,
                Unit_Cost = item.Unit_Cost,
                List_Price = item.List_Price,
                CatalogPrices = await CatalogPricesAsync(item.Make_Code, item.Code)
            };
        }

        /// <summary>
        /// What the catalogue says today, one row per category - shown on the card so the
        /// figures a recalculation would work from are visible before pressing it.
        /// </summary>
        private async Task<List<ItemCatalogPriceViewModel>> CatalogPricesAsync(string? makeCode, string? itemNo)
        {
            if (string.IsNullOrWhiteSpace(makeCode) || string.IsNullOrWhiteSpace(itemNo))
            {
                return new List<ItemCatalogPriceViewModel>();
            }

            var today = DateOnly.FromDateTime(DateTime.Today);

            var rows = await _context.ItemMasterPrices
                .AsNoTracking()
                .Where(p => p.Make_Code == makeCode
                            && p.Item_No == itemNo
                            && p.Valid_From_Date <= today
                            && (p.Valid_To_Date == null || p.Valid_To_Date >= today))
                .ToListAsync();

            return rows
                .GroupBy(p => p.Item_Price_Category)
                .Select(g => g.OrderByDescending(p => p.Valid_From_Date).First())
                .OrderBy(p => p.Item_Price_Category)
                .Select(p => new ItemCatalogPriceViewModel
                {
                    Item_Price_Category = p.Item_Price_Category,
                    Unit_Price = p.Qty_per_Price_Indication == 0m
                        ? p.Price
                        : Math.Round(p.Price / p.Qty_per_Price_Indication, 2, MidpointRounding.AwayFromZero),
                    Valid_From_Date = p.Valid_From_Date,
                    Valid_To_Date = p.Valid_To_Date
                })
                .ToList();
        }

        // Each of these is a type-ahead over a code table, so what was typed is checked and
        // normalised to the code as that table spells it.
        private async Task ValidateLookupFieldsAsync(ItemCardViewModel vm)
        {
            vm.Make_Code = await this.ResolveOrInvalidAsync(vm.Make_Code, nameof(vm.Make_Code), "Make");
            vm.Product_Group = await this.ResolveOrInvalidAsync(vm.Product_Group, nameof(vm.Product_Group), "ProductGroup");
            vm.VAT_Group = await this.ResolveOrInvalidAsync(vm.VAT_Group, nameof(vm.VAT_Group), "VatGroup");
            vm.Base_Unit_of_Measure = await this.ResolveOrInvalidAsync(
                vm.Base_Unit_of_Measure, nameof(vm.Base_Unit_of_Measure), "UnitOfMeasure");

            vm.Vendor_No = await this.ResolveOrInvalidAsync(vm.Vendor_No, nameof(vm.Vendor_No), "Vendor");

            // The group belongs to the make, so it is checked against that make's list.
            vm.Item_Group = await this.ResolveOrInvalidAsync(
                vm.Item_Group, nameof(vm.Item_Group), "ItemGroup", vm.Make_Code);
        }
    }
}
