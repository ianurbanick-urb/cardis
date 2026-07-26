using CARDIS.Data;
using Microsoft.AspNetCore.Mvc;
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

                CustomerPostingGroup = customer.CustomerPostingGroup,
                CustomerPriceGroup = customer.CustomerPriceGroup,
                PaymentTermsCode = customer.PaymentTermsCode,
                CurrencyCode = customer.CurrencyCode,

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

            customer.CustomerPostingGroup = vm.CustomerPostingGroup;
            customer.CustomerPriceGroup = vm.CustomerPriceGroup;
            customer.PaymentTermsCode = vm.PaymentTermsCode;
            customer.CurrencyCode = vm.CurrencyCode;

            if (customer.Address != null)
            {
                customer.Address.address_line_1 = vm.address_line_1;
                customer.Address.address_line_2 = vm.address_line_2;
                customer.Address.post_code = vm.post_code;
                customer.Address.city = vm.city;
                customer.Address.country_code = vm.country_code;

                customer.Address.phone_no = vm.phone_no;
                customer.Address.mobile_phone_no = vm.mobile_phone_no;
                customer.Address.email = vm.email;
                customer.Address.invoicing_email = vm.invoicing_email;
            }

            await _context.SaveChangesAsync();

            return RedirectToAction("Card", new { id = customer.CustomerID });
        }

    }
}