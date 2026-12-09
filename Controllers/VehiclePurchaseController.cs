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

        public VehiclePurchaseController(
            CardisDbContext context, NumberSeriesService numberSeriesService,
            ICurrentUserService currentUser)
        {
            _context = context;
            _numberSeriesService = numberSeriesService;
            _currentUser = currentUser;
        }

        public async Task<IActionResult> New()
        {
            var vm = new VehiclePurchaseViewModel();

            await PopulateVendorListAsync(null);
            await PopulateModelListAsync();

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
                await PopulateVendorListAsync(vm.Vendor_No);
                await PopulateModelListAsync();

                return View(vm);
            }

            var (no, _) = await _numberSeriesService.GetNextNoAsync(
                NoSeriesRegisters.PurchaseOrder, _currentUser.BranchCode, _currentUser.GetDefaultLocationCode());

            if (string.IsNullOrEmpty(no))
            {
                ModelState.AddModelError(string.Empty, "Nepodařilo se přidělit číslo dokladu (No. Series pro Purchase Order není nastavena).");
                await PopulateVendorListAsync(vm.Vendor_No);
                await PopulateModelListAsync();

                return View(vm);
            }

            var vendor = await _context.Vendors.FirstOrDefaultAsync(v => v.No_ == vm.Vendor_No);
            var model = await _context.VehicleModels.FirstOrDefaultAsync(m => m.Code == vm.Model_Code);

            var vatPercent = 0m;

            if (!string.IsNullOrWhiteSpace(vendor?.GeneralGroupCode) && !string.IsNullOrWhiteSpace(model?.VAT_Group))
            {
                var vatSetup = await _context.VATPostingSetups.FirstOrDefaultAsync(v =>
                    v.Tax_Territory_Code == vendor.GeneralGroupCode && v.Product_VAT_Group_Code == model.VAT_Group);

                vatPercent = vatSetup?.VAT_Percent ?? 0m;
            }

            var amount = vm.Direct_Unit_Cost;
            var amountIncludingVat = amount.HasValue ? amount * (1 + vatPercent / 100m) : null;

            var header = new PurchaseHeader
            {
                Document_Type = "Order",
                No_ = no,
                Buy_from_Vendor_No = vm.Vendor_No,
                Pay_to_Vendor_No = vm.Vendor_No,
                Posting_Date = vm.Posting_Date,
                General_Group_Code = vendor?.GeneralGroupCode,
                Status = "Draft",
                Amount = amount,
                Amount_Including_VAT = amountIncludingVat
            };

            _context.PurchaseHeaders.Add(header);

            _context.PurchaseLines.Add(new PurchaseLine
            {
                Document_Type = "Order",
                Document_No = no,
                Line_No = 10000,
                Type = "Model",
                No_ = vm.Model_Code,
                VIN = vm.VIN,
                Description = model?.Description,
                Product_Group_Code = model?.Product_Group,
                Quantity = 1,
                Direct_Unit_Cost = vm.Direct_Unit_Cost,
                VAT_Percent = vatPercent,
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
            vm.Vendor_No = await this.ResolveOrInvalidAsync(vm.Vendor_No, nameof(vm.Vendor_No),
                t => _context.Vendors.Where(v => v.No_ == t).Select(v => v.No_).FirstOrDefaultAsync());

            vm.Model_Code = await this.ResolveOrInvalidAsync(vm.Model_Code, nameof(vm.Model_Code),
                t => _context.VehicleModels.Where(m => m.Code == t).Select(m => m.Code).FirstOrDefaultAsync());
        }

        private async Task PopulateVendorListAsync(string? selectedNo)
        {
            var vendors = await _context.Vendors
                .OrderBy(v => v.No_)
                .Select(v => new { v.No_, v.Name })
                .ToListAsync();

            ViewBag.VendorList = new SelectList(vendors, "No_", "Name", selectedNo);
        }

        private async Task PopulateModelListAsync()
        {
            var models = await _context.VehicleModels
                .OrderBy(m => m.Code)
                .Select(m => new { m.Code, m.Description })
                .ToListAsync();

            ViewBag.ModelList = new SelectList(models, "Code", "Description");
        }
    }
}
