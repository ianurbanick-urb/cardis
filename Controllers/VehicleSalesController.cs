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

        public VehicleSalesController(
            CardisDbContext context, NumberSeriesService numberSeriesService,
            ICurrentUserService currentUser)
        {
            _context = context;
            _numberSeriesService = numberSeriesService;
            _currentUser = currentUser;
        }

        public async Task<IActionResult> New()
        {
            var vm = new VehicleSaleViewModel();

            await PopulateCustomerListAsync(null);
            await PopulateVehicleListAsync();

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
                await PopulateCustomerListAsync(vm.Customer_No);
                await PopulateVehicleListAsync();

                return View(vm);
            }

            var (documentNo, _) = await _numberSeriesService.GetNextNoAsync(
                NoSeriesRegisters.SalesInvoice, _currentUser.BranchCode, _currentUser.GetDefaultLocationCode());

            if (string.IsNullOrEmpty(documentNo))
            {
                ModelState.AddModelError(string.Empty, "Nepodařilo se přidělit číslo dokladu (No. Series pro Sales Invoice není nastavena).");
                await PopulateCustomerListAsync(vm.Customer_No);
                await PopulateVehicleListAsync();

                return View(vm);
            }

            var customer = await _context.Customers.FirstOrDefaultAsync(c => c.CustomerNo == vm.Customer_No);
            var vehicle = await _context.Vehicles.FirstOrDefaultAsync(v => v.VIN == vm.VIN);
            var model = vehicle?.Model_No == null
                ? null
                : await _context.VehicleModels.FirstOrDefaultAsync(m => m.Code == vehicle.Model_No);

            var vatPercent = 0m;

            if (!string.IsNullOrWhiteSpace(customer?.GeneralGroupCode) && !string.IsNullOrWhiteSpace(model?.VAT_Group))
            {
                var vatSetup = await _context.VATPostingSetups.FirstOrDefaultAsync(v =>
                    v.Tax_Territory_Code == customer.GeneralGroupCode && v.Product_VAT_Group_Code == model.VAT_Group);

                vatPercent = vatSetup?.VAT_Percent ?? 0m;
            }

            var amount = vm.Unit_Price;
            var amountIncludingVat = amount.HasValue ? amount * (1 + vatPercent / 100m) : null;

            var header = new SalesInvoiceHeader
            {
                Document_No = documentNo,
                Posting_Date = vm.Posting_Date,
                Customer_No = vm.Customer_No,
                General_Group_Code = customer?.GeneralGroupCode,
                Status = "Draft",
                Amount = amount,
                Amount_Including_VAT = amountIncludingVat
            };

            _context.SalesInvoiceHeaders.Add(header);

            _context.SalesInvoiceLines.Add(new SalesInvoiceLine
            {
                Document_No = documentNo,
                Line_No = 10000,
                Type = "Vehicle",
                No_ = vm.VIN,
                Description = vehicle?.Search_Description,
                Product_Group_Code = model?.Product_Group,
                Quantity = 1,
                Unit_Price = vm.Unit_Price,
                VAT_Percent = vatPercent,
                Line_Amount = amount
            });

            await _context.SaveChangesAsync();

            return RedirectToAction("Card", "SalesInvoiceHeaders", new { documentType = "Invoice", no = documentNo });
        }

        // Each of these fields is a type-ahead over a lookup table (číselník), so the posted
        // value is checked and normalised to the code as that table spells it; an unknown one
        // lands in ModelState and the form comes back with the error next to the field.
        private async Task ValidateLookupFieldsAsync(VehicleSaleViewModel vm)
        {
            vm.Customer_No = await this.ResolveOrInvalidAsync(vm.Customer_No, nameof(vm.Customer_No),
                t => _context.Customers.Where(c => c.CustomerNo == t).Select(c => c.CustomerNo).FirstOrDefaultAsync());

            vm.VIN = await this.ResolveOrInvalidAsync(vm.VIN, nameof(vm.VIN),
                t => _context.Vehicles.Where(v => v.VIN == t).Select(v => v.VIN).FirstOrDefaultAsync()) ?? "";
        }

        private async Task PopulateCustomerListAsync(string? selectedNo)
        {
            var customers = await _context.Customers
                .OrderBy(c => c.CustomerNo)
                .Select(c => new { c.CustomerNo, c.Name })
                .ToListAsync();

            ViewBag.CustomerList = new SelectList(customers, "CustomerNo", "Name", selectedNo);
        }

        private async Task PopulateVehicleListAsync()
        {
            var vehicles = await _context.Vehicles
                .Where(v => v.Blocked != true)
                .OrderBy(v => v.VIN)
                .Select(v => new { v.VIN, Display = v.Model_No + " - " + v.Search_Description })
                .ToListAsync();

            ViewBag.VehicleList = new SelectList(vehicles, "VIN", "Display");
        }
    }
}
