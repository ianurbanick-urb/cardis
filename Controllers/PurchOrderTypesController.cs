using CARDIS.Authorization;
using CARDIS.Data;
using CARDIS.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Controllers
{
    /// <summary>
    /// Setup → Cenotvorba: why an order was placed. A short code table, edited as one grid.
    /// </summary>
    [HasPermission(Permissions.SetupPricingView)]
    public class PurchOrderTypesController : Controller
    {
        private readonly CardisDbContext _context;

        public PurchOrderTypesController(CardisDbContext context)
        {
            _context = context;
        }

        public async Task<IActionResult> Index()
        {
            var types = await _context.PurchOrderTypes.OrderBy(t => t.Code).ToListAsync();

            return View(types);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.SetupPricingEdit)]
        public async Task<IActionResult> Create(string code, string? description)
        {
            if (!string.IsNullOrWhiteSpace(code)
                && !await _context.PurchOrderTypes.AnyAsync(t => t.Code == code))
            {
                _context.PurchOrderTypes.Add(new PurchOrderType
                {
                    Code = code.Trim(),
                    Description = description
                });

                await _context.SaveChangesAsync();
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.SetupPricingEdit)]
        public async Task<IActionResult> Update(string code, string? description)
        {
            var type = await _context.PurchOrderTypes.FirstOrDefaultAsync(t => t.Code == code);

            if (type != null)
            {
                type.Description = description;

                await _context.SaveChangesAsync();
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.SetupPricingEdit)]
        public async Task<IActionResult> Delete(string code)
        {
            var type = await _context.PurchOrderTypes.FirstOrDefaultAsync(t => t.Code == code);

            if (type == null)
            {
                return RedirectToAction(nameof(Index));
            }

            // No foreign keys by project convention: a type still named anywhere is refused
            // here rather than by the database. Every place that stamps the code belongs in
            // this list - it started as the price rules alone, and the documents and the
            // requirement worksheet grew their own Purch_Order_Type afterwards.
            var onRules = await _context.ItemSalesPriceCalcs.AnyAsync(r => r.Purch_Order_Type == code);

            var onDocuments =
                await _context.PurchaseHeaders.AnyAsync(h => h.Purch_Order_Type == code)
                || await _context.PurchaseLines.AnyAsync(l => l.Purch_Order_Type == code)
                || await _context.SalesInvoiceHeaders.AnyAsync(h => h.Purch_Order_Type == code)
                || await _context.PostedPurchaseInvoiceHeaders.AnyAsync(h => h.Purch_Order_Type == code)
                || await _context.PostedSalesInvoiceHeaders.AnyAsync(h => h.Purch_Order_Type == code);

            var onWorksheets =
                await _context.RequirementWorksheets.AnyAsync(w => w.Default_Order_Type == code)
                || await _context.RequirementWorksheetLines.AnyAsync(l => l.Purch_Order_Type == code);

            if (onRules || onDocuments || onWorksheets)
            {
                TempData["Error"] = $"Typ {code} nelze smazat, je použitý "
                    + (onDocuments ? "na dokladech" : onWorksheets ? "v sešitu požadavků" : "v cenových pravidlech")
                    + ".";
            }
            else
            {
                _context.PurchOrderTypes.Remove(type);

                await _context.SaveChangesAsync();
            }

            return RedirectToAction(nameof(Index));
        }
    }
}
