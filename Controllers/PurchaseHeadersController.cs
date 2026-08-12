using CARDIS.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using CARDIS.Models;
using CARDIS.Services;
using CARDIS.ViewModels;

namespace CARDIS.Controllers
{
    public class PurchaseHeadersController : Controller
    {
        private static readonly string[] DocumentTypes = { "Quote", "Order", "Invoice", "Credit Memo", "Return Order" };

        private readonly CardisDbContext _context;
        private readonly NumberSeriesService _numberSeriesService;

        public PurchaseHeadersController(CardisDbContext context, NumberSeriesService numberSeriesService)
        {
            _context = context;
            _numberSeriesService = numberSeriesService;
        }

        private static string? GetNoSeriesRegisterFor(string documentType) => documentType switch
        {
            "Order" => NoSeriesRegisters.PurchaseOrder,
            _ => null
        };

        public async Task<IActionResult> Index()
        {
            var headers = await _context.PurchaseHeaders
                .OrderBy(h => h.Document_Type)
                .ThenBy(h => h.No_)
                .ToListAsync();

            return View(headers);
        }

        public async Task<IActionResult> New()
        {
            var vm = new PurchaseHeaderCardViewModel();

            await PopulateVendorListAsync(null, "BuyFromVendorList");
            await PopulateVendorListAsync(null, "PayToVendorList");
            await PopulatePaymentTermListAsync(null);
            await PopulatePaymentMethodListAsync(null);
            await PopulateLocationListAsync(null);
            await PopulateItemListAsync();
            await PopulateModelListAsync();
            await PopulateAccountListAsync();
            PopulateDocumentTypeList(null);

            return View("Card", vm);
        }

