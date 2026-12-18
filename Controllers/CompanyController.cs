using CARDIS.Authorization;
using CARDIS.Data;
using CARDIS.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Controllers
{
    /// <summary>
    /// Setup → Údaje o společnosti: the one Company_Information row, edited in place like the
    /// other singleton settings pages. Printed documents read it through
    /// Services.ICompanyInfoService, never this controller.
    /// </summary>
    [HasPermission(Permissions.SetupCompanyView)]
    public class CompanyController : Controller
    {
        private readonly CardisDbContext _context;

        public CompanyController(CardisDbContext context)
        {
            _context = context;
        }

        public async Task<IActionResult> Index()
        {
            var company = await _context.CompanyInformations.FirstOrDefaultAsync(c => c.Primary_Key == "");

            if (company == null)
            {
                // The migration seeds the row; this only covers a database the migration has
                // not reached yet, so the card still has something to post back against.
                company = new CompanyInformation();
                _context.CompanyInformations.Add(company);
                await _context.SaveChangesAsync();
            }

            return View(company);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.SetupCompanyEdit)]
        public async Task<IActionResult> Index(CompanyInformation model)
        {
            var company = await _context.CompanyInformations.FirstOrDefaultAsync(c => c.Primary_Key == "");

            if (company == null)
            {
                return NotFound();
            }

            company.Name = model.Name;
            company.Name_2 = model.Name_2;
            company.Address = model.Address;
            company.Address_2 = model.Address_2;
            company.Post_Code = model.Post_Code;
            company.City = model.City;
            company.Country_Code = model.Country_Code;
            company.Registration_No = model.Registration_No;
            company.VAT_Registration_No = model.VAT_Registration_No;
            company.Phone_No = model.Phone_No;
            company.Email = model.Email;
            company.Home_Page = model.Home_Page;
            company.Bank_Name = model.Bank_Name;
            company.Bank_Account_No = model.Bank_Account_No;
            company.Swift_Code = model.Swift_Code;
            company.Registry_Note = model.Registry_Note;
            company.Logo_Path = model.Logo_Path;

            await _context.SaveChangesAsync();

            TempData["PostSuccess"] = "Údaje o společnosti byly uloženy.";

            return RedirectToAction(nameof(Index));
        }
    }
}
