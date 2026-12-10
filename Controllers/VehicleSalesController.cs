using CARDIS.Authorization;
using CARDIS.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using CARDIS.Models;
using CARDIS.Services;
using CARDIS.ViewModels;

namespace CARDIS.Controllers
{
    [HasPermission(Permissions.VehiclesView)]
    public class VehicleSalesController : Controller
    {
        private readonly CardisDbContext _context;
        private readonly NumberSeriesService _numberSeriesService;
        private readonly ICurrentUserService _currentUser;
        private readonly IDocumentDefaultsService _defaults;

        public VehicleSalesController(
            CardisDbContext context, NumberSeriesService numberSeriesService,
            ICurrentUserService currentUser, IDocumentDefaultsService defaults)
        {
            _context = context;
            _numberSeriesService = numberSeriesService;
            _currentUser = currentUser;
            _defaults = defaults;
        }

        public async Task<IActionResult> New()
        {
            var vm = new VehicleSaleViewModel();

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.VehicleSalePost)]
        public async Task<IActionResult> New(VehicleSaleViewModel vm)
        {
            await ValidateLookupFieldsAsync(vm);

            if (!ModelState.IsValid)
            {

                return View(vm);
            }

            var (documentNo, _) = await _numberSeriesService.GetNextNoAsync(
                NoSeriesRegisters.SalesInvoice, _currentUser.BranchCode, _currentUser.GetDefaultLocationCode());

            if (string.IsNullOrEmpty(documentNo))
            {
                ModelState.AddModelError(string.Empty, "Nepodařilo se přidělit číslo dokladu (No. Series pro Sales Invoice není nastavena).");

                return View(vm);
            }

            // The same inheritance every other sales document goes through, rather than a
            // second copy of the rules that would drift from it.
            var header = new SalesInvoiceHeader
            {
                Document_No = documentNo,
                Posting_Date = vm.Posting_Date,
                Document_Date = vm.Posting_Date,
                Customer_No = vm.Customer_No,
                Status = "Draft"
            };

            await _defaults.ApplyToSalesHeaderAsync(header, overwrite: true);

            var lineDefaults = await _defaults.ForLineAsync(
                "Vehicle", vm.VIN, header.General_Group_Code, header.Location_Code);

            var vatPercent = lineDefaults.VAT_Percent ?? 0m;
            var amount = vm.Unit_Price;
            var amountIncludingVat = amount.HasValue ? amount * (1 + vatPercent / 100m) : null;

            header.Amount = amount;
            header.Amount_Including_VAT = amountIncludingVat;

            _context.SalesInvoiceHeaders.Add(header);

            _context.SalesInvoiceLines.Add(new SalesInvoiceLine
            {
                Document_No = documentNo,
                Line_No = 10000,
                Type = "Vehicle",
                No_ = vm.VIN,
                Description = lineDefaults.Description,
                Description_2 = lineDefaults.Description_2,
                Product_Group_Code = lineDefaults.Product_Group_Code,
                VAT_Prod_Posting_Group = lineDefaults.VAT_Prod_Posting_Group,
                Quantity = 1,
                Unit_Price = vm.Unit_Price,
                VAT_Percent = lineDefaults.VAT_Percent,
                Line_Amount = amount,
                Amount_Including_VAT = amountIncludingVat
            });

            await _context.SaveChangesAsync();

            return RedirectToAction("Card", "SalesInvoiceHeaders", new { documentType = "Invoice", no = documentNo });
        }

        // Each of these fields is a type-ahead over a lookup table (číselník), so the posted
        // value is checked and normalised to the code as that table spells it; an unknown one
        // lands in ModelState and the form comes back with the error next to the field.
        private async Task ValidateLookupFieldsAsync(VehicleSaleViewModel vm)
        {
            vm.Customer_No = await this.ResolveOrInvalidAsync(vm.Customer_No, nameof(vm.Customer_No), "Customer");

            vm.VIN = await this.ResolveOrInvalidAsync(vm.VIN, nameof(vm.VIN), "Vehicle") ?? "";
        }

    }
}
