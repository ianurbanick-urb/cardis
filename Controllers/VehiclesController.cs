using CARDIS.Services;
using CARDIS.Authorization;
using CARDIS.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using CARDIS.Models;
using CARDIS.ViewModels;

namespace CARDIS.Controllers
{
    [HasPermission(Permissions.VehiclesView)]
    public class VehiclesController : Controller
    {
        private readonly CardisDbContext _context;
        private readonly ICurrentUserService _currentUser;
        private readonly IDeletionGuard _deletionGuard;

        public VehiclesController(
            CardisDbContext context,
            ICurrentUserService currentUser,
            IDeletionGuard deletionGuard)
        {
            _context = context;
            _currentUser = currentUser;
            _deletionGuard = deletionGuard;
        }

        public async Task<IActionResult> Index()
        {
            var vehicles = await _context.Vehicles
                .OrderBy(v => v.VIN)
                .ToListAsync();

            return View(vehicles);
        }

        [HasPermission(Permissions.VehiclesEdit)]
        public async Task<IActionResult> New()
        {
            var vm = new VehicleCardViewModel();

            return View("Card", vm);
        }

        public async Task<IActionResult> Card(string id)
        {
            var vehicle = await _context.Vehicles.FirstOrDefaultAsync(v => v.VIN == id);

            if (vehicle == null)
            {
                return NotFound();
            }

            var vm = new VehicleCardViewModel
            {
                OriginalVIN = vehicle.VIN,
                VIN = vehicle.VIN,
                Vehicle_Status = vehicle.Vehicle_Status,
                Model_No = vehicle.Model_No,
                Search_Description = vehicle.Search_Description,
                Type = vehicle.Type,
                Vendor_No = vehicle.Vendor_No,
                Net_Weight = vehicle.Net_Weight,
                Blocked = vehicle.Blocked ?? false,
                Location_Code = vehicle.Location_Code,
                Gen_Prod_Posting_Group = vehicle.Gen_Prod_Posting_Group,
                VAT_Prod_Posting_Group = vehicle.VAT_Prod_Posting_Group,
                Country_of_Origin_Code = vehicle.Country_of_Origin_Code,
                No_Series = vehicle.No_Series,
                Department_Code = vehicle.Department_Code,
                Make_Code = vehicle.Make_Code,
                Variant_Code = vehicle.Variant_Code,
                Customer_No = vehicle.Customer_No,
                License_No = vehicle.License_No,
                Mileage = vehicle.Mileage,
                Prod_Year = vehicle.Prod_Year,
                Initial_Registration = vehicle.Initial_Registration
            };

            // Why Smazat cannot be pressed, from the same guard that would refuse the post.
            ViewBag.DeleteRefusal = (await _deletionGuard.CheckRecordAsync(
                DeletionEntities.Vehicle, vehicle.VIN)).Message;

            return View(vm);
        }

        /// <summary>
        /// Takes the vehicle card out. A car that has been serviced, bought or sold stays:
        /// the refusal names the documents and offers the Blocked flag instead.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.VehiclesDelete)]
        public async Task<IActionResult> Delete(string id)
        {
            var outcome = await _deletionGuard.DeleteRecordAsync(DeletionEntities.Vehicle, id);

            if (!outcome.Success)
            {
                TempData["PostError"] = outcome.Message;

                // Somebody deleted it first. Sending the user back to the card would answer
                // 404 and the message would be lost with it, so the list says what happened.
                if (outcome.TargetMissing)
                {
                    return RedirectToAction("Index");
                }

                return RedirectToAction(nameof(Card), new { id });
            }

            TempData["PostSuccess"] = outcome.Message;

            return RedirectToAction(nameof(Index));
        }

        [HttpGet]
        public async Task<IActionResult> LookupWmc(string vin)
        {
            var (makeCode, modelNo) = await ResolveVinDefaultsAsync(vin);

            if (makeCode == null)
            {
                return NotFound();
            }

            return Json(new { makeCode, modelNo });
        }

