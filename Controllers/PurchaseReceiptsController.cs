using CARDIS.Services;
using CARDIS.Authorization;
using CARDIS.Data;
using CARDIS.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Controllers
{
    /// <summary>
    /// The posted goods-receipt archive. Read-only by design: a receipt records what physically
    /// arrived and the stock it created, so it is never edited. Reversing one is not
    /// implemented yet.
    /// </summary>
    [HasPermission(Permissions.PurchaseReceiptView)]
    public class PurchaseReceiptsController : Controller
    {
        private readonly CardisDbContext _context;
        private readonly ICurrentUserService _currentUser;

        public PurchaseReceiptsController(
            CardisDbContext context,
            ICurrentUserService currentUser)
        {
            _context = context;
            _currentUser = currentUser;
        }

        public async Task<IActionResult> Index(string? vendorNo = null)
        {
            var query = _context.PurchaseReceiptHeaders.AsQueryable();

            if (!string.IsNullOrWhiteSpace(vendorNo))
            {
                query = query.Where(r => r.Buy_from_Vendor_No == vendorNo);
            }

            var headers = await query
                .OrderByDescending(r => r.Posted_At)
                .ToListAsync();

            // What is still waiting to be invoiced, per receipt - the number a parts seller
            // actually wants to see next to "goods arrived".
            var openQuantities = await _context.PurchaseReceiptLines
                .GroupBy(l => l.Receipt_No)
                .Select(g => new
                {
                    Receipt_No = g.Key,
                    Open = g.Sum(l => (l.Quantity ?? 0m) - l.Quantity_Invoiced)
                })
                .ToDictionaryAsync(x => x.Receipt_No, x => x.Open);

            ViewBag.OpenQuantities = openQuantities;
            ViewBag.VendorFilter = vendorNo;

            return View(headers);
        }

        public async Task<IActionResult> Card(string no)
        {
            var header = await _context.PurchaseReceiptHeaders
                .FirstOrDefaultAsync(r => r.Receipt_No == no);

            if (header == null)
            {
                return NotFound();
            }

            ViewBag.Lines = await _context.PurchaseReceiptLines
                .Where(l => l.Receipt_No == no)
                .OrderBy(l => l.Line_No)
                .ToListAsync();

            ViewBag.LedgerEntries = await _context.ItemLedgerEntries
                .Where(e => e.Receipt_No == no)
                .OrderBy(e => e.Entry_No)
                .ToListAsync();

            return View(header);
        }
    }
}
