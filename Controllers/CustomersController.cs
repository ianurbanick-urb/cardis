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
    [HasPermission(Permissions.CustomersView)]
    public class CustomersController : Controller
    {
        private readonly CardisDbContext _context;
        private readonly NumberSeriesService _numberSeriesService;
        private readonly ICurrentUserService _currentUser;

        public CustomersController(
            
            CardisDbContext context,
            NumberSeriesService numberSeriesService,
            ICurrentUserService currentUser)
        {
            _context = context;
            _numberSeriesService = numberSeriesService;
            _currentUser = currentUser;
        }

        public async Task<IActionResult> Index()
        {
            var customers = await _context.Customers
                .OrderBy(c => c.CustomerNo)
                .ToListAsync();

            return View(customers);
        }
        [HasPermission(Permissions.CustomersEdit)]
        public async Task<IActionResult> New()
        {
            var (customerNo, _) = await _numberSeriesService.GetNextNoAsync(
                NoSeriesRegisters.Customer, _currentUser.BranchCode, _currentUser.GetDefaultLocationCode());

            var tenantId = Guid.NewGuid();

            var address = new Address
            {
                TenantID = tenantId
            };

            _context.Addresses.Add(address);

            await _context.SaveChangesAsync();

            var customer = new Customer
            {
                CustomerID = Guid.NewGuid(),
                TenantID = tenantId,
                CustomerNo = customerNo,
                Name = "New Customer",
                AddressID = address.ID
            };

            _context.Customers.Add(customer);

            _context.AddressLinks.Add(new AddressLink
            {
                AddressID = address.ID,
                LinkTypeCode = "CUSTOMER",
                EntityID = customer.CustomerID
            });

            await _context.SaveChangesAsync();

            return RedirectToAction("Card", new { id = customer.CustomerID });
        }


        public async Task<IActionResult> Card(Guid id)
        {
            var customer = await _context.Customers
                .Include(c => c.Address)
                .FirstOrDefaultAsync(c => c.CustomerID == id);

            if (customer == null)
            {
                return NotFound();
            }

            var vm = new CustomerCardViewModel
            {
                CustomerID = customer.CustomerID,
                AddressID = customer.AddressID,

                CustomerNo = customer.CustomerNo,
                Name = customer.Name,
                Name2 = customer.Name2,
                RegisteredName = customer.RegisteredName,
                RegistrationNo = customer.RegistrationNo,
                VATRegistrationNo = customer.VATRegistrationNo,
                CustomerTypeCode = customer.CustomerTypeCode,
                TitleCode = customer.TitleCode,

                CustomerPostingGroup = customer.CustomerPostingGroup,
                CustomerPriceGroup = customer.CustomerPriceGroup,
                GeneralGroupCode = customer.GeneralGroupCode,
                VATGroupCode = customer.VATGroupCode,
                PaymentTermsCode = customer.PaymentTermsCode,
                PaymentMethodCode = customer.PaymentMethodCode,
                CurrencyCode = customer.CurrencyCode,
                SalespersonCode = customer.SalespersonCode,
                LanguageCode = customer.LanguageCode,

                AddressLine1 = customer.Address?.AddressLine1,
                AddressLine2 = customer.Address?.AddressLine2,
                PostCodeCode = customer.Address?.PostCodeCode,
                City = customer.Address?.City,
                CountryCode = customer.Address?.CountryCode,

                PhoneNo = customer.Address?.PhoneNo,
                MobilePhoneNo = customer.Address?.MobilePhoneNo,
                Email = customer.Address?.Email,
                InvoicingEmail = customer.Address?.InvoicingEmail
            };

            await PopulateSalespersonListAsync(customer.SalespersonCode);
            await PopulateLanguageListAsync(customer.LanguageCode);
            await PopulateCountryListAsync(customer.Address?.CountryCode);
            await PopulatePostCodeListAsync(customer.Address?.PostCodeCode);
            await PopulateCustomerTypeListAsync(customer.CustomerTypeCode);
            await PopulateTitleListAsync(customer.TitleCode);
            await PopulateCustomerPostingGroupListAsync(customer.CustomerPostingGroup);
            await PopulateGeneralGroupListAsync(customer.GeneralGroupCode);
            await PopulateVatGroupListAsync(customer.VATGroupCode);
            await PopulatePaymentTermListAsync(customer.PaymentTermsCode);
            await PopulatePaymentMethodListAsync(customer.PaymentMethodCode);

            return View(vm);
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.CustomersEdit)]
        public async Task<IActionResult> Card(CustomerCardViewModel vm)
        {
            var customer = await _context.Customers
                .Include(c => c.Address)
                .FirstOrDefaultAsync(c => c.CustomerID == vm.CustomerID);

            if (customer == null)
            {
                return NotFound();
            }

            await ValidateLookupFieldsAsync(vm);

            if (!ModelState.IsValid)
            {
                await PopulateSalespersonListAsync(vm.SalespersonCode);
                await PopulateLanguageListAsync(vm.LanguageCode);
                await PopulateCountryListAsync(vm.CountryCode);
                await PopulatePostCodeListAsync(vm.PostCodeCode);
                await PopulateCustomerTypeListAsync(vm.CustomerTypeCode);
                await PopulateTitleListAsync(vm.TitleCode);
                await PopulateCustomerPostingGroupListAsync(vm.CustomerPostingGroup);
                await PopulateGeneralGroupListAsync(vm.GeneralGroupCode);
                await PopulateVatGroupListAsync(vm.VATGroupCode);
                await PopulatePaymentTermListAsync(vm.PaymentTermsCode);
                await PopulatePaymentMethodListAsync(vm.PaymentMethodCode);

                return View(vm);
            }

            customer.Name = vm.Name;
            customer.Name2 = vm.Name2;
            customer.RegisteredName = vm.RegisteredName;
            customer.RegistrationNo = vm.RegistrationNo;
            customer.VATRegistrationNo = vm.VATRegistrationNo;
            customer.CustomerTypeCode = vm.CustomerTypeCode;
            customer.TitleCode = vm.TitleCode;

            customer.CustomerPostingGroup = vm.CustomerPostingGroup;
            customer.CustomerPriceGroup = vm.CustomerPriceGroup;
            customer.GeneralGroupCode = vm.GeneralGroupCode;
            customer.VATGroupCode = vm.VATGroupCode;
            customer.PaymentTermsCode = vm.PaymentTermsCode;
            customer.PaymentMethodCode = vm.PaymentMethodCode;
            customer.CurrencyCode = vm.CurrencyCode;
            customer.SalespersonCode = vm.SalespersonCode;
            customer.LanguageCode = vm.LanguageCode;

            if (customer.Address != null)
            {
                var postCode = vm.PostCodeCode?.Trim();

                customer.Address.AddressLine1 = vm.AddressLine1;
                customer.Address.AddressLine2 = vm.AddressLine2;
                customer.Address.PostCodeCode = postCode;
                customer.Address.City = vm.City;
                customer.Address.CountryCode = vm.CountryCode;

                customer.Address.PhoneNo = vm.PhoneNo;
                customer.Address.MobilePhoneNo = vm.MobilePhoneNo;
                customer.Address.Email = vm.Email;
                customer.Address.InvoicingEmail = vm.InvoicingEmail;

                await EnsurePostCodeExistsAsync(postCode, vm.City, vm.CountryCode);
            }

            await _context.SaveChangesAsync();

            return RedirectToAction("Card", new { id = customer.CustomerID });
        }

        // Each of these fields is a type-ahead over a lookup table (číselník), so the posted
        // value is checked and normalised to the code as that table spells it; an unknown one
        // lands in ModelState and the card comes back with the error next to the field.
        // Post Code is deliberately left out: EnsurePostCodeExistsAsync creates a missing
        // one from what was typed, which is why that field was already a type-ahead.
        private async Task ValidateLookupFieldsAsync(CustomerCardViewModel vm)
        {
            vm.CustomerTypeCode = await this.ResolveOrInvalidAsync(vm.CustomerTypeCode, nameof(vm.CustomerTypeCode),
                t => _context.CustomerTypes.Where(c => c.Code == t).Select(c => c.Code).FirstOrDefaultAsync());

            vm.TitleCode = await this.ResolveOrInvalidAsync(vm.TitleCode, nameof(vm.TitleCode),
                t => _context.Titles.Where(x => x.Code == t).Select(x => x.Code).FirstOrDefaultAsync());

            vm.LanguageCode = await this.ResolveOrInvalidAsync(vm.LanguageCode, nameof(vm.LanguageCode),
                t => _context.Languages.Where(l => l.Code == t).Select(l => l.Code).FirstOrDefaultAsync());

            vm.CountryCode = await this.ResolveOrInvalidAsync(vm.CountryCode, nameof(vm.CountryCode),
                t => _context.Countries.Where(c => c.Code == t).Select(c => c.Code).FirstOrDefaultAsync());

            vm.CustomerPostingGroup = await this.ResolveOrInvalidAsync(vm.CustomerPostingGroup, nameof(vm.CustomerPostingGroup),
                t => _context.CustomerPostingGroups.Where(g => g.Code == t).Select(g => g.Code).FirstOrDefaultAsync());

            vm.SalespersonCode = await this.ResolveOrInvalidAsync(vm.SalespersonCode, nameof(vm.SalespersonCode),
                t => _context.Salespersons.Where(s => s.Code == t).Select(s => s.Code).FirstOrDefaultAsync());

            vm.PaymentTermsCode = await this.ResolveOrInvalidAsync(vm.PaymentTermsCode, nameof(vm.PaymentTermsCode),
                t => _context.PaymentTerms.Where(p => p.Code == t).Select(p => p.Code).FirstOrDefaultAsync());

            vm.PaymentMethodCode = await this.ResolveOrInvalidAsync(vm.PaymentMethodCode, nameof(vm.PaymentMethodCode),
                t => _context.PaymentMethods.Where(p => p.Code == t).Select(p => p.Code).FirstOrDefaultAsync());

            vm.GeneralGroupCode = await this.ResolveOrInvalidAsync(vm.GeneralGroupCode, nameof(vm.GeneralGroupCode),
                t => _context.GeneralGroups.Where(g => g.Code == t).Select(g => g.Code).FirstOrDefaultAsync());

            vm.VATGroupCode = await this.ResolveOrInvalidAsync(vm.VATGroupCode, nameof(vm.VATGroupCode),
                t => _context.VatGroups.Where(g => g.Code == t).Select(g => g.Code).FirstOrDefaultAsync());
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

        private async Task PopulateSalespersonListAsync(string? selectedCode)
        {
            var salespeople = await _context.Salespersons
                .OrderBy(s => s.Code)
                .Select(s => new { s.Code, s.Description })
                .ToListAsync();

            ViewBag.SalespersonList = new SelectList(salespeople, "Code", "Description", selectedCode);
        }

        private async Task PopulateLanguageListAsync(string? selectedCode)
        {
            var languages = await _context.Languages
                .OrderBy(l => l.Code)
                .Select(l => new { l.Code, l.Description })
                .ToListAsync();

            ViewBag.LanguageList = new SelectList(languages, "Code", "Description", selectedCode);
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

        private async Task PopulateCustomerTypeListAsync(string? selectedCode)
        {
            var customerTypes = await _context.CustomerTypes
                .OrderBy(t => t.Code)
                .Select(t => new { t.Code, t.Description })
                .ToListAsync();

            ViewBag.CustomerTypeList = new SelectList(customerTypes, "Code", "Description", selectedCode);
        }

        private async Task PopulateTitleListAsync(string? selectedCode)
        {
            var titles = await _context.Titles
                .OrderBy(t => t.Code)
                .Select(t => new { t.Code, t.Description })
                .ToListAsync();

            ViewBag.TitleList = new SelectList(titles, "Code", "Description", selectedCode);
        }

        private async Task PopulateCustomerPostingGroupListAsync(string? selectedCode)
        {
            var groups = await _context.CustomerPostingGroups
                .OrderBy(g => g.Code)
                .Select(g => new { g.Code, g.Description })
                .ToListAsync();

            ViewBag.CustomerPostingGroupList = new SelectList(groups, "Code", "Description", selectedCode);
        }

        private async Task PopulateGeneralGroupListAsync(string? selectedCode)
        {
            var groups = await _context.GeneralGroups
                .OrderBy(g => g.Code)
                .Select(g => new { g.Code, g.Description })
                .ToListAsync();

            ViewBag.GeneralGroupList = new SelectList(groups, "Code", "Description", selectedCode);
        }

        private async Task PopulateVatGroupListAsync(string? selectedCode)
        {
            var groups = await _context.VatGroups
                .OrderBy(g => g.Code)
                .Select(g => new { g.Code, g.Description })
                .ToListAsync();

            ViewBag.VatGroupList = new SelectList(groups, "Code", "Description", selectedCode);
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
    }
}
