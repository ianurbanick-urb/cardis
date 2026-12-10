using CARDIS.Authorization;
using CARDIS.Data;
using CARDIS.Models;
using CARDIS.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Controllers
{
    /// <summary>
    /// The manufacturer's parts catalogue: what a part is called, what it replaces, what it
    /// costs in the price list. Stock items are created from it; it holds no quantities.
    ///
    /// Every read is paged at the database. The catalogue arrives from Navision whole and
    /// can run to hundreds of thousands of rows, so nothing here ever materialises a table
    /// or counts one.
    /// </summary>
    [HasPermission(Permissions.ItemMasterView)]
    public class ItemMasterController : Controller
    {
        private const int PageSize = 50;

        private readonly CardisDbContext _context;

        public ItemMasterController(CardisDbContext context)
        {
            _context = context;
        }

        public async Task<IActionResult> Index(string? make, string? search, int page = 1)
        {
            if (page < 1)
            {
                page = 1;
            }

            var query = _context.ItemMasters.AsNoTracking().AsQueryable();

            if (!string.IsNullOrWhiteSpace(make))
            {
                query = query.Where(m => m.Make_Code == make);
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();

                // Number first and by prefix: that is how a part number is quoted, and it
                // is the one of the three that can seek an index.
                query = query.Where(m => m.No_.StartsWith(term)
                    || (m.Search_Description != null && m.Search_Description.Contains(term))
                    || (m.Description != null && m.Description.Contains(term)));
            }

            // One row beyond the page, so "is there a next page" is answered without a
            // COUNT(*) over the catalogue.
            var rows = await query
                .OrderBy(m => m.Make_Code)
                .ThenBy(m => m.No_)
                .Skip((page - 1) * PageSize)
                .Take(PageSize + 1)
                .Select(m => new ItemMasterListRowViewModel
                {
                    Make_Code = m.Make_Code,
                    No_ = m.No_,
                    Description = m.Description,
                    Search_Description = m.Search_Description,
                    Product_Group = m.Product_Group,
                    Base_Unit_of_Measure = m.Base_Unit_of_Measure,
                    Blocked = m.Blocked
                })
                .ToListAsync();

            var vm = new ItemMasterListViewModel
            {
                Make = make,
                Search = search,
                Page = page,
                PageSize = PageSize,
                HasNextPage = rows.Count > PageSize,
                Rows = rows.Take(PageSize).ToList()
            };

            return View(vm);
        }

        [HasPermission(Permissions.ItemMasterEdit)]
        public IActionResult New(string? make)
        {
            return View("Card", new ItemMasterCardViewModel
            {
                Make_Code = make ?? "",
                Base_Unit_of_Measure = "KS"
            });
        }

        public async Task<IActionResult> Card(string makeCode, string no)
        {
            var part = await _context.ItemMasters
                .AsNoTracking()
                .FirstOrDefaultAsync(m => m.Make_Code == makeCode && m.No_ == no);

            if (part == null)
            {
                return NotFound();
            }

            var vm = ToViewModel(part);

            await LoadPricesAsync(vm);

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.ItemMasterEdit)]
        public async Task<IActionResult> Card(ItemMasterCardViewModel vm)
        {
            var isNew = vm.IsNew;

            await ValidateLookupFieldsAsync(vm);

            if (isNew
                && !string.IsNullOrWhiteSpace(vm.Make_Code)
                && !string.IsNullOrWhiteSpace(vm.No_)
                && await _context.ItemMasters.AnyAsync(m => m.Make_Code == vm.Make_Code && m.No_ == vm.No_))
            {
                ModelState.AddModelError(nameof(vm.No_), "Díl s tímto číslem už u této značky existuje.");
            }

            if (!ModelState.IsValid)
            {
                await LoadPricesAsync(vm);

                return View(vm);
            }

            ItemMaster part;

            if (isNew)
            {
                part = new ItemMaster { Make_Code = vm.Make_Code, No_ = vm.No_ };
                _context.ItemMasters.Add(part);
            }
            else
            {
                var existing = await _context.ItemMasters
                    .FirstOrDefaultAsync(m => m.Make_Code == vm.OriginalMakeCode && m.No_ == vm.OriginalNo);

                if (existing == null)
                {
                    return NotFound();
                }

                part = existing;
            }

            part.Description = vm.Description;
            part.Description_2 = vm.Description_2;
            part.Search_Description = vm.Search_Description;
            part.Base_Unit_of_Measure = vm.Base_Unit_of_Measure;
            part.Item_Group = vm.Item_Group;
            part.Product_Group = vm.Product_Group;
            part.VAT_Group = vm.VAT_Group;
            part.Replaced_No = vm.Replaced_No;
            part.Alternative_No = vm.Alternative_No;
            part.Minimum_Quantity = vm.Minimum_Quantity;
            part.Weight = vm.Weight;
            part.Gross_Weight = vm.Gross_Weight;
            part.Vehicle_Type = vm.Vehicle_Type;
            part.Vendor_No = vm.Vendor_No;
            part.Blocked = vm.Blocked;
            part.Last_Date_Modified = DateOnly.FromDateTime(DateTime.Today);

            await _context.SaveChangesAsync();

            return RedirectToAction(nameof(Card), new { makeCode = part.Make_Code, no = part.No_ });
        }

        // ====================================================================
        // The price list under the card
        // ====================================================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.ItemMasterEdit)]
        public async Task<IActionResult> AddPrice(
            string makeCode, string no, string category,
            DateOnly validFrom, DateOnly? validTo, decimal price, decimal qtyPerPrice)
        {
            if (!await _context.ItemMasters.AnyAsync(m => m.Make_Code == makeCode && m.No_ == no))
            {
                return NotFound();
            }

            var error = await ValidatePriceAsync(makeCode, no, category, validFrom, validTo, price, qtyPerPrice, null);

            if (error != null)
            {
                TempData["PriceError"] = error;

                return RedirectToAction(nameof(Card), new { makeCode, no });
            }

            _context.ItemMasterPrices.Add(new ItemMasterPrice
            {
                Make_Code = makeCode,
                Item_No = no,
                Item_Price_Category = category,
                Valid_From_Date = validFrom,
                Valid_To_Date = validTo,
                Price = price,
                Qty_per_Price_Indication = qtyPerPrice
            });

            await _context.SaveChangesAsync();

            return RedirectToAction(nameof(Card), new { makeCode, no });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.ItemMasterEdit)]
        public async Task<IActionResult> UpdatePrice(
            string makeCode, string no, string category, DateOnly originalValidFrom,
            DateOnly validFrom, DateOnly? validTo, decimal price, decimal qtyPerPrice)
        {
            var existing = await FindPriceAsync(makeCode, no, category, originalValidFrom);

            if (existing == null)
            {
                return NotFound();
            }

            var error = await ValidatePriceAsync(
                makeCode, no, category, validFrom, validTo, price, qtyPerPrice, originalValidFrom);

            if (error != null)
            {
                TempData["PriceError"] = error;

                return RedirectToAction(nameof(Card), new { makeCode, no });
            }

            if (existing.Valid_From_Date != validFrom)
            {
                // Valid_From_Date is part of the key, so moving the start of a validity is
                // a different row rather than an edit of this one.
                _context.ItemMasterPrices.Remove(existing);

                _context.ItemMasterPrices.Add(new ItemMasterPrice
                {
                    Make_Code = makeCode,
                    Item_No = no,
                    Item_Price_Category = category,
                    Valid_From_Date = validFrom,
                    Valid_To_Date = validTo,
                    Price = price,
                    Qty_per_Price_Indication = qtyPerPrice
                });
            }
            else
            {
                existing.Valid_To_Date = validTo;
                existing.Price = price;
                existing.Qty_per_Price_Indication = qtyPerPrice;
            }

            await _context.SaveChangesAsync();

            return RedirectToAction(nameof(Card), new { makeCode, no });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.ItemMasterEdit)]
        public async Task<IActionResult> DeletePrice(string makeCode, string no, string category, DateOnly validFrom)
        {
            var existing = await FindPriceAsync(makeCode, no, category, validFrom);

            if (existing != null)
            {
                _context.ItemMasterPrices.Remove(existing);

                await _context.SaveChangesAsync();
            }

            return RedirectToAction(nameof(Card), new { makeCode, no });
        }

        // ====================================================================

        private Task<ItemMasterPrice?> FindPriceAsync(string makeCode, string no, string category, DateOnly validFrom)
        {
            var from = validFrom;

            return _context.ItemMasterPrices.FirstOrDefaultAsync(p =>
                p.Make_Code == makeCode
                && p.Item_No == no
                && p.Item_Price_Category == category
                && p.Valid_From_Date == from);
        }

        /// <summary>
        /// The rules a price row has to meet, in the order a person would check them.
        /// Returns the message to show, or null when the row is sound.
        /// <paramref name="ignoreValidFrom"/> is the row being edited, which must not count
        /// as an overlap with itself.
        /// </summary>
        private async Task<string?> ValidatePriceAsync(
            string makeCode, string no, string category,
            DateOnly validFrom, DateOnly? validTo, decimal price, decimal qtyPerPrice,
            DateOnly? ignoreValidFrom)
        {
            if (string.IsNullOrWhiteSpace(category)
                || !await _context.ItemPriceCategories.AnyAsync(c => c.Code == category))
            {
                return "Vyberte cenovou kategorii z číselníku.";
            }

            if (validTo.HasValue && validTo.Value < validFrom)
            {
                return "Platnost do nesmí být dřív než platnost od.";
            }

            if (price < 0)
            {
                return "Cena nesmí být záporná.";
            }

            if (qtyPerPrice <= 0)
            {
                return "Množství k ceně musí být větší než nula.";
            }

            var from = validFrom;
            var to = validTo;

            var sameCategory = await _context.ItemMasterPrices
                .AsNoTracking()
                .Where(p => p.Make_Code == makeCode
                    && p.Item_No == no
                    && p.Item_Price_Category == category)
                .Select(p => new { p.Valid_From_Date, p.Valid_To_Date })
                .ToListAsync();

            foreach (var other in sameCategory)
            {
                if (ignoreValidFrom.HasValue && other.Valid_From_Date == ignoreValidFrom.Value)
                {
                    continue;
                }

                // Two ranges miss each other only when one ends before the other starts.
                // An empty end date means "still in force", so it never ends first.
                var startsAfterOtherEnds = other.Valid_To_Date.HasValue && from > other.Valid_To_Date.Value;
                var endsBeforeOtherStarts = to.HasValue && to.Value < other.Valid_From_Date;

                if (!startsAfterOtherEnds && !endsBeforeOtherStarts)
                {
                    var otherTo = other.Valid_To_Date.HasValue
                        ? other.Valid_To_Date.Value.ToString("d.M.yyyy")
                        : "neomezeno";

                    return $"Platnost se překrývá s řádkem {category} "
                        + $"{other.Valid_From_Date:d.M.yyyy} - {otherTo}.";
                }
            }

            return null;
        }

        private static ItemMasterCardViewModel ToViewModel(ItemMaster part) => new()
        {
            OriginalMakeCode = part.Make_Code,
            OriginalNo = part.No_,
            Make_Code = part.Make_Code,
            No_ = part.No_,
            Description = part.Description,
            Description_2 = part.Description_2,
            Search_Description = part.Search_Description,
            Base_Unit_of_Measure = part.Base_Unit_of_Measure,
            Item_Group = part.Item_Group,
            Product_Group = part.Product_Group,
            VAT_Group = part.VAT_Group,
            Replaced_No = part.Replaced_No,
            Alternative_No = part.Alternative_No,
            Minimum_Quantity = part.Minimum_Quantity,
            Weight = part.Weight,
            Gross_Weight = part.Gross_Weight,
            Vehicle_Type = part.Vehicle_Type,
            Vendor_No = part.Vendor_No,
            Blocked = part.Blocked,
            Last_Date_Modified = part.Last_Date_Modified
        };

        private async Task LoadPricesAsync(ItemMasterCardViewModel vm)
        {
            if (vm.IsNew)
            {
                return;
            }

            var today = DateOnly.FromDateTime(DateTime.Today);

            var prices = await _context.ItemMasterPrices
                .AsNoTracking()
                .Where(p => p.Make_Code == vm.OriginalMakeCode && p.Item_No == vm.OriginalNo)
                .OrderBy(p => p.Item_Price_Category)
                .ThenByDescending(p => p.Valid_From_Date)
                .ToListAsync();

            var categories = await _context.ItemPriceCategories
                .AsNoTracking()
                .ToDictionaryAsync(c => c.Code, c => c.Description);

            vm.Prices = prices
                .Select(p => new ItemMasterPriceRowViewModel
                {
                    Item_Price_Category = p.Item_Price_Category,
                    Category_Description = categories.GetValueOrDefault(p.Item_Price_Category),
                    Valid_From_Date = p.Valid_From_Date,
                    Valid_To_Date = p.Valid_To_Date,
                    Price = p.Price,
                    Qty_per_Price_Indication = p.Qty_per_Price_Indication,
                    IsCurrent = p.Valid_From_Date <= today
                        && (!p.Valid_To_Date.HasValue || p.Valid_To_Date.Value >= today)
                })
                .ToList();

            // What the part costs today, one line per category. The overlap rule means at
            // most one row per category can match; the ordering only guards the data that
            // predates the rule.
            vm.CurrentPrices = prices
                .Where(p => p.Valid_From_Date <= today
                    && (!p.Valid_To_Date.HasValue || p.Valid_To_Date.Value >= today))
                .GroupBy(p => p.Item_Price_Category)
                .Select(group => group.OrderByDescending(p => p.Valid_From_Date).First())
                .Select(p => new ItemMasterCurrentPriceViewModel
                {
                    Item_Price_Category = p.Item_Price_Category,
                    Category_Description = categories.GetValueOrDefault(p.Item_Price_Category),
                    Price = p.Price,
                    Qty_per_Price_Indication = p.Qty_per_Price_Indication,
                    Valid_From_Date = p.Valid_From_Date,
                    Valid_To_Date = p.Valid_To_Date
                })
                .OrderBy(p => p.Item_Price_Category)
                .ToList();
        }

        // Each of these fields is a type-ahead over a lookup table, so the posted value is
        // checked and normalised to the code that table stores; an unknown one lands in
        // ModelState and the card comes back with the error next to the field. The two part
        // numbers are looked up within this part's own make.
        private async Task ValidateLookupFieldsAsync(ItemMasterCardViewModel vm)
        {
            vm.Make_Code = await this.ResolveOrInvalidAsync(vm.Make_Code, nameof(vm.Make_Code), "Make") ?? "";

            vm.Product_Group = await this.ResolveOrInvalidAsync(vm.Product_Group, nameof(vm.Product_Group), "ProductGroup");

            vm.VAT_Group = await this.ResolveOrInvalidAsync(vm.VAT_Group, nameof(vm.VAT_Group), "VatGroup");

            vm.Vendor_No = await this.ResolveOrInvalidAsync(vm.Vendor_No, nameof(vm.Vendor_No), "Vendor");

            vm.Base_Unit_of_Measure = await this.ResolveOrInvalidAsync(
                vm.Base_Unit_of_Measure, nameof(vm.Base_Unit_of_Measure), "UnitOfMeasure");

            vm.Replaced_No = await this.ResolveOrInvalidAsync(
                vm.Replaced_No, nameof(vm.Replaced_No), "ItemMaster", vm.Make_Code);

            vm.Alternative_No = await this.ResolveOrInvalidAsync(
                vm.Alternative_No, nameof(vm.Alternative_No), "ItemMaster", vm.Make_Code);

            // The group belongs to the make, so only that make's groups are accepted.
            vm.Item_Group = await this.ResolveOrInvalidAsync(
                vm.Item_Group, nameof(vm.Item_Group), "ItemGroup", vm.Make_Code);
        }
    }
}
