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
        private readonly IDeletionGuard _deletionGuard;

        public VendorsController(
            CardisDbContext context, NumberSeriesService numberSeriesService,
            ICurrentUserService currentUser, IDeletionGuard deletionGuard)
        {
            _context = context;
            _numberSeriesService = numberSeriesService;
            _currentUser = currentUser;
            _deletionGuard = deletionGuard;
        }

        public async Task<IActionResult> Index()
        {
            var vendors = await _context.Vendors
                .OrderBy(v => v.No_)
                .ToListAsync();

            return View(vendors);
        }

        /// <summary>
        /// A blank card - see the customer's. Nothing is written and no number is drawn
        /// until the first save, so opening this from a purchase document and changing
        /// your mind costs nothing.
        /// </summary>
        [HasPermission(Permissions.VendorsEdit)]
        public IActionResult New(
            string? returnUrl = null, string? returnField = null,
            string? name = null, string? registrationNo = null)
        {
            var vm = new VendorCardViewModel
            {
                IsNew = true,
                Name = name?.Trim(),
                RegistrationNo = registrationNo?.Trim(),
                ReturnUrl = this.Safe(returnUrl),
                ReturnField = returnField
            };

            this.ForgetReturnInput();

            return View("Card", vm);
        }

        public async Task<IActionResult> Card(string id, string? returnUrl = null, string? returnField = null)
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
                VendorPostingGroup = vendor.VendorPostingGroup,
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

            // Why Smazat cannot be pressed, from the same guard that would refuse the post.
            ViewBag.DeleteRefusal = (await _deletionGuard.CheckRecordAsync(
                DeletionEntities.Vendor, vendor.No_)).Message;

            vm.ReturnUrl = this.Safe(returnUrl);
            vm.ReturnField = returnField;

            this.ForgetReturnInput();

            return View(vm);
        }

        /// <summary>
        /// Takes the vendor card out, with the address that belongs to it alone. A vendor
        /// anybody ever ordered from, received from or carries on an item stays: the refusal
        /// names where and offers the Blocked flag instead.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.VendorsDelete)]
        public async Task<IActionResult> Delete(string id)
        {
            var outcome = await _deletionGuard.DeleteRecordAsync(DeletionEntities.Vendor, id);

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
        [HasPermission(Permissions.VendorsEdit)]
        public async Task<IActionResult> Card(VendorCardViewModel vm)
        {
            var isNew = string.IsNullOrEmpty(vm.OriginalNo);

            if (isNew && !string.IsNullOrWhiteSpace(vm.No_)
                && await _context.Vendors.AnyAsync(v => v.No_ == vm.No_))
            {
                ModelState.AddModelError(nameof(vm.No_), "Dodavatel s tímto číslem již existuje.");
            }

            await ValidateLookupFieldsAsync(vm);

            if (!ModelState.IsValid)
            {
                vm.IsNew = isNew;
                vm.ReturnUrl = this.Safe(vm.ReturnUrl);
                this.ForgetReturnInput();

                return View(vm);
            }

            Vendor vendor;

            if (isNew)
            {
                // The number comes from the series now, at the first save. A number typed
                // by hand still stands: that is how a vendor is made where the branch has
                // no series set up, and this is not the place to take that away.
                var number = vm.No_;

                if (string.IsNullOrWhiteSpace(number))
                {
                    var (fromSeries, numberError) = await _numberSeriesService.GetNextNoAsync(
                        NoSeriesRegisters.Vendor, _currentUser.BranchCode,
                        _currentUser.GetDefaultLocationCode());

                    if (string.IsNullOrWhiteSpace(fromSeries))
                    {
                        ModelState.AddModelError(nameof(vm.No_),
                            numberError ?? "Dodavateli se nepodařilo přidělit číslo, vyplňte je ručně.");

                        vm.IsNew = true;
                        vm.ReturnUrl = this.Safe(vm.ReturnUrl);
                        this.ForgetReturnInput();

                        return View(vm);
                    }

                    number = fromSeries;
                }

                vendor = new Vendor
                {
                    No_ = number,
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
            vendor.VendorPostingGroup = vm.VendorPostingGroup;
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

            // Made for a purchase document that was waiting for it: back there with the
            // number, which the field picks up as if it had been chosen from the window.
            var back = this.BuildTarget(vm.ReturnUrl, vm.ReturnField, vendor.No_);

            if (back != null)
            {
                return Redirect(back);
            }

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
            vm.PaymentTermsCode = await this.ResolveOrInvalidAsync(vm.PaymentTermsCode, nameof(vm.PaymentTermsCode), "PaymentTerm");

            vm.PaymentMethodCode = await this.ResolveOrInvalidAsync(vm.PaymentMethodCode, nameof(vm.PaymentMethodCode), "PaymentMethod");

            vm.LanguageCode = await this.ResolveOrInvalidAsync(vm.LanguageCode, nameof(vm.LanguageCode), "Language");

            vm.VATGroupCode = await this.ResolveOrInvalidAsync(vm.VATGroupCode, nameof(vm.VATGroupCode), "VatGroup");

            vm.GeneralGroupCode = await this.ResolveOrInvalidAsync(vm.GeneralGroupCode, nameof(vm.GeneralGroupCode), "GeneralGroup");

            vm.VendorPostingGroup = await this.ResolveOrInvalidAsync(vm.VendorPostingGroup, nameof(vm.VendorPostingGroup), "VendorPostingGroup");

            vm.CountryCode = await this.ResolveOrInvalidAsync(vm.CountryCode, nameof(vm.CountryCode), "Country");
        }

    }
}
