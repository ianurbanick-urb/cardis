using CARDIS.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using CARDIS.Models;
using CARDIS.Services;
using CARDIS.ViewModels;

namespace CARDIS.Controllers
{
    public class CustomersController : Controller
    {
        private readonly CardisDbContext _context;
        private readonly NumberSeriesService _numberSeriesService;

        public CustomersController(
            CardisDbContext context,
            NumberSeriesService numberSeriesService)
        {
            _context = context;
            _numberSeriesService = numberSeriesService;
        }

        public async Task<IActionResult> Index()
        {
            var customers = await _context.Customers
                .OrderBy(c => c.CustomerNo)
                .ToListAsync();

            return View(customers);
        }
        public async Task<IActionResult> New()
        {
            var customerNo = await _numberSeriesService.GetNextCustomerNoAsync();

            var tenantId = Guid.NewGuid();

            var address = new Address
            {
                TenantId = tenantId
            };

            _context.Addresses.Add(address);

            await _context.SaveChangesAsync();

            var customer = new Customer
            {
                CustomerID = Guid.NewGuid(),
                TenantID = tenantId,
                CustomerNo = customerNo,
                Name = "New Customer",
                address_id = address.ID
            };

            _context.Customers.Add(customer);

            _context.AddressLinks.Add(new AddressLink
            {
                address_id = address.ID,
                link_type_code = "CUSTOMER",
                entity_id = customer.CustomerID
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
                address_id = customer.address_id,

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

                address_line_1 = customer.Address?.address_line_1,
                address_line_2 = customer.Address?.address_line_2,
                post_code = customer.Address?.post_code,
                city = customer.Address?.city,
                country_code = customer.Address?.country_code,

                phone_no = customer.Address?.phone_no,
                mobile_phone_no = customer.Address?.mobile_phone_no,
                email = customer.Address?.email,
                invoicing_email = customer.Address?.invoicing_email
            };

            await PopulateSalespersonListAsync(customer.SalespersonCode);
            await PopulateLanguageListAsync(customer.LanguageCode);
            await PopulateCountryListAsync(customer.Address?.country_code);
            await PopulatePostCodeListAsync(customer.Address?.post_code);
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
        public async Task<IActionResult> Card(CustomerCardViewModel vm)
        {
            var customer = await _context.Customers
                .Include(c => c.Address)
                .FirstOrDefaultAsync(c => c.CustomerID == vm.CustomerID);

            if (customer == null)
            {
                return NotFound();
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
                var postCode = vm.post_code?.Trim();

                customer.Address.address_line_1 = vm.address_line_1;
                customer.Address.address_line_2 = vm.address_line_2;
                customer.Address.post_code = postCode;
                customer.Address.city = vm.city;
                customer.Address.country_code = vm.country_code;

                customer.Address.phone_no = vm.phone_no;
                customer.Address.mobile_phone_no = vm.mobile_phone_no;
                customer.Address.email = vm.email;
                customer.Address.invoicing_email = vm.invoicing_email;

                await EnsurePostCodeExistsAsync(postCode, vm.city, vm.country_code);
            }

            await _context.SaveChangesAsync();

            return RedirectToAction("Card", new { id = customer.CustomerID });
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

        private async Task PopulateSalespersonListAsync(string? selectedCode)
        {
            var salespeople = await _context.Salespersons
                .OrderBy(s => s.code)
                .Select(s => new { s.code, Display = s.code + " - " + s.description })
                .ToListAsync();

            ViewBag.SalespersonList = new SelectList(salespeople, "code", "Display", selectedCode);
        }

        private async Task PopulateLanguageListAsync(string? selectedCode)
        {
            var languages = await _context.Languages
                .OrderBy(l => l.code)
                .Select(l => new { l.code, Display = l.code + " - " + l.description })
                .ToListAsync();

            ViewBag.LanguageList = new SelectList(languages, "code", "Display", selectedCode);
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

        private async Task PopulateCustomerTypeListAsync(string? selectedCode)
        {
            var customerTypes = await _context.CustomerTypes
                .OrderBy(t => t.code)
                .Select(t => new { t.code, Display = t.code + " - " + t.description })
                .ToListAsync();

            ViewBag.CustomerTypeList = new SelectList(customerTypes, "code", "Display", selectedCode);
        }

        private async Task PopulateTitleListAsync(string? selectedCode)
        {
            var titles = await _context.Titles
                .OrderBy(t => t.code)
                .Select(t => new { t.code, Display = t.code + " - " + t.description })
                .ToListAsync();

            ViewBag.TitleList = new SelectList(titles, "code", "Display", selectedCode);
        }

        private async Task PopulateCustomerPostingGroupListAsync(string? selectedCode)
        {
            var groups = await _context.CustomerPostingGroups
                .OrderBy(g => g.code)
                .Select(g => new { g.code, Display = g.code + " - " + g.description })
                .ToListAsync();

            ViewBag.CustomerPostingGroupList = new SelectList(groups, "code", "Display", selectedCode);
        }

        private async Task PopulateGeneralGroupListAsync(string? selectedCode)
        {
            var groups = await _context.GeneralGroups
                .OrderBy(g => g.code)
                .Select(g => new { g.code, Display = g.code + " - " + g.description })
                .ToListAsync();

            ViewBag.GeneralGroupList = new SelectList(groups, "code", "Display", selectedCode);
        }

        private async Task PopulateVatGroupListAsync(string? selectedCode)
        {
            var groups = await _context.VatGroups
                .OrderBy(g => g.code)
                .Select(g => new { g.code, Display = g.code + " - " + g.description })
                .ToListAsync();

            ViewBag.VatGroupList = new SelectList(groups, "code", "Display", selectedCode);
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
    }
}