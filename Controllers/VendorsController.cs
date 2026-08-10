using CARDIS.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using CARDIS.Models;
using CARDIS.ViewModels;

namespace CARDIS.Controllers
{
    public class VendorsController : Controller
    {
        private readonly CardisDbContext _context;

        public VendorsController(CardisDbContext context)
        {
            _context = context;
        }

        public async Task<IActionResult> Index()
        {
            var vendors = await _context.Vendors
                .OrderBy(v => v.No)
                .ToListAsync();

            return View(vendors);
        }

        public async Task<IActionResult> New()
        {
            var vm = new VendorCardViewModel();

            await PopulatePaymentTermListAsync(null);
            await PopulatePaymentMethodListAsync(null);
            await PopulateLanguageListAsync(null);
            await PopulateVatGroupListAsync(null);
            await PopulateGeneralGroupListAsync(null);
            await PopulateCountryListAsync(null);
            await PopulatePostCodeListAsync(null);

            return View("Card", vm);
        }

        public async Task<IActionResult> Card(string id)
        {
            var vendor = await _context.Vendors
                .Include(v => v.Address)
                .FirstOrDefaultAsync(v => v.No == id);

            if (vendor == null)
            {
                return NotFound();
            }

            var vm = new VendorCardViewModel
            {
                OriginalNo = vendor.No,
                address_id = vendor.address_id,
                No = vendor.No,
                Name = vendor.Name,
                RegisteredName = vendor.RegisteredName,
                RegistrationNo = vendor.RegistrationNo,
                VATRegistrationNo = vendor.VATRegistrationNo,
                TaxRegistrationNo = vendor.TaxRegistrationNo,
                PaymentTermsCode = vendor.PaymentTermsCode,
                PaymentMethodCode = vendor.PaymentMethodCode,
                CurrencyCode = vendor.CurrencyCode,
                LanguageCode = vendor.LanguageCode,
                VATGroupCode = vendor.VATGroupCode,
                GeneralGroupCode = vendor.GeneralGroupCode,
                Blocked = (vendor.Blocked ?? 0) != 0,

                address_line_1 = vendor.Address?.address_line_1,
                address_line_2 = vendor.Address?.address_line_2,
                post_code = vendor.Address?.post_code,
                city = vendor.Address?.city,
                country_code = vendor.Address?.country_code,

                phone_no = vendor.Address?.phone_no,
                mobile_phone_no = vendor.Address?.mobile_phone_no,
                email = vendor.Address?.email,
                invoicing_email = vendor.Address?.invoicing_email
            };

            await PopulatePaymentTermListAsync(vendor.PaymentTermsCode);
            await PopulatePaymentMethodListAsync(vendor.PaymentMethodCode);
            await PopulateLanguageListAsync(vendor.LanguageCode);
            await PopulateVatGroupListAsync(vendor.VATGroupCode);
            await PopulateGeneralGroupListAsync(vendor.GeneralGroupCode);
            await PopulateCountryListAsync(vendor.Address?.country_code);
            await PopulatePostCodeListAsync(vendor.Address?.post_code);

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Card(VendorCardViewModel vm)
        {
            var isNew = string.IsNullOrEmpty(vm.OriginalNo);

            if (isNew && await _context.Vendors.AnyAsync(v => v.No == vm.No))
            {
                ModelState.AddModelError(nameof(vm.No), "Dodavatel s tímto číslem již existuje.");
            }

            if (!ModelState.IsValid)
            {
                await PopulatePaymentTermListAsync(vm.PaymentTermsCode);
                await PopulatePaymentMethodListAsync(vm.PaymentMethodCode);
                await PopulateLanguageListAsync(vm.LanguageCode);
                await PopulateVatGroupListAsync(vm.VATGroupCode);
                await PopulateGeneralGroupListAsync(vm.GeneralGroupCode);
                await PopulateCountryListAsync(vm.country_code);
                await PopulatePostCodeListAsync(vm.post_code);

                return View(vm);
            }

            Vendor vendor;

            if (isNew)
            {
                vendor = new Vendor
                {
                    No = vm.No,
                    VendorID = Guid.NewGuid(),
                    TenantID = Guid.NewGuid()
                };

                var address = new Address { TenantId = vendor.TenantID };
                _context.Addresses.Add(address);
                vendor.Address = address;

                _context.Vendors.Add(vendor);

                _context.AddressLinks.Add(new AddressLink
                {
                    Address = address,
                    link_type_code = "VENDOR",
                    entity_id = vendor.VendorID
                });
            }
            else
            {
                var existing = await _context.Vendors
                    .Include(v => v.Address)
                    .FirstOrDefaultAsync(v => v.No == vm.OriginalNo);

                if (existing == null)
                {
                    return NotFound();
                }

                vendor = existing;
            }

            vendor.Name = vm.Name;
            vendor.RegisteredName = vm.RegisteredName;
            vendor.RegistrationNo = vm.RegistrationNo;
            vendor.VATRegistrationNo = vm.VATRegistrationNo;
            vendor.TaxRegistrationNo = vm.TaxRegistrationNo;
            vendor.PaymentTermsCode = vm.PaymentTermsCode;
            vendor.PaymentMethodCode = vm.PaymentMethodCode;
            vendor.CurrencyCode = vm.CurrencyCode;
            vendor.LanguageCode = vm.LanguageCode;
            vendor.VATGroupCode = vm.VATGroupCode;
            vendor.GeneralGroupCode = vm.GeneralGroupCode;
            vendor.Blocked = vm.Blocked ? 1 : 0;

            if (vendor.Address != null)
            {
                var postCode = vm.post_code?.Trim();

                vendor.Address.address_line_1 = vm.address_line_1;
                vendor.Address.address_line_2 = vm.address_line_2;
                vendor.Address.post_code = postCode;
                vendor.Address.city = vm.city;
                vendor.Address.country_code = vm.country_code;

                vendor.Address.phone_no = vm.phone_no;
                vendor.Address.mobile_phone_no = vm.mobile_phone_no;
                vendor.Address.email = vm.email;
                vendor.Address.invoicing_email = vm.invoicing_email;

                await EnsurePostCodeExistsAsync(postCode, vm.city, vm.country_code);
            }

            await _context.SaveChangesAsync();

            return RedirectToAction("Card", new { id = vendor.No });
        }

        private async Task EnsurePostCodeExistsAsync(string? code, string? city, string? countryCode)
        {
            if (string.IsNullOrWhiteSpace(code))
            {
                return;
            }

            var exists = await _context.PostCodes.AnyAsync(p => p.code == code);

            if (!exists)
            {
                _context.PostCodes.Add(new PostCode
                {
                    code = code,
                    city = city,
                    country_code = countryCode ?? "CZ"
                });
            }
        }

        private async Task PopulatePaymentTermListAsync(string? selectedCode)
        {
            var terms = await _context.PaymentTerms
                .OrderBy(t => t.code)
                .Select(t => new { t.code, Display = t.code + " - " + t.description })
                .ToListAsync();

            ViewBag.PaymentTermList = new SelectList(terms, "code", "Display", selectedCode);
        }

        private async Task PopulatePaymentMethodListAsync(string? selectedCode)
        {
            var methods = await _context.PaymentMethods
                .OrderBy(m => m.code)
                .Select(m => new { m.code, Display = m.code + " - " + m.description })
                .ToListAsync();

            ViewBag.PaymentMethodList = new SelectList(methods, "code", "Display", selectedCode);
        }

        private async Task PopulateLanguageListAsync(string? selectedCode)
        {
            var languages = await _context.Languages
                .OrderBy(l => l.code)
                .Select(l => new { l.code, Display = l.code + " - " + l.description })
                .ToListAsync();

            ViewBag.LanguageList = new SelectList(languages, "code", "Display", selectedCode);
        }

        private async Task PopulateVatGroupListAsync(string? selectedCode)
        {
            var groups = await _context.VatGroups
                .OrderBy(g => g.code)
                .Select(g => new { g.code, Display = g.code + " - " + g.description })
                .ToListAsync();

            ViewBag.VatGroupList = new SelectList(groups, "code", "Display", selectedCode);
        }

        private async Task PopulateGeneralGroupListAsync(string? selectedCode)
        {
            var groups = await _context.GeneralGroups
                .OrderBy(g => g.code)
                .Select(g => new { g.code, Display = g.code + " - " + g.description })
                .ToListAsync();

            ViewBag.GeneralGroupList = new SelectList(groups, "code", "Display", selectedCode);
        }

        private async Task PopulateCountryListAsync(string? selectedCode)
        {
            var countries = await _context.Countries
                .OrderBy(c => c.code)
                .Select(c => new { c.code, Display = c.code + " - " + c.description })
                .ToListAsync();

            ViewBag.CountryList = new SelectList(countries, "code", "Display", selectedCode);
        }

        private async Task PopulatePostCodeListAsync(string? selectedCode)
        {
            var postCodes = await _context.PostCodes
                .OrderBy(p => p.code)
                .Select(p => new { p.code, p.city })
                .ToListAsync();

            ViewBag.PostCodeList = postCodes;
        }
    }
}
