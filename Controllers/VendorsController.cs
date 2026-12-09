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
    [HasPermission(Permissions.VendorsView)]
    public class VendorsController : Controller
    {
        private readonly CardisDbContext _context;
        private readonly NumberSeriesService _numberSeriesService;
        private readonly ICurrentUserService _currentUser;

        public VendorsController(
            CardisDbContext context, NumberSeriesService numberSeriesService,
            ICurrentUserService currentUser)
        {
            _context = context;
            _numberSeriesService = numberSeriesService;
            _currentUser = currentUser;
        }

        public async Task<IActionResult> Index()
        {
            var vendors = await _context.Vendors
                .OrderBy(v => v.No_)
                .ToListAsync();

            return View(vendors);
        }

        [HasPermission(Permissions.VendorsEdit)]
        public async Task<IActionResult> New()
        {
            var (vendorNo, _) = await _numberSeriesService.GetNextNoAsync(
                NoSeriesRegisters.Vendor, _currentUser.BranchCode, _currentUser.GetDefaultLocationCode());

            if (string.IsNullOrEmpty(vendorNo))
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

            var vendor = new Vendor
            {
                No_ = vendorNo,
                VendorID = Guid.NewGuid(),
                TenantID = Guid.NewGuid()
            };

            var address = new Address { TenantID = vendor.TenantID };
            _context.Addresses.Add(address);
            vendor.Address = address;

            _context.Vendors.Add(vendor);

            _context.AddressLinks.Add(new AddressLink
            {
                Address = address,
                LinkTypeCode = "VENDOR",
                EntityID = vendor.VendorID
            });

            await _context.SaveChangesAsync();

            return RedirectToAction("Card", new { id = vendor.No_ });
        }

        public async Task<IActionResult> Card(string id)
        {
            var vendor = await _context.Vendors
                .Include(v => v.Address)
                .FirstOrDefaultAsync(v => v.No_ == id);

            if (vendor == null)
            {
                return NotFound();
            }

            var vm = new VendorCardViewModel
            {
                OriginalNo = vendor.No_,
                AddressID = vendor.AddressID,
                No_ = vendor.No_,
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

                AddressLine1 = vendor.Address?.AddressLine1,
                AddressLine2 = vendor.Address?.AddressLine2,
                PostCodeCode = vendor.Address?.PostCodeCode,
                City = vendor.Address?.City,
                CountryCode = vendor.Address?.CountryCode,

                PhoneNo = vendor.Address?.PhoneNo,
                MobilePhoneNo = vendor.Address?.MobilePhoneNo,
                Email = vendor.Address?.Email,
                InvoicingEmail = vendor.Address?.InvoicingEmail
            };

            await PopulatePaymentTermListAsync(vendor.PaymentTermsCode);
            await PopulatePaymentMethodListAsync(vendor.PaymentMethodCode);
            await PopulateLanguageListAsync(vendor.LanguageCode);
            await PopulateVatGroupListAsync(vendor.VATGroupCode);
            await PopulateGeneralGroupListAsync(vendor.GeneralGroupCode);
            await PopulateCountryListAsync(vendor.Address?.CountryCode);
            await PopulatePostCodeListAsync(vendor.Address?.PostCodeCode);

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.VendorsEdit)]
        public async Task<IActionResult> Card(VendorCardViewModel vm)
        {
            var isNew = string.IsNullOrEmpty(vm.OriginalNo);

            if (isNew && await _context.Vendors.AnyAsync(v => v.No_ == vm.No_))
            {
                ModelState.AddModelError(nameof(vm.No_), "Dodavatel s tímto číslem již existuje.");
            }

            await ValidateLookupFieldsAsync(vm);

            if (!ModelState.IsValid)
            {
                await PopulatePaymentTermListAsync(vm.PaymentTermsCode);
                await PopulatePaymentMethodListAsync(vm.PaymentMethodCode);
                await PopulateLanguageListAsync(vm.LanguageCode);
                await PopulateVatGroupListAsync(vm.VATGroupCode);
                await PopulateGeneralGroupListAsync(vm.GeneralGroupCode);
                await PopulateCountryListAsync(vm.CountryCode);
                await PopulatePostCodeListAsync(vm.PostCodeCode);

                return View(vm);
            }

            Vendor vendor;

            if (isNew)
            {
                vendor = new Vendor
                {
                    No_ = vm.No_,
                    VendorID = Guid.NewGuid(),
                    TenantID = Guid.NewGuid()
                };

                var address = new Address { TenantID = vendor.TenantID };
                _context.Addresses.Add(address);
                vendor.Address = address;

                _context.Vendors.Add(vendor);

                _context.AddressLinks.Add(new AddressLink
                {
                    Address = address,
                    LinkTypeCode = "VENDOR",
                    EntityID = vendor.VendorID
                });
            }
            else
            {
                var existing = await _context.Vendors
                    .Include(v => v.Address)
                    .FirstOrDefaultAsync(v => v.No_ == vm.OriginalNo);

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
                var postCode = vm.PostCodeCode?.Trim();

                vendor.Address.AddressLine1 = vm.AddressLine1;
                vendor.Address.AddressLine2 = vm.AddressLine2;
                vendor.Address.PostCodeCode = postCode;
                vendor.Address.City = vm.City;
                vendor.Address.CountryCode = vm.CountryCode;

                vendor.Address.PhoneNo = vm.PhoneNo;
                vendor.Address.MobilePhoneNo = vm.MobilePhoneNo;
                vendor.Address.Email = vm.Email;
                vendor.Address.InvoicingEmail = vm.InvoicingEmail;

                await EnsurePostCodeExistsAsync(postCode, vm.City, vm.CountryCode);
            }

            await _context.SaveChangesAsync();

            return RedirectToAction("Card", new { id = vendor.No_ });
        }

        private async Task EnsurePostCodeExistsAsync(string? code, string? city, string? countryCode)
        {
            if (string.IsNullOrWhiteSpace(code))
            {
                return;
            }

            var exists = await _context.PostCodes.AnyAsync(p => p.Code == code);

            if (!exists)
            {
                _context.PostCodes.Add(new PostCode
                {
                    Code = code,
                    City = city,
                    CountryCode = countryCode ?? "CZ"
                });
            }
        }

        // Each of these fields is a type-ahead over a lookup table (číselník), so the posted
        // value is checked and normalised to the code as that table spells it; an unknown one
        // lands in ModelState and the card comes back with the error next to the field.
        // Post Code is deliberately left out: a missing one is created from what was typed,
        // which is why that field was already a type-ahead.
        private async Task ValidateLookupFieldsAsync(VendorCardViewModel vm)
        {
            vm.PaymentTermsCode = await this.ResolveOrInvalidAsync(vm.PaymentTermsCode, nameof(vm.PaymentTermsCode),
                t => _context.PaymentTerms.Where(p => p.Code == t).Select(p => p.Code).FirstOrDefaultAsync());

            vm.PaymentMethodCode = await this.ResolveOrInvalidAsync(vm.PaymentMethodCode, nameof(vm.PaymentMethodCode),
                t => _context.PaymentMethods.Where(p => p.Code == t).Select(p => p.Code).FirstOrDefaultAsync());

            vm.LanguageCode = await this.ResolveOrInvalidAsync(vm.LanguageCode, nameof(vm.LanguageCode),
                t => _context.Languages.Where(l => l.Code == t).Select(l => l.Code).FirstOrDefaultAsync());

            vm.VATGroupCode = await this.ResolveOrInvalidAsync(vm.VATGroupCode, nameof(vm.VATGroupCode),
                t => _context.VatGroups.Where(g => g.Code == t).Select(g => g.Code).FirstOrDefaultAsync());

            vm.GeneralGroupCode = await this.ResolveOrInvalidAsync(vm.GeneralGroupCode, nameof(vm.GeneralGroupCode),
                t => _context.GeneralGroups.Where(g => g.Code == t).Select(g => g.Code).FirstOrDefaultAsync());

            vm.CountryCode = await this.ResolveOrInvalidAsync(vm.CountryCode, nameof(vm.CountryCode),
                t => _context.Countries.Where(c => c.Code == t).Select(c => c.Code).FirstOrDefaultAsync());
        }

        private async Task PopulatePaymentTermListAsync(string? selectedCode)
        {
            var terms = await _context.PaymentTerms
                .OrderBy(t => t.Code)
                .Select(t => new { t.Code, t.Description })
                .ToListAsync();

            ViewBag.PaymentTermList = new SelectList(terms, "Code", "Description", selectedCode);
        }

        private async Task PopulatePaymentMethodListAsync(string? selectedCode)
        {
            var methods = await _context.PaymentMethods
                .OrderBy(m => m.Code)
                .Select(m => new { m.Code, m.Description })
                .ToListAsync();

            ViewBag.PaymentMethodList = new SelectList(methods, "Code", "Description", selectedCode);
        }

        private async Task PopulateLanguageListAsync(string? selectedCode)
        {
            var languages = await _context.Languages
                .OrderBy(l => l.Code)
                .Select(l => new { l.Code, l.Description })
                .ToListAsync();

            ViewBag.LanguageList = new SelectList(languages, "Code", "Description", selectedCode);
        }

        private async Task PopulateVatGroupListAsync(string? selectedCode)
        {
            var groups = await _context.VatGroups
                .OrderBy(g => g.Code)
                .Select(g => new { g.Code, g.Description })
                .ToListAsync();

            ViewBag.VatGroupList = new SelectList(groups, "Code", "Description", selectedCode);
        }

        private async Task PopulateGeneralGroupListAsync(string? selectedCode)
        {
            var groups = await _context.GeneralGroups
                .OrderBy(g => g.Code)
                .Select(g => new { g.Code, g.Description })
                .ToListAsync();

            ViewBag.GeneralGroupList = new SelectList(groups, "Code", "Description", selectedCode);
        }

        private async Task PopulateCountryListAsync(string? selectedCode)
        {
            var countries = await _context.Countries
                .OrderBy(c => c.Code)
                .Select(c => new { c.Code, c.Description })
                .ToListAsync();

            ViewBag.CountryList = new SelectList(countries, "Code", "Description", selectedCode);
        }

        private async Task PopulatePostCodeListAsync(string? selectedCode)
        {
            var postCodes = await _context.PostCodes
                .OrderBy(p => p.Code)
                .Select(p => new { p.Code, p.City })
                .ToListAsync();

            ViewBag.PostCodeList = postCodes;
        }
    }
}
