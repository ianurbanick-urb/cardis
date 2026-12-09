using CARDIS.Authorization;
using CARDIS.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using CARDIS.Models;
using CARDIS.ViewModels;

namespace CARDIS.Controllers
{
    [HasPermission(Permissions.SetupVehiclesView)]
    public class MakesController : Controller
    {
        private readonly CardisDbContext _context;

        public MakesController(CardisDbContext context)
        {
            _context = context;
        }

        public async Task<IActionResult> Index()
        {
            var makes = await _context.Makes
                .OrderBy(m => m.Code)
                .ToListAsync();

            return View(makes);
        }

        [HasPermission(Permissions.SetupVehiclesEdit)]
        public async Task<IActionResult> New()
        {
            var vm = new MakeCardViewModel();

            await PopulateCustomerListAsync(null, "WarrantyList");
            await PopulateCustomerListAsync(null, "ServContractList");

            return View("Card", vm);
        }

        public async Task<IActionResult> Card(string id)
        {
            var make = await _context.Makes.FirstOrDefaultAsync(m => m.Code == id);

            if (make == null)
            {
                return NotFound();
            }

            var vm = new MakeCardViewModel
            {
                OriginalCode = make.Code,
                Code = make.Code,
                Description = make.Description,
                Warranty = make.Warranty,
                Serv_Contract = make.Serv_Contract
            };

            await PopulateCustomerListAsync(make.Warranty, "WarrantyList");
            await PopulateCustomerListAsync(make.Serv_Contract, "ServContractList");

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.SetupVehiclesEdit)]
        public async Task<IActionResult> Card(MakeCardViewModel vm)
        {
            var isNew = string.IsNullOrEmpty(vm.OriginalCode);

            if (isNew && await _context.Makes.AnyAsync(m => m.Code == vm.Code))
            {
                ModelState.AddModelError(nameof(vm.Code), "Značka s tímto kódem již existuje.");
            }

            await ValidateLookupFieldsAsync(vm);

            if (!ModelState.IsValid)
            {
                await PopulateCustomerListAsync(vm.Warranty, "WarrantyList");
                await PopulateCustomerListAsync(vm.Serv_Contract, "ServContractList");

                return View(vm);
            }

            Make make;

            if (isNew)
            {
                make = new Make { Code = vm.Code };
                _context.Makes.Add(make);
            }
            else
            {
                var existing = await _context.Makes.FirstOrDefaultAsync(m => m.Code == vm.OriginalCode);

                if (existing == null)
                {
                    return NotFound();
                }

                make = existing;
            }

            make.Description = vm.Description;
            make.Warranty = vm.Warranty;
            make.Serv_Contract = vm.Serv_Contract;

            await _context.SaveChangesAsync();

            return RedirectToAction("Card", new { id = make.Code });
        }

        // Each of these fields is a type-ahead over a lookup table (číselník), so the posted
        // value is checked and normalised to the code as that table spells it; an unknown one
        // lands in ModelState and the form comes back with the error next to the field.
        // Warranty and Serv. Contract both point at a customer.
        private async Task ValidateLookupFieldsAsync(MakeCardViewModel vm)
        {
            vm.Warranty = await this.ResolveOrInvalidAsync(vm.Warranty, nameof(vm.Warranty),
                t => _context.Customers.Where(c => c.CustomerNo == t).Select(c => c.CustomerNo).FirstOrDefaultAsync());

            vm.Serv_Contract = await this.ResolveOrInvalidAsync(vm.Serv_Contract, nameof(vm.Serv_Contract),
                t => _context.Customers.Where(c => c.CustomerNo == t).Select(c => c.CustomerNo).FirstOrDefaultAsync());
        }

        private async Task PopulateCustomerListAsync(string? selectedNo, string viewBagKey)
        {
            var customers = await _context.Customers
                .OrderBy(c => c.CustomerNo)
                .Select(c => new { c.CustomerNo, c.Name })
                .ToListAsync();

            ViewData[viewBagKey] = new SelectList(customers, "CustomerNo", "Name", selectedNo);
        }
    }
}
