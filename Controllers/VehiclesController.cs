using CARDIS.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using CARDIS.Models;
using CARDIS.ViewModels;

namespace CARDIS.Controllers
{
    public class VehiclesController : Controller
    {
        private readonly CardisDbContext _context;

        public VehiclesController(CardisDbContext context)
        {
            _context = context;
        }

        public async Task<IActionResult> Index()
        {
            var vehicles = await _context.Vehicles
                .OrderBy(v => v.VIN)
                .ToListAsync();

            return View(vehicles);
        }

        public async Task<IActionResult> New()
        {
            var vm = new VehicleCardViewModel();

            await PopulateMakeListAsync(null);
            await PopulateModelListAsync(null);
            await PopulateVendorListAsync(null);
            await PopulateLocationListAsync(null);
            await PopulateCountryListAsync(null);
            await PopulateCustomerListAsync(null);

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

            await PopulateMakeListAsync(vehicle.Make_Code);
            await PopulateModelListAsync(vehicle.Model_No);
            await PopulateVendorListAsync(vehicle.Vendor_No);
            await PopulateLocationListAsync(vehicle.Location_Code);
            await PopulateCountryListAsync(vehicle.Country_of_Origin_Code);
            await PopulateCustomerListAsync(vehicle.Customer_No);

            return View(vm);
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

            if (!ModelState.IsValid)
            {
                await PopulateMakeListAsync(vm.Make_Code);
                await PopulateModelListAsync(vm.Model_No);
                await PopulateVendorListAsync(vm.Vendor_No);
                await PopulateLocationListAsync(vm.Location_Code);
                await PopulateCountryListAsync(vm.Country_of_Origin_Code);
                await PopulateCustomerListAsync(vm.Customer_No);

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

        private async Task PopulateMakeListAsync(string? selectedCode)
        {
            var makes = await _context.Makes
                .OrderBy(m => m.Code)
                .Select(m => new { m.Code, Display = m.Code + " - " + m.Description })
                .ToListAsync();

            ViewBag.MakeList = new SelectList(makes, "Code", "Display", selectedCode);
        }

        private async Task PopulateModelListAsync(string? selectedCode)
        {
            var models = await _context.VehicleModels
                .OrderBy(m => m.Code)
                .Select(m => new { m.Code, Display = m.Code + " - " + m.Description })
                .ToListAsync();

            ViewBag.ModelList = new SelectList(models, "Code", "Display", selectedCode);
        }

        private async Task PopulateVendorListAsync(string? selectedNo)
        {
            var vendors = await _context.Vendors
                .OrderBy(v => v.No_)
                .Select(v => new { v.No_, Display = v.No_ + " - " + v.Name })
                .ToListAsync();

            ViewBag.VendorList = new SelectList(vendors, "No_", "Display", selectedNo);
        }

        private async Task PopulateLocationListAsync(string? selectedCode)
        {
            var locations = await _context.Locations
                .OrderBy(l => l.Code)
                .Select(l => new { l.Code, Display = l.Code + " - " + l.Description })
                .ToListAsync();

            ViewBag.LocationList = new SelectList(locations, "Code", "Display", selectedCode);
        }

        private async Task PopulateCountryListAsync(string? selectedCode)
        {
            var countries = await _context.Countries
                .OrderBy(c => c.Code)
                .Select(c => new { c.Code, Display = c.Code + " - " + c.Description })
                .ToListAsync();

            ViewBag.CountryList = new SelectList(countries, "Code", "Display", selectedCode);
        }

        private async Task PopulateCustomerListAsync(string? selectedNo)
        {
            var customers = await _context.Customers
                .OrderBy(c => c.CustomerNo)
                .Select(c => new { c.CustomerNo, Display = c.CustomerNo + " - " + c.Name })
                .ToListAsync();

            ViewBag.CustomerList = new SelectList(customers, "CustomerNo", "Display", selectedNo);
        }
    }
}