        public async Task<IActionResult> Card(string documentType, string no)
        {
            var header = await _context.PurchaseHeaders
                .FirstOrDefaultAsync(h => h.Document_Type == documentType && h.No_ == no);

            if (header == null)
            {
                return NotFound();
            }

            var vm = new PurchaseHeaderCardViewModel
            {
                OriginalDocumentType = header.Document_Type,
                OriginalNo = header.No_,
                Document_Type = header.Document_Type,
                No_ = header.No_,
                Buy_from_Vendor_No = header.Buy_from_Vendor_No,
                Buy_from_Vendor_Name = header.Buy_from_Vendor_Name,
                Pay_to_Vendor_No = header.Pay_to_Vendor_No,
                Posting_Date = header.Posting_Date,
                Document_Date = header.Document_Date,
                Due_Date = header.Due_Date,
                Vendor_Invoice_No = header.Vendor_Invoice_No,
                Currency_Code = header.Currency_Code,
                Payment_Terms_Code = header.Payment_Terms_Code,
                Payment_Method_Code = header.Payment_Method_Code,
                Location_Code = header.Location_Code,
                Amount = header.Amount,
                Amount_Including_VAT = header.Amount_Including_VAT,
                Status = header.Status
            };

            vm.Lines = await _context.PurchaseLines
                .Where(pl => pl.Document_Type == documentType && pl.Document_No == no)
                .OrderBy(pl => pl.Line_No)
                .Select(pl => new PurchaseLineRowViewModel
                {
                    Line_No = pl.Line_No,
                    Type = pl.Type,
                    No_ = pl.No_,
                    Description = pl.Description,
                    Location_Code = pl.Location_Code,
                    Quantity = pl.Quantity,
                    Direct_Unit_Cost = pl.Direct_Unit_Cost,
                    Amount = pl.Amount
                })
                .ToListAsync();

            await PopulateVendorListAsync(header.Buy_from_Vendor_No, "BuyFromVendorList");
            await PopulateVendorListAsync(header.Pay_to_Vendor_No, "PayToVendorList");
            await PopulatePaymentTermListAsync(header.Payment_Terms_Code);
            await PopulatePaymentMethodListAsync(header.Payment_Method_Code);
            await PopulateLocationListAsync(header.Location_Code);
            await PopulateItemListAsync();
            await PopulateModelListAsync();
            await PopulateAccountListAsync();
            PopulateDocumentTypeList(header.Document_Type);

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Card(PurchaseHeaderCardViewModel vm)
        {
            var isNew = string.IsNullOrEmpty(vm.OriginalDocumentType) || string.IsNullOrEmpty(vm.OriginalNo);

            if (isNew && string.IsNullOrWhiteSpace(vm.No_))
            {
                var registerCode = GetNoSeriesRegisterFor(vm.Document_Type);

                if (registerCode != null)
                {
                    vm.No_ = await _numberSeriesService.GetNextNoAsync(registerCode) ?? vm.No_;
                }
            }

            if (isNew && string.IsNullOrWhiteSpace(vm.No_))
            {
                ModelState.AddModelError(nameof(vm.No_), "Zadejte číslo dokladu.");
            }
            else if (isNew && await _context.PurchaseHeaders.AnyAsync(h => h.Document_Type == vm.Document_Type && h.No_ == vm.No_))
            {
                ModelState.AddModelError(nameof(vm.No_), "Doklad s tímto typem a číslem již existuje.");
            }

            if (!ModelState.IsValid)
            {
                await PopulateVendorListAsync(vm.Buy_from_Vendor_No, "BuyFromVendorList");
                await PopulateVendorListAsync(vm.Pay_to_Vendor_No, "PayToVendorList");
                await PopulatePaymentTermListAsync(vm.Payment_Terms_Code);
                await PopulatePaymentMethodListAsync(vm.Payment_Method_Code);
                await PopulateLocationListAsync(vm.Location_Code);
                await PopulateItemListAsync();
                await PopulateModelListAsync();
                await PopulateAccountListAsync();
                PopulateDocumentTypeList(vm.Document_Type);

                return View(vm);
            }

            PurchaseHeader header;

            if (isNew)
            {
                header = new PurchaseHeader { Document_Type = vm.Document_Type, No_ = vm.No_ ?? "" };
                _context.PurchaseHeaders.Add(header);
            }
            else
            {
                var existing = await _context.PurchaseHeaders
                    .FirstOrDefaultAsync(h => h.Document_Type == vm.OriginalDocumentType && h.No_ == vm.OriginalNo);

                if (existing == null)
                {
                    return NotFound();
                }

                header = existing;
            }

            header.Buy_from_Vendor_No = vm.Buy_from_Vendor_No;
            header.Buy_from_Vendor_Name = vm.Buy_from_Vendor_Name;
            header.Pay_to_Vendor_No = vm.Pay_to_Vendor_No;
            header.Posting_Date = vm.Posting_Date;
            header.Document_Date = vm.Document_Date;
            header.Due_Date = vm.Due_Date;
            header.Vendor_Invoice_No = vm.Vendor_Invoice_No;
            header.Currency_Code = vm.Currency_Code;
            header.Payment_Terms_Code = vm.Payment_Terms_Code;
            header.Payment_Method_Code = vm.Payment_Method_Code;
            header.Location_Code = vm.Location_Code;
            header.Amount = vm.Amount;
            header.Amount_Including_VAT = vm.Amount_Including_VAT;
            header.Status = vm.Status;

            await _context.SaveChangesAsync();

            return RedirectToAction("Card", new { documentType = header.Document_Type, no = header.No_ });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddLine(string documentType, string no, string? type, string? itemNo, string? description, string? locationCode, decimal? quantity, decimal? directUnitCost)
        {
            var headerExists = await _context.PurchaseHeaders
                .AnyAsync(h => h.Document_Type == documentType && h.No_ == no);

            if (!headerExists)
            {
                return NotFound();
            }

            var lastLineNo = await _context.PurchaseLines
                .Where(pl => pl.Document_Type == documentType && pl.Document_No == no)
                .Select(pl => (int?)pl.Line_No)
                .MaxAsync() ?? 0;

            _context.PurchaseLines.Add(new PurchaseLine
            {
                Document_Type = documentType,
                Document_No = no,
                Line_No = lastLineNo + 10000,
                Type = type,
                No_ = itemNo,
                Description = description,
                Location_Code = locationCode,
                Quantity = quantity,
                Direct_Unit_Cost = directUnitCost,
                Amount = quantity.HasValue && directUnitCost.HasValue ? quantity * directUnitCost : null
            });

            await _context.SaveChangesAsync();

            return RedirectToAction("Card", new { documentType, no });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteLine(string documentType, string no, int lineNo)
        {
            var line = await _context.PurchaseLines.FirstOrDefaultAsync(pl =>
                pl.Document_Type == documentType && pl.Document_No == no && pl.Line_No == lineNo);

            if (line != null)
            {
                _context.PurchaseLines.Remove(line);
                await _context.SaveChangesAsync();
            }

            return RedirectToAction("Card", new { documentType, no });
        }

        private void PopulateDocumentTypeList(string? selectedType)
        {
            ViewBag.DocumentTypeList = new SelectList(DocumentTypes, selectedType);
        }

        private async Task PopulateVendorListAsync(string? selectedNo, string viewBagKey)
        {
            var vendors = await _context.Vendors
                .OrderBy(v => v.No_)
                .Select(v => new { v.No_, Display = v.No_ + " - " + v.Name })
                .ToListAsync();

            ViewData[viewBagKey] = new SelectList(vendors, "No_", "Display", selectedNo);
        }

        private async Task PopulatePaymentTermListAsync(string? selectedCode)
        {
            var terms = await _context.PaymentTerms
                .OrderBy(t => t.Code)
                .Select(t => new { t.Code, Display = t.Code + " - " + t.Description })
                .ToListAsync();

            ViewBag.PaymentTermList = new SelectList(terms, "Code", "Display", selectedCode);
        }

        private async Task PopulatePaymentMethodListAsync(string? selectedCode)
        {
            var methods = await _context.PaymentMethods
                .OrderBy(m => m.Code)
                .Select(m => new { m.Code, Display = m.Code + " - " + m.Description })
                .ToListAsync();

            ViewBag.PaymentMethodList = new SelectList(methods, "Code", "Display", selectedCode);
        }

        private async Task PopulateLocationListAsync(string? selectedCode)
        {
            var locations = await _context.Locations
                .OrderBy(l => l.Code)
                .Select(l => new { l.Code, Display = l.Code + " - " + l.Description })
                .ToListAsync();

            ViewBag.LocationList = new SelectList(locations, "Code", "Display", selectedCode);
        }

        private async Task PopulateItemListAsync()
        {
            var items = await _context.Items
                .OrderBy(i => i.Code)
                .Select(i => new { i.Code, Display = i.Code + " - " + i.Description })
                .ToListAsync();

            ViewBag.ItemList = new SelectList(items, "Code", "Display");
        }

        private async Task PopulateModelListAsync()
        {
            var models = await _context.VehicleModels
                .OrderBy(m => m.Code)
                .Select(m => new { m.Code, Display = m.Code + " - " + m.Description })
                .ToListAsync();

            ViewBag.ModelList = new SelectList(models, "Code", "Display");
        }

        private async Task PopulateAccountListAsync()
        {
            var accounts = await _context.ChartOfAccounts
                .OrderBy(a => a.Account_No)
                .Select(a => new { a.Account_No, Display = a.Account_No + " - " + a.Description })
                .ToListAsync();

            ViewBag.AccountList = new SelectList(accounts, "Account_No", "Display");
        }
    }
}
