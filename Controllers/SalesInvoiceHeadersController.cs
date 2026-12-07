using CARDIS.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using CARDIS.Models;
using CARDIS.Services;
using CARDIS.ViewModels;

namespace CARDIS.Controllers
{
    public class SalesInvoiceHeadersController : Controller
    {
        private readonly CardisDbContext _context;
        private readonly NumberSeriesService _numberSeriesService;
        private readonly SalesInvoicePostingService _postingService;

        public SalesInvoiceHeadersController(CardisDbContext context, NumberSeriesService numberSeriesService, SalesInvoicePostingService postingService)
        {
            _context = context;
            _numberSeriesService = numberSeriesService;
            _postingService = postingService;
        }

        public async Task<IActionResult> Index()
        {
            var headers = await _context.SalesInvoiceHeaders
                .OrderBy(h => h.Document_No)
                .ToListAsync();

            return View(headers);
        }

        public async Task<IActionResult> New()
        {
            var documentNo = await _numberSeriesService.GetNextNoAsync(NoSeriesRegisters.SalesInvoice);

            if (string.IsNullOrEmpty(documentNo))
            {
                var vm = new SalesInvoiceHeaderCardViewModel();

                await PopulateCustomerListAsync(null);
                await PopulateGeneralGroupListAsync(null);
                await PopulateVatGroupListAsync(null);
                await PopulateProductGroupListAsync();
                await PopulateItemListAsync();
                await PopulateVehicleListAsync();
                await PopulateLaborListAsync();
                await PopulateAccountListAsync();
                await PopulateLocationListAsync(null);

                return View("Card", vm);
            }

            var header = new SalesInvoiceHeader
            {
                Document_No = documentNo,
                Status = "Draft"
            };

            _context.SalesInvoiceHeaders.Add(header);
            await _context.SaveChangesAsync();

            return RedirectToAction("Card", new { no = header.Document_No });
        }

