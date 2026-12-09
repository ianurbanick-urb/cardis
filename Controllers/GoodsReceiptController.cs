using CARDIS.Services;
using CARDIS.Models;
using CARDIS.Authorization;
using CARDIS.Data;
using CARDIS.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Controllers
{
    /// <summary>
    /// "Příjem zboží" - the open purchase orders waiting for goods, each linking to the
    /// receipt form on the order itself.
    /// </summary>
    [HasPermission(Permissions.PurchaseReceiptView)]
    public class GoodsReceiptController : Controller
    {
        private readonly CardisDbContext _context;
        private readonly ICurrentUserService _currentUser;

        public GoodsReceiptController(
            CardisDbContext context,
            ICurrentUserService currentUser)
        {
            _context = context;
            _currentUser = currentUser;
        }

        public async Task<IActionResult> Index()
        {
            // Aggregated per order in SQL: outstanding lines, outstanding quantity and the
            // earliest expected date.
            var rows = await (
                from line in _context.PurchaseLines
                join item in _context.Items on line.No_ equals item.Code
                join header in _context.PurchaseHeaders
                    on new { Type = line.Document_Type, No = line.Document_No }
                    equals new { Type = header.Document_Type, No = header.No_ }
                where line.Document_Type == "Order"
                      && line.Type == "Item"
                      && item.Item_Type == "Inventory"
                      && (line.Quantity ?? 0m) - (line.Quantity_Received ?? 0m) > 0m
                      // Receiving happens at a location, so the queue only lists the ones
                      // this user may receive into.
                      && _currentUser.GetLocationCodes().Contains(header.Location_Code)
                group new { line, header } by new
                {
                    line.Document_No,
                    header.Buy_from_Vendor_No,
                    header.Buy_from_Vendor_Name,
                    header.Status,
                    header.Location_Code
                } into g
                orderby g.Min(x => x.line.Expected_Receipt_Date), g.Key.Document_No
                select new GoodsReceiptRowViewModel
                {
                    Order_No = g.Key.Document_No,
                    Buy_from_Vendor_No = g.Key.Buy_from_Vendor_No,
                    Buy_from_Vendor_Name = g.Key.Buy_from_Vendor_Name,
                    Status = g.Key.Status,
                    Location_Code = g.Key.Location_Code,
                    Line_Count = g.Count(),
                    Outstanding_Quantity = g.Sum(x => (x.line.Quantity ?? 0m) - (x.line.Quantity_Received ?? 0m)),
                    Expected_Receipt_Date = g.Min(x => x.line.Expected_Receipt_Date)
                })
                .ToListAsync();

            return View(rows);
        }
    }
}
