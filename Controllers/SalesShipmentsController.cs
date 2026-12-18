using CARDIS.Authorization;
using CARDIS.Data;
using CARDIS.Models;
using CARDIS.Services;
using CARDIS.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Controllers
{
    /// <summary>
    /// The posted goods-shipment archive. Read-only by design: a shipment records what
    /// physically left and the stock it consumed, so it is never edited. Reversing one is not
    /// implemented yet.
    /// </summary>
    [HasPermission(Permissions.SalesShipmentPost)]
    public class SalesShipmentsController : Controller
    {
        private readonly CardisDbContext _context;
        private readonly ICompanyInfoService _companyInfo;

        public SalesShipmentsController(CardisDbContext context, ICompanyInfoService companyInfo)
        {
            _context = context;
            _companyInfo = companyInfo;
        }

        public async Task<IActionResult> Index(string? customerNo = null)
        {
            var query = _context.SalesShipmentHeaders.AsQueryable();

            if (!string.IsNullOrWhiteSpace(customerNo))
            {
                query = query.Where(s => s.Sell_to_Customer_No == customerNo);
            }

            var headers = await query
                .OrderByDescending(s => s.Posted_At)
                .ToListAsync();

            // What is still waiting to be invoiced, per shipment - the number a parts seller
            // actually wants to see next to "goods left".
            var openQuantities = await _context.SalesShipmentLines
                .GroupBy(l => l.Shipment_No)
                .Select(g => new
                {
                    Shipment_No = g.Key,
                    Open = g.Sum(l => (l.Quantity ?? 0m) - l.Quantity_Invoiced)
                })
                .ToDictionaryAsync(x => x.Shipment_No, x => x.Open);

            ViewBag.OpenQuantities = openQuantities;
            ViewBag.CustomerFilter = customerNo;

            return View(headers);
        }

        public async Task<IActionResult> Card(string no)
        {
            var header = await _context.SalesShipmentHeaders
                .FirstOrDefaultAsync(s => s.Shipment_No == no);

            if (header == null)
            {
                return NotFound();
            }

            ViewBag.Lines = await _context.SalesShipmentLines
                .Where(l => l.Shipment_No == no)
                .OrderBy(l => l.Line_No)
                .ToListAsync();

            ViewBag.LedgerEntries = await _context.ItemLedgerEntries
                .Where(e => e.Document_No == no && e.Entry_Type == "Sale")
                .OrderBy(e => e.Entry_No)
                .ToListAsync();

            return View(header);
        }

        /// <summary>
        /// The printable page for a posted shipment: its own document, no application chrome,
        /// built so a PDF renderer could later take the same HTML and the same CSS and get the
        /// same page. Always the posted record - there is no draft shipment to print instead.
        /// </summary>
        public async Task<IActionResult> Print(string no)
        {
            var header = await _context.SalesShipmentHeaders
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.Shipment_No == no);

            if (header == null)
            {
                return NotFound($"Výdejka '{no}' nebyla nalezena.");
            }

            var lines = await _context.SalesShipmentLines
                .AsNoTracking()
                .Where(l => l.Shipment_No == no)
                .OrderBy(l => l.Line_No)
                .Select(l => new ShipmentPrintLine
                {
                    LineNo = l.Line_No,
                    ItemNo = l.No_,
                    Description = l.Description,
                    UnitOfMeasure = l.Unit_of_Measure,
                    Quantity = l.Quantity
                })
                .ToListAsync();

            var vm = new ShipmentPrintViewModel
            {
                ShipmentNo = header.Shipment_No,
                PostingDate = header.Posting_Date,
                OrderNo = header.Order_No,
                IssuedBy = header.Posted_By,
                IssuedAt = header.Posted_At,
                Lines = lines,
                Company = await _companyInfo.GetForPrintAsync()
            };

            // Branch and location still show in the facts column on the right - they say
            // which of the dealer's own locations the goods left from, which Company_Information
            // (one row for the whole company) has no way to carry.
            if (!string.IsNullOrWhiteSpace(header.Branch_ID))
            {
                vm.BranchDisplay = await _context.Branches
                    .AsNoTracking()
                    .Where(b => b.Code == header.Branch_ID)
                    .Select(b => b.Description ?? b.Code)
                    .FirstOrDefaultAsync() ?? header.Branch_ID;
            }

            if (!string.IsNullOrWhiteSpace(header.Location_Code))
            {
                vm.LocationDisplay = await _context.Locations
                    .AsNoTracking()
                    .Where(l => l.Code == header.Location_Code)
                    .Select(l => l.Description)
                    .FirstOrDefaultAsync() ?? header.Location_Code;
            }

            if (!string.IsNullOrWhiteSpace(header.Sell_to_Customer_No))
            {
                var customer = await _context.Customers
                    .AsNoTracking()
                    .Where(c => c.CustomerNo == header.Sell_to_Customer_No)
                    .Select(c => new
                    {
                        c.Name,
                        c.RegistrationNo,
                        c.VATRegistrationNo,
                        c.Address
                    })
                    .FirstOrDefaultAsync();

                vm.CustomerName = customer?.Name;
                vm.CustomerRegistrationNo = customer?.RegistrationNo;
                vm.CustomerVatRegistrationNo = customer?.VATRegistrationNo;
                vm.CustomerAddressLines = AddressLines(customer?.Address);
            }

            // The delivery address and the note are the order's, not the customer's current
            // card - a document prints what was true when the goods went out, same reasoning
            // as the Bill-to snapshot on the invoice.
            if (!string.IsNullOrWhiteSpace(header.Order_No))
            {
                var order = await _context.SalesInvoiceHeaders
                    .AsNoTracking()
                    .Where(h => h.Document_Type == "Order" && h.Document_No == header.Order_No)
                    .Select(h => h.Sell_to_Address_ID)
                    .FirstOrDefaultAsync();

                if (order is { } addressId)
                {
                    var deliveryAddress = await _context.Addresses
                        .AsNoTracking()
                        .FirstOrDefaultAsync(a => a.ID == addressId);

                    vm.DeliveryAddressLines = AddressLines(deliveryAddress);
                }

                var noteLines = await _context.SalesInvoiceLines
                    .AsNoTracking()
                    .Where(l => l.Document_Type == "Order" && l.Document_No == header.Order_No
                                && l.Type == DocumentLineTypes.Comment
                                && l.Description != null && l.Description != "")
                    .OrderBy(l => l.Line_No)
                    .Select(l => l.Description)
                    .ToListAsync();

                if (noteLines.Count > 0)
                {
                    vm.Note = string.Join("\n", noteLines);
                }
            }

            return View(vm);
        }

        /// <summary>The lines an address prints as, skipping whichever of them are blank.</summary>
        private static IReadOnlyList<string> AddressLines(Address? address)
        {
            if (address == null)
            {
                return Array.Empty<string>();
            }

            var cityLine = string.Join(" ", new[] { address.PostCodeCode, address.City }
                .Where(part => !string.IsNullOrWhiteSpace(part)));

            return new[] { address.AddressLine1, address.AddressLine2, cityLine, address.CountryCode }
                .Where(line => !string.IsNullOrWhiteSpace(line))
                .Select(line => line!)
                .ToList();
        }
    }
}
