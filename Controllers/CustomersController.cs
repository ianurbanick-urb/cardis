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
        private readonly IDeletionGuard _deletionGuard;

        public CustomersController(
            
            CardisDbContext context,
            NumberSeriesService numberSeriesService,
            ICurrentUserService currentUser,
            IDeletionGuard deletionGuard)
        {
            _context = context;
            _numberSeriesService = numberSeriesService;
            _currentUser = currentUser;
            _deletionGuard = deletionGuard;
        }

        public async Task<IActionResult> Index()
        {
            var customers = await _context.Customers
                .OrderBy(c => c.CustomerNo)
                .ToListAsync();

            return View(customers);
        }
        /// <summary>
        /// A blank card. Nothing is written and no number is drawn: the series hands one
        /// out when the card is first saved, so a form opened and abandoned - which is what
        /// happens every time somebody opens this from a lookup and changes their mind -
        /// leaves no gap in the numbering.
        ///
        /// <paramref name="name"/> and <paramref name="registrationNo"/> are what the user
        /// had typed into the lookup before giving up on finding it, put where it belongs:
        /// digits read as an IČO, anything else as a name.
        /// </summary>
        [HasPermission(Permissions.CustomersEdit)]
        public IActionResult New(
            string? returnUrl = null, string? returnField = null,
            string? name = null, string? registrationNo = null)
        {
            var vm = new CustomerCardViewModel
            {
                IsNew = true,
                Name = name?.Trim() ?? "",
                RegistrationNo = registrationNo?.Trim(),
                ReturnUrl = this.Safe(returnUrl),
                ReturnField = returnField
            };

            this.ForgetReturnInput();

            return View("Card", vm);
        }

        public async Task<IActionResult> Card(Guid id, string? returnUrl = null, string? returnField = null)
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
                ItemSalesPriceGroup = customer.ItemSalesPriceGroup,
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
                InvoicingEmail = customer.Address?.InvoicingEmail,
                Blocked = customer.Blocked != 0
            };

            // Why Smazat cannot be pressed, from the same guard that would refuse the post.
            ViewBag.DeleteRefusal = (await _deletionGuard.CheckRecordAsync(
                DeletionEntities.Customer, customer.CustomerNo)).Message;

            vm.ReturnUrl = this.Safe(returnUrl);
            vm.ReturnField = returnField;

            this.ForgetReturnInput();

            return View(vm);
        }

        /// <summary>
        /// Takes the customer card out, with the address that belongs to it alone. A customer
        /// anybody ever sold to, serviced or shipped to stays: the refusal names where and
        /// offers the Blocked flag instead.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.CustomersDelete)]
        public async Task<IActionResult> Delete(string customerNo)
        {
            var outcome = await _deletionGuard.DeleteRecordAsync(
                DeletionEntities.Customer, customerNo);

            if (!outcome.Success)
            {
                var customer = await _context.Customers.AsNoTracking()
                    .FirstOrDefaultAsync(c => c.CustomerNo == customerNo);

                TempData["PostError"] = outcome.Message;

                // The card is addressed by the customer's id, so one that is gone - deleted
                // by somebody else first - has nowhere to go back to but the list.
                return customer == null || outcome.TargetMissing
                    ? RedirectToAction(nameof(Index))
                    : RedirectToAction(nameof(Card), new { id = customer.CustomerID });
            }

            TempData["PostSuccess"] = outcome.Message;

            return RedirectToAction(nameof(Index));
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.CustomersEdit)]
        public async Task<IActionResult> Card(CustomerCardViewModel vm)
        {
            // A card that was opened blank has no record behind it yet; the first save is
            // what makes one, number and all. Everything after this point then runs the
            // same whether the customer is a minute old or ten years.
            var customer = vm.CustomerID == Guid.Empty
                ? null
                : await _context.Customers
                    .Include(c => c.Address)
                    .FirstOrDefaultAsync(c => c.CustomerID == vm.CustomerID);

            var isNew = customer == null;

            if (isNew && !vm.IsNew)
            {
                // An existing customer that is no longer there - deleted in another tab.
                return NotFound();
            }

            await ValidateLookupFieldsAsync(vm);

            if (!ModelState.IsValid)
            {
                vm.IsNew = isNew;
                vm.ReturnUrl = this.Safe(vm.ReturnUrl);
                this.ForgetReturnInput();

                return View(vm);
            }

            if (isNew)
            {
                var (customerNo, numberError) = await _numberSeriesService.GetNextNoAsync(
                    NoSeriesRegisters.Customer, _currentUser.BranchCode,
                    _currentUser.GetDefaultLocationCode());

                if (string.IsNullOrWhiteSpace(customerNo))
                {
                    ModelState.AddModelError(string.Empty,
                        numberError ?? "Zákazníkovi se nepodařilo přidělit číslo.");

                    vm.IsNew = true;
                    vm.ReturnUrl = this.Safe(vm.ReturnUrl);
                    this.ForgetReturnInput();

                    return View(vm);
                }

                var tenantId = Guid.NewGuid();

                var address = new Address { TenantID = tenantId };

                _context.Addresses.Add(address);

                customer = new Customer
                {
                    CustomerID = Guid.NewGuid(),
                    TenantID = tenantId,
                    CustomerNo = customerNo,
                    Name = vm.Name,
                    Address = address
                };

                _context.Customers.Add(customer);

                _context.AddressLinks.Add(new AddressLink
                {
                    Address = address,
                    LinkTypeCode = "CUSTOMER",
                    EntityID = customer.CustomerID
                });
            }

            customer!.Name = vm.Name;
            customer.Name2 = vm.Name2;
            customer.RegisteredName = vm.RegisteredName;
            customer.RegistrationNo = vm.RegistrationNo;
            customer.VATRegistrationNo = vm.VATRegistrationNo;
            customer.CustomerTypeCode = vm.CustomerTypeCode;
            customer.TitleCode = vm.TitleCode;

            customer.CustomerPostingGroup = vm.CustomerPostingGroup;
            customer.CustomerPriceGroup = vm.CustomerPriceGroup;
            customer.ItemSalesPriceGroup = vm.ItemSalesPriceGroup;
            customer.GeneralGroupCode = vm.GeneralGroupCode;
            customer.VATGroupCode = vm.VATGroupCode;
            customer.PaymentTermsCode = vm.PaymentTermsCode;
            customer.PaymentMethodCode = vm.PaymentMethodCode;
            customer.CurrencyCode = vm.CurrencyCode;
            customer.SalespersonCode = vm.SalespersonCode;
            customer.LanguageCode = vm.LanguageCode;
            customer.Blocked = vm.Blocked ? 1 : 0;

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

            // Made for a document that was waiting for it: straight back there, with the
            // number, so the field fills itself in the way picking a row would have.
            var back = this.BuildTarget(vm.ReturnUrl, vm.ReturnField, customer.CustomerNo);

            if (back != null)
            {
                return Redirect(back);
            }

            return RedirectToAction("Card", new { id = customer.CustomerID });
        }

        // Each of these fields is a type-ahead over a lookup table (číselník), so the posted
        // value is checked and normalised to the code as that table spells it; an unknown one
        // lands in ModelState and the card comes back with the error next to the field.
        // Post Code is deliberately left out: EnsurePostCodeExistsAsync creates a missing
        // one from what was typed, which is why that field was already a type-ahead.
        private async Task ValidateLookupFieldsAsync(CustomerCardViewModel vm)
        {
            vm.CustomerTypeCode = await this.ResolveOrInvalidAsync(vm.CustomerTypeCode, nameof(vm.CustomerTypeCode), "CustomerType");

            vm.TitleCode = await this.ResolveOrInvalidAsync(vm.TitleCode, nameof(vm.TitleCode), "Title");

            vm.LanguageCode = await this.ResolveOrInvalidAsync(vm.LanguageCode, nameof(vm.LanguageCode), "Language");

            vm.CountryCode = await this.ResolveOrInvalidAsync(vm.CountryCode, nameof(vm.CountryCode), "Country");

            vm.CustomerPostingGroup = await this.ResolveOrInvalidAsync(vm.CustomerPostingGroup, nameof(vm.CustomerPostingGroup), "CustomerPostingGroup");

            vm.SalespersonCode = await this.ResolveOrInvalidAsync(vm.SalespersonCode, nameof(vm.SalespersonCode), "Salesperson");

            vm.PaymentTermsCode = await this.ResolveOrInvalidAsync(vm.PaymentTermsCode, nameof(vm.PaymentTermsCode), "PaymentTerm");

            vm.PaymentMethodCode = await this.ResolveOrInvalidAsync(vm.PaymentMethodCode, nameof(vm.PaymentMethodCode), "PaymentMethod");

            vm.GeneralGroupCode = await this.ResolveOrInvalidAsync(vm.GeneralGroupCode, nameof(vm.GeneralGroupCode), "GeneralGroup");

            vm.VATGroupCode = await this.ResolveOrInvalidAsync(vm.VATGroupCode, nameof(vm.VATGroupCode), "VatGroup");

            vm.ItemSalesPriceGroup = await this.ResolveOrInvalidAsync(
                vm.ItemSalesPriceGroup, nameof(vm.ItemSalesPriceGroup), "ItemSalesPriceGroup");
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

    }
}
