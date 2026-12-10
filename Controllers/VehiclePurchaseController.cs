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
    public class VehiclePurchaseController : Controller
    {
        private readonly CardisDbContext _context;
        private readonly NumberSeriesService _numberSeriesService;
        private readonly ICurrentUserService _currentUser;
        private readonly IDocumentDefaultsService _defaults;

        public VehiclePurchaseController(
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
            var vm = new VehiclePurchaseViewModel();

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.VehiclePurchasePost)]
        public async Task<IActionResult> New(VehiclePurchaseViewModel vm)
        {
            await ValidateLookupFieldsAsync(vm);

            if (!ModelState.IsValid)
            {

                return View(vm);
            }

            var (no, _) = await _numberSeriesService.GetNextNoAsync(
                NoSeriesRegisters.PurchaseOrder, _currentUser.BranchCode, _currentUser.GetDefaultLocationCode());

            if (string.IsNullOrEmpty(no))
            {
                ModelState.AddModelError(string.Empty, "Nepodařilo se přidělit číslo dokladu (No. Series pro Purchase Order není nastavena).");

                return View(vm);
            }

            // The same inheritance every other purchase document goes through, rather
            // than a second copy of the rules that would drift from it.
            var header = new PurchaseHeader
            {
                Document_Type = "Order",
                No_ = no,
                Buy_from_Vendor_No = vm.Vendor_No,
                Posting_Date = vm.Posting_Date,
                Document_Date = vm.Posting_Date,
                Status = "Draft"
            };

            await _defaults.ApplyToPurchaseHeaderAsync(header, overwrite: true);

            var lineDefaults = await _defaults.ForLineAsync(
                "Model", vm.Model_Code, header.General_Group_Code, header.Location_Code);

            var vatPercent = lineDefaults.VAT_Percent ?? 0m;
            var amount = vm.Direct_Unit_Cost;
            var amountIncludingVat = amount.HasValue ? amount * (1 + vatPercent / 100m) : null;

            header.Amount = amount;
            header.Amount_Including_VAT = amountIncludingVat;

            _context.PurchaseHeaders.Add(header);

            _context.PurchaseLines.Add(new PurchaseLine
            {
                Document_Type = "Order",
                Document_No = no,
                Line_No = 10000,
                Type = "Model",
                No_ = vm.Model_Code,
                VIN = vm.VIN,
                Description = lineDefaults.Description,
                Description_2 = lineDefaults.Description_2,
                Product_Group_Code = lineDefaults.Product_Group_Code,
                VAT_Prod_Posting_Group = lineDefaults.VAT_Prod_Posting_Group,
                Quantity = 1,
                Direct_Unit_Cost = vm.Direct_Unit_Cost,
                VAT_Percent = lineDefaults.VAT_Percent,
                Amount = amount,
                Amount_Including_VAT = amountIncludingVat
            });

            await _context.SaveChangesAsync();

            return RedirectToAction("Card", "PurchaseHeaders", new { documentType = "Order", no });
        }

        // Each of these fields is a type-ahead over a lookup table (číselník), so the posted
        // value is checked and normalised to the code as that table spells it; an unknown one
        // lands in ModelState and the form comes back with the error next to the field.
        private async Task ValidateLookupFieldsAsync(VehiclePurchaseViewModel vm)
        {
            vm.Vendor_No = await this.ResolveOrInvalidAsync(vm.Vendor_No, nameof(vm.Vendor_No), "Vendor");

            vm.Model_Code = await this.ResolveOrInvalidAsync(vm.Model_Code, nameof(vm.Model_Code), "Model");
        }

    }
}