        private async Task<(string? MakeCode, string? ModelNo)> ResolveVinDefaultsAsync(string? vin)
        {
            if (string.IsNullOrWhiteSpace(vin) || vin.Length < 3)
            {
                return (null, null);
            }

            var wmiCode = vin.Substring(0, 3).ToUpperInvariant();

            var wmc = await _context.WorldManufacturerCodes
                .FirstOrDefaultAsync(w => w.Code == wmiCode);

            if (wmc == null || string.IsNullOrEmpty(wmc.Make))
            {
                return (null, null);
            }

            string? modelNo = null;

            if (vin.Length >= 7)
            {
                var modelCandidate = vin.Substring(3, 4).ToUpperInvariant();

                var model = await _context.VehicleModels
                    .FirstOrDefaultAsync(m => m.Code == modelCandidate && m.Make == wmc.Make);

                if (model != null)
                {
                    modelNo = model.Code;
                }
            }

            modelNo ??= wmc.Default_Model;

            return (wmc.Make, modelNo);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.VehiclesEdit)]
        public async Task<IActionResult> Card(VehicleCardViewModel vm)
        {
            var isNew = string.IsNullOrEmpty(vm.OriginalVIN);

            if (isNew && await _context.Vehicles.AnyAsync(v => v.VIN == vm.VIN))
            {
                ModelState.AddModelError(nameof(vm.VIN), "Vozidlo s tímto VIN již existuje.");
            }

            if (isNew && (string.IsNullOrWhiteSpace(vm.Make_Code) || string.IsNullOrWhiteSpace(vm.Model_No)))
            {
                var (makeCode, modelNo) = await ResolveVinDefaultsAsync(vm.VIN);

                if (string.IsNullOrWhiteSpace(vm.Make_Code) && makeCode != null)
                {
                    vm.Make_Code = makeCode;
                }

                if (string.IsNullOrWhiteSpace(vm.Model_No) && modelNo != null)
                {
                    vm.Model_No = modelNo;
                }
            }

            await ValidateLookupFieldsAsync(vm);

            if (!ModelState.IsValid)
            {

                return View(vm);
            }

            Vehicle vehicle;

            if (isNew)
            {
                vehicle = new Vehicle { VIN = vm.VIN };
                _context.Vehicles.Add(vehicle);
            }
            else
            {
                var existing = await _context.Vehicles.FirstOrDefaultAsync(v => v.VIN == vm.OriginalVIN);

                if (existing == null)
                {
                    return NotFound();
                }

                vehicle = existing;
            }

            vehicle.Vehicle_Status = vm.Vehicle_Status;
            vehicle.Model_No = vm.Model_No;
            vehicle.Search_Description = vm.Search_Description;
            vehicle.Type = vm.Type;
            vehicle.Vendor_No = vm.Vendor_No;
            vehicle.Net_Weight = vm.Net_Weight;
            vehicle.Blocked = vm.Blocked;
            vehicle.Location_Code = vm.Location_Code;
            vehicle.Gen_Prod_Posting_Group = vm.Gen_Prod_Posting_Group;
            vehicle.VAT_Prod_Posting_Group = vm.VAT_Prod_Posting_Group;
            vehicle.Country_of_Origin_Code = vm.Country_of_Origin_Code;
            vehicle.No_Series = vm.No_Series;
            vehicle.Department_Code = vm.Department_Code;
            vehicle.Make_Code = vm.Make_Code;
            vehicle.Variant_Code = vm.Variant_Code;
            vehicle.Customer_No = vm.Customer_No;
            vehicle.License_No = vm.License_No;
            vehicle.Mileage = vm.Mileage;
            vehicle.Prod_Year = vm.Prod_Year;
            vehicle.Initial_Registration = vm.Initial_Registration;
            vehicle.Last_Date_Modified = DateOnly.FromDateTime(DateTime.Today);

            await _context.SaveChangesAsync();

            return RedirectToAction("Card", new { id = vehicle.VIN });
        }

        // Each of these fields is a type-ahead over a lookup table (číselník), so the posted
        // value is checked and normalised to the code as that table spells it; an unknown one
        // lands in ModelState and the card comes back with the error next to the field.
        private async Task ValidateLookupFieldsAsync(VehicleCardViewModel vm)
        {
            vm.Make_Code = await this.ResolveOrInvalidAsync(vm.Make_Code, nameof(vm.Make_Code), "Make");

            vm.Model_No = await this.ResolveOrInvalidAsync(vm.Model_No, nameof(vm.Model_No), "Model");

            vm.Customer_No = await this.ResolveOrInvalidAsync(vm.Customer_No, nameof(vm.Customer_No), "Customer");

            vm.Vendor_No = await this.ResolveOrInvalidAsync(vm.Vendor_No, nameof(vm.Vendor_No), "Vendor");

            vm.Location_Code = await this.ResolveOrInvalidAsync(vm.Location_Code, nameof(vm.Location_Code), "Location");

            vm.Country_of_Origin_Code = await this.ResolveOrInvalidAsync(vm.Country_of_Origin_Code, nameof(vm.Country_of_Origin_Code), "Country");
        }

        /// <summary>
        /// Only the locations the user may work with: a line cannot be moved to a warehouse
        /// they have no business in. The header's own location is kept in the list even if it
        /// is not theirs, so an existing document still shows where it belongs.
        /// </summary>
    }
}