        public async Task<IActionResult> Card(string no)
        {
            var header = await _context.SalesInvoiceHeaders
                .FirstOrDefaultAsync(h => h.Document_No == no);

            if (header == null)
            {
                return NotFound();
            }

            var vm = new SalesInvoiceHeaderCardViewModel
            {
                OriginalNo = header.Document_No,
                Document_No = header.Document_No,
                Posting_Date = header.Posting_Date,
                Customer_No = header.Customer_No,
                General_Group_Code = header.General_Group_Code,
                VAT_Group_Code = header.VAT_Group_Code,
                Currency_Code = header.Currency_Code,
                Amount = header.Amount,
                Amount_Including_VAT = header.Amount_Including_VAT,
                Status = header.Status
            };

            vm.Lines = await _context.SalesInvoiceLines
                .Where(l => l.Document_No == no)
                .OrderBy(l => l.Line_No)
                .Select(l => new SalesInvoiceLineRowViewModel
                {
                    Line_No = l.Line_No,
                    Type = l.Type,
                    No_ = l.No_,
                    Location_Code = l.Location_Code,
                    Description = l.Description,
                    Quantity = l.Quantity,
                    Unit_Price = l.Unit_Price,
                    Product_Group_Code = l.Product_Group_Code,
                    Line_Amount = l.Line_Amount,
                    VAT_Percent = l.VAT_Percent
                })
                .ToListAsync();

            await PopulateCustomerListAsync(header.Customer_No);
            await PopulateGeneralGroupListAsync(header.General_Group_Code);
            await PopulateVatGroupListAsync(header.VAT_Group_Code);
            await PopulateProductGroupListAsync();
            await PopulateItemListAsync();
            await PopulateVehicleListAsync();
            await PopulateLaborListAsync();
            await PopulateAccountListAsync();
            await PopulateLocationListAsync(null);

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Card(SalesInvoiceHeaderCardViewModel vm)
        {
            var existing = await _context.SalesInvoiceHeaders
                .FirstOrDefaultAsync(h => h.Document_No == vm.OriginalNo);

            if (existing == null)
            {
                return NotFound();
            }

            if (!ModelState.IsValid)
            {
                await PopulateCustomerListAsync(vm.Customer_No);
                await PopulateGeneralGroupListAsync(vm.General_Group_Code);
                await PopulateVatGroupListAsync(vm.VAT_Group_Code);
                await PopulateProductGroupListAsync();
                await PopulateItemListAsync();
                await PopulateVehicleListAsync();
                await PopulateLaborListAsync();
                await PopulateAccountListAsync();
                await PopulateLocationListAsync(null);

                return View(vm);
            }

            existing.Posting_Date = vm.Posting_Date;
            existing.Customer_No = vm.Customer_No;
            existing.General_Group_Code = vm.General_Group_Code;
            existing.VAT_Group_Code = vm.VAT_Group_Code;
            existing.Currency_Code = vm.Currency_Code;
            existing.Status = vm.Status ?? existing.Status;

            await _context.SaveChangesAsync();

            return RedirectToAction("Card", new { no = existing.Document_No });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Post(string no)
        {
            var result = await _postingService.PostAsync(no);

            if (!result.Success)
            {
                TempData["PostError"] = result.ErrorMessage;
                return RedirectToAction("Card", new { no });
            }

            TempData["PostSuccess"] = $"Doklad {no} byl zaúčtován.";
            return RedirectToAction("Index");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddLine(string no, string? type, string? itemNo, string? description, string? locationCode, string? productGroupCode, decimal? quantity, decimal? unitPrice)
        {
            var header = await _context.SalesInvoiceHeaders.FirstOrDefaultAsync(h => h.Document_No == no);

            if (header == null)
            {
                return NotFound();
            }

            var lastLineNo = await _context.SalesInvoiceLines
                .Where(l => l.Document_No == no)
                .Select(l => (int?)l.Line_No)
                .MaxAsync() ?? 0;

            var (resolvedDescription, resolvedProductGroupCode, vatGroupCode) = await ResolveLineMasterDataAsync(type, itemNo);

            var vatPercent = await ResolveVatPercentAsync(header.General_Group_Code, vatGroupCode);

            _context.SalesInvoiceLines.Add(new SalesInvoiceLine
            {
                Document_No = no,
                Line_No = lastLineNo + 10000,
                Type = type,
                No_ = itemNo,
                Location_Code = locationCode,
                Description = string.IsNullOrWhiteSpace(description) ? resolvedDescription : description,
                Product_Group_Code = string.IsNullOrWhiteSpace(productGroupCode) ? resolvedProductGroupCode : productGroupCode,
                Quantity = quantity,
                Unit_Price = unitPrice,
                Line_Amount = quantity.HasValue && unitPrice.HasValue ? quantity * unitPrice : null,
                VAT_Percent = vatPercent
            });

            await _context.SaveChangesAsync();
            await RecalculateHeaderTotalsAsync(no);

            return RedirectToAction("Card", new { no });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteLine(string no, int lineNo)
        {
            var line = await _context.SalesInvoiceLines.FirstOrDefaultAsync(l =>
                l.Document_No == no && l.Line_No == lineNo);

            if (line != null)
            {
                _context.SalesInvoiceLines.Remove(line);
                await _context.SaveChangesAsync();
                await RecalculateHeaderTotalsAsync(no);
            }

            return RedirectToAction("Card", new { no });
        }

        private async Task<(string? Description, string? ProductGroupCode, string? VatGroupCode)> ResolveLineMasterDataAsync(string? type, string? itemNo)
        {
            if (string.IsNullOrWhiteSpace(itemNo))
            {
                return (null, null, null);
            }

            var vatGroupCode = await _postingService.ResolveVatGroupCodeAsync(type, itemNo);

            switch (type)
            {
                case "Item":
                    var item = await _context.Items.FirstOrDefaultAsync(i => i.Code == itemNo);
                    return (item?.Description, item?.Product_Group, vatGroupCode);

                case "Vehicle":
                    var vehicle = await _context.Vehicles.FirstOrDefaultAsync(v => v.VIN == itemNo);
                    var model = vehicle?.Model_No == null
                        ? null
                        : await _context.VehicleModels.FirstOrDefaultAsync(m => m.Code == vehicle.Model_No);
                    return (vehicle?.Search_Description, model?.Product_Group, vatGroupCode);

                case "Account":
                    var account = await _context.ChartOfAccounts.FirstOrDefaultAsync(a => a.Account_No == itemNo);
                    return (account?.Description, null, vatGroupCode);

                case "Labor":
                    var labor = await _context.Labors.FirstOrDefaultAsync(l => l.Code == itemNo);
                    return (labor?.Description, null, vatGroupCode);

                default:
                    return (null, null, vatGroupCode);
            }
        }

        private async Task<decimal> ResolveVatPercentAsync(string? taxTerritoryCode, string? vatGroupCode)
        {
            if (string.IsNullOrWhiteSpace(taxTerritoryCode) || string.IsNullOrWhiteSpace(vatGroupCode))
            {
                return 0m;
            }

            var setup = await _context.VATPostingSetups.FirstOrDefaultAsync(v =>
                v.Tax_Territory_Code == taxTerritoryCode && v.Product_VAT_Group_Code == vatGroupCode);

            return setup?.VAT_Percent ?? 0m;
        }

        private async Task RecalculateHeaderTotalsAsync(string documentNo)
        {
            var header = await _context.SalesInvoiceHeaders.FirstOrDefaultAsync(h => h.Document_No == documentNo);

            if (header == null)
            {
                return;
            }

            var lines = await _context.SalesInvoiceLines
                .Where(l => l.Document_No == documentNo)
                .Select(l => new { l.Line_Amount, l.VAT_Percent })
                .ToListAsync();

            header.Amount = lines.Sum(l => l.Line_Amount ?? 0m);
            header.Amount_Including_VAT = lines.Sum(l => (l.Line_Amount ?? 0m) * (1 + (l.VAT_Percent ?? 0m) / 100m));

            await _context.SaveChangesAsync();
        }

        private async Task PopulateCustomerListAsync(string? selectedNo)
        {
            var customers = await _context.Customers
                .OrderBy(c => c.CustomerNo)
                .Select(c => new { c.CustomerNo, Display = c.CustomerNo + " - " + c.Name })
                .ToListAsync();

            ViewBag.CustomerList = new SelectList(customers, "CustomerNo", "Display", selectedNo);
        }

        private async Task PopulateGeneralGroupListAsync(string? selectedCode)
        {
            var groups = await _context.GeneralGroups
                .OrderBy(g => g.Code)
                .Select(g => new { g.Code, Display = g.Code + " - " + g.Description })
                .ToListAsync();

            ViewBag.GeneralGroupList = new SelectList(groups, "Code", "Display", selectedCode);
        }

        private async Task PopulateVatGroupListAsync(string? selectedCode)
        {
            var groups = await _context.VatGroups
                .OrderBy(g => g.Code)
                .Select(g => new { g.Code, Display = g.Code + " - " + g.Description })
                .ToListAsync();

            ViewBag.VatGroupList = new SelectList(groups, "Code", "Display", selectedCode);
        }

        private async Task PopulateProductGroupListAsync()
        {
            var groups = await _context.ProductGroups
                .OrderBy(g => g.Code)
                .Select(g => new { g.Code, Display = g.Code + " - " + g.Description })
                .ToListAsync();

            ViewBag.ProductGroupList = new SelectList(groups, "Code", "Display");
        }

        private async Task PopulateItemListAsync()
        {
            var items = await _context.Items
                .OrderBy(i => i.Code)
                .Select(i => new { i.Code, Display = i.Code + " - " + i.Description })
                .ToListAsync();

            ViewBag.ItemList = new SelectList(items, "Code", "Display");
        }

        private async Task PopulateVehicleListAsync()
        {
            var vehicles = await _context.Vehicles
                .OrderBy(v => v.VIN)
                .Select(v => new { v.VIN, Display = v.VIN + " - " + v.Search_Description })
                .ToListAsync();

            ViewBag.VehicleList = new SelectList(vehicles, "VIN", "Display");
        }

        private async Task PopulateLaborListAsync()
        {
            var labor = await _context.Labors
                .OrderBy(l => l.Code)
                .Select(l => new { l.Code, Display = l.Code + " - " + l.Description })
                .ToListAsync();

            ViewBag.LaborList = new SelectList(labor, "Code", "Display");
        }

        private async Task PopulateAccountListAsync()
        {
            var accounts = await _context.ChartOfAccounts
                .OrderBy(a => a.Account_No)
                .Select(a => new { a.Account_No, Display = a.Account_No + " - " + a.Description })
                .ToListAsync();

            ViewBag.AccountList = new SelectList(accounts, "Account_No", "Display");
        }

        private async Task PopulateLocationListAsync(string? selectedCode)
        {
            var locations = await _context.Locations
                .OrderBy(l => l.Code)
                .Select(l => new { l.Code, Display = l.Code + " - " + l.Description })
                .ToListAsync();

            ViewBag.LocationList = new SelectList(locations, "Code", "Display", selectedCode);
        }
    }
}
