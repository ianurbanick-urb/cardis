using CARDIS.Authorization;
using CARDIS.Data;
using CARDIS.Models;
using CARDIS.Services;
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

        public SalesShipmentsController(CardisDbContext context)
        {
            _context = context;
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
    }
}
