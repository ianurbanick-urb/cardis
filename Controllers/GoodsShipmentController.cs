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
    /// "Výdej zboží" - the open sales orders waiting for goods to go out, each linking to the
    /// shipment dialog on the order itself. The mirror image of
    /// <see cref="GoodsReceiptController"/>.
    /// </summary>
    [HasPermission(Permissions.SalesShipmentPost)]
    public class GoodsShipmentController : Controller
    {
        private readonly CardisDbContext _context;
        private readonly ICurrentUserService _currentUser;

        public GoodsShipmentController(CardisDbContext context, ICurrentUserService currentUser)
        {
            _context = context;
            _currentUser = currentUser;
        }

        public async Task<IActionResult> Index()
        {
            // Aggregated per order in SQL: outstanding lines, outstanding quantity and the
            // earliest promise.
            var rows = await (
                from line in _context.SalesInvoiceLines
                join item in _context.Items on line.No_ equals item.Code
                join header in _context.SalesInvoiceHeaders
                    on new { Type = line.Document_Type, No = line.Document_No }
                    equals new { Type = header.Document_Type, No = header.Document_No }
                where line.Document_Type == "Order"
                      && line.Type == "Item"
                      && item.Item_Type == "Inventory"
                      && header.Status != "Converted"
                      && (line.Quantity ?? 0m) - (line.Quantity_Shipped ?? 0m) > 0m
                      // Shipping happens at a location, so the queue only lists what this
                      // user may ship.
                      && _currentUser.GetLocationCodes().Contains(line.Location_Code ?? header.Location_Code)
                group new { line, header } by new
                {
                    line.Document_No,
                    header.Customer_No,
                    header.Sell_to_Customer_Name,
                    header.Status,
                    header.Location_Code,
                    header.Promised_Delivery_Date
                } into g
                orderby g.Key.Promised_Delivery_Date, g.Key.Document_No
                select new GoodsShipmentRowViewModel
                {
                    Order_No = g.Key.Document_No,
                    Customer_No = g.Key.Customer_No,
                    Sell_to_Customer_Name = g.Key.Sell_to_Customer_Name,
                    Status = g.Key.Status,
                    Location_Code = g.Key.Location_Code,
                    Line_Count = g.Count(),
                    Outstanding_Quantity = g.Sum(x => (x.line.Quantity ?? 0m) - (x.line.Quantity_Shipped ?? 0m)),
                    Promised_Delivery_Date = g.Key.Promised_Delivery_Date
                })
                .ToListAsync();

            return View(rows);
        }
    }
}
