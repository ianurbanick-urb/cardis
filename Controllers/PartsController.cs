using CARDIS.Services;
using CARDIS.Authorization;
using CARDIS.Data;
using CARDIS.Models;
using CARDIS.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Controllers
{
    /// <summary>
    /// "Hledat díl" - the parts seller's lookup: stock per location, what is on order and when
    /// the next delivery is expected. Also where the top bar's global search lands, so a
    /// document number typed there is answered with links to that document.
    /// </summary>
    [HasPermission(Permissions.InventoryView)]
    public class PartsController : Controller
    {
        private readonly CardisDbContext _context;
        private readonly ICurrentUserService _currentUser;

        public PartsController(
            CardisDbContext context,
            ICurrentUserService currentUser)
        {
            _context = context;
            _currentUser = currentUser;
        }

        public async Task<IActionResult> Search(string? q)
        {
            var vm = new PartSearchViewModel { Query = q };

            if (string.IsNullOrWhiteSpace(q))
            {
                return View(vm);
            }

            var term = q.Trim();
            var pattern = $"%{term}%";

            var items = await _context.Items
                .Where(item => EF.Functions.Like(item.Code, pattern)
                               || (item.Description != null && EF.Functions.Like(item.Description, pattern)))
                .OrderBy(item => item.Code)
                .Select(item => new
                {
                    item.Code,
                    item.Description,
                    item.Product_Group,
                    item.Base_Unit_of_Measure,
                    item.Item_Type,
                    item.Blocked
                })
                .Take(50)
                .ToListAsync();

            var codes = items.Select(item => item.Code).ToList();

            // Stock per location and what is still on order - both aggregated in SQL, one
            // round trip each for the whole result set rather than per row.
            // Stock is shown for every location of the user's branch - knowing a part sits
            // in the other warehouse is the point of the search - but only the user's own
            // locations are marked as ones they can act in.
            var branchLocations = await _context.Locations
                .Join(_context.Branches, l => l.BranchID, b => b.BranchID, (l, b) => new { l.Code, BranchCode = b.Code })
                .Where(x => x.BranchCode == _currentUser.BranchCode)
                .Select(x => x.Code)
                .ToListAsync();

            var stock = await _context.ItemLedgerEntries
                .Where(entry => codes.Contains(entry.Item_No)
                                && branchLocations.Contains(entry.Location_Code))
                .GroupBy(entry => new { entry.Item_No, entry.Location_Code })
                .Select(g => new { g.Key.Item_No, g.Key.Location_Code, Quantity = g.Sum(e => e.Quantity) })
                .ToListAsync();

            var onOrder = await _context.PurchaseLines
                .Where(line => line.Document_Type == "Order"
                               && line.Type == "Item"
                               && line.No_ != null
                               && codes.Contains(line.No_)
                               && (line.Quantity ?? 0m) - (line.Quantity_Received ?? 0m) > 0m)
                .GroupBy(line => line.No_!)
                .Select(g => new
                {
                    ItemNo = g.Key,
                    Quantity = g.Sum(line => (line.Quantity ?? 0m) - (line.Quantity_Received ?? 0m)),
                    NextDate = g.Min(line => line.Expected_Receipt_Date)
                })
                .ToListAsync();

            vm.Results = items
                .Select(item => new PartSearchRowViewModel
                {
                    Code = item.Code,
                    Description = item.Description,
                    Product_Group = item.Product_Group,
                    Unit_of_Measure = item.Base_Unit_of_Measure,
                    Item_Type = item.Item_Type,
                    Blocked = item.Blocked == true,
                    Stock = stock
                        .Where(s => s.Item_No == item.Code)
                        .OrderBy(s => s.Location_Code)
                        .Select(s => new PartStockViewModel
                        {
                            Location_Code = s.Location_Code,
                            Quantity = s.Quantity,
                            IsUserLocation = _currentUser.IsLocationAllowed(s.Location_Code)
                        })
                        .ToList(),
                    OnOrderQuantity = onOrder.FirstOrDefault(o => o.ItemNo == item.Code)?.Quantity ?? 0m,
                    NextExpectedDate = onOrder.FirstOrDefault(o => o.ItemNo == item.Code)?.NextDate
                })
                .ToList();

            vm.Documents = await FindDocumentsAsync(term);

            return View(vm);
        }

        /// <summary>
        /// The global search accepts a document number too, so an exact or partial match on any
        /// document family is offered alongside the parts.
        /// </summary>
        private async Task<List<PartSearchDocumentViewModel>> FindDocumentsAsync(string term)
        {
            var pattern = $"%{term}%";
            var documents = new List<PartSearchDocumentViewModel>();

            documents.AddRange(await _context.PurchaseHeaders
                .Where(header => EF.Functions.Like(header.No_, pattern))
                .OrderBy(header => header.No_)
                .Take(10)
                .Select(header => new PartSearchDocumentViewModel
                {
                    Kind = "Nákupní doklad",
                    DocumentType = header.Document_Type,
                    No = header.No_,
                    Description = header.Buy_from_Vendor_No + " " + (header.Buy_from_Vendor_Name ?? ""),
                    Url = "/PurchaseHeaders/Card?documentType=" + header.Document_Type + "&no=" + header.No_
                })
                .ToListAsync());

            documents.AddRange(await _context.SalesInvoiceHeaders
                .Where(header => EF.Functions.Like(header.Document_No, pattern))
                .OrderBy(header => header.Document_No)
                .Take(10)
                .Select(header => new PartSearchDocumentViewModel
                {
                    Kind = "Prodejní doklad",
                    DocumentType = header.Document_Type,
                    No = header.Document_No,
                    Description = header.Customer_No + " " + (header.Sell_to_Customer_Name ?? ""),
                    Url = "/SalesInvoiceHeaders/Card?documentType=" + header.Document_Type + "&no=" + header.Document_No
                })
                .ToListAsync());

            documents.AddRange(await _context.ServiceHeaders
                .Where(header => EF.Functions.Like(header.Document_No, pattern))
                .OrderBy(header => header.Document_No)
                .Take(10)
                .Select(header => new PartSearchDocumentViewModel
                {
                    Kind = "Servisní doklad",
                    DocumentType = header.Document_Type,
                    No = header.Document_No,
                    Description = header.Customer_No + " " + (header.VIN ?? ""),
                    Url = "/ServiceHeaders/Card?documentType=" + header.Document_Type + "&no=" + header.Document_No
                })
                .ToListAsync());

            documents.AddRange(await _context.PurchaseReceiptHeaders
                .Where(header => EF.Functions.Like(header.Receipt_No, pattern))
                .OrderBy(header => header.Receipt_No)
                .Take(10)
                .Select(header => new PartSearchDocumentViewModel
                {
                    Kind = "Příjem",
                    DocumentType = "Receipt",
                    No = header.Receipt_No,
                    Description = (header.Buy_from_Vendor_No ?? "") + " " + (header.Vendor_Shipment_No ?? ""),
                    Url = "/PurchaseReceipts/Card?no=" + header.Receipt_No
                })
                .ToListAsync());

            return documents;
        }
    }
}
