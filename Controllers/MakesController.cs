using CARDIS.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using CARDIS.Models;
using CARDIS.ViewModels;

namespace CARDIS.Controllers
{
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
                .OrderBy(m => m.code)
                .ToListAsync();

            return View(makes);
        }

        public async Task<IActionResult> New()
        {
            var vm = new MakeCardViewModel();

            await PopulateCustomerListAsync(null, "WarrantyList");
            await PopulateCustomerListAsync(null, "ServContractList");

            return View("Card", vm);
        }

        public async Task<IActionResult> Card(string id)
        {
            var make = await _context.Makes.FirstOrDefaultAsync(m => m.code == id);

            if (make == null)
            {
                return NotFound();
            }

            var vm = new MakeCardViewModel
            {
                OriginalCode = make.code,
                Code = make.code,
                Description = make.description,
                Warranty = make.Warranty,
                Serv_Contract = make.Serv_Contract
            };

            await PopulateCustomerListAsync(make.Warranty, "WarrantyList");
            await PopulateCustomerListAsync(make.Serv_Contract, "ServContractList");

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Card(MakeCardViewModel vm)
        {
            var isNew = string.IsNullOrEmpty(vm.OriginalCode);

            if (isNew && await _context.Makes.AnyAsync(m => m.code == vm.Code))
            {
                ModelState.AddModelError(nameof(vm.Code), "Značka s tímto kódem již existuje.");
            }

            if (!ModelState.IsValid)
            {
                await PopulateCustomerListAsync(vm.Warranty, "WarrantyList");
                await PopulateCustomerListAsync(vm.Serv_Contract, "ServContractList");

                return View(vm);
            }

            Make make;

            if (isNew)
            {
                make = new Make { code = vm.Code };
                _context.Makes.Add(make);
            }
            else
            {
                var existing = await _context.Makes.FirstOrDefaultAsync(m => m.code == vm.OriginalCode);

                if (existing == null)
                {
                    return NotFound();
                }

                make = existing;
            }

            make.description = vm.Description;
            make.Warranty = vm.Warranty;
            make.Serv_Contract = vm.Serv_Contract;

            await _context.SaveChangesAsync();

            return RedirectToAction("Card", new { id = make.code });
        }

        private async Task PopulateCustomerListAsync(string? selectedNo, string viewBagKey)
        {
            var customers = await _context.Customers
                .OrderBy(c => c.CustomerNo)
                .Select(c => new { c.CustomerNo, Display = c.CustomerNo + " - " + c.Name })
                .ToListAsync();

            ViewData[viewBagKey] = new SelectList(customers, "CustomerNo", "Display", selectedNo);
        }
    }
}
