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
    [HasPermission(Permissions.SetupVehiclesView)]
    public class MakesController : Controller
    {
        private readonly CardisDbContext _context;
        private readonly IDeletionGuard _deletionGuard;

        public MakesController(CardisDbContext context, IDeletionGuard deletionGuard)
        {
            _context = context;
            _deletionGuard = deletionGuard;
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

            // Why Smazat cannot be pressed, from the same guard that would refuse the post.
            ViewBag.DeleteRefusal = (await _deletionGuard.CheckRecordAsync(
                DeletionEntities.Make, make.Code)).Message;

            return View(vm);
        }

        /// <summary>
        /// Takes the make out. Everything hangs off a make - items, the catalogue, models,
        /// vehicles, price rules - so this succeeds only for one nobody ever used. There is no
        /// Blocked flag on a make, so there is nothing to offer instead.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.SetupVehiclesEdit)]
        public async Task<IActionResult> Delete(string id)
        {
            var outcome = await _deletionGuard.DeleteRecordAsync(DeletionEntities.Make, id);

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
            vm.Warranty = await this.ResolveOrInvalidAsync(vm.Warranty, nameof(vm.Warranty), "Customer");

            vm.Serv_Contract = await this.ResolveOrInvalidAsync(vm.Serv_Contract, nameof(vm.Serv_Contract), "Customer");
        }

    }
}
