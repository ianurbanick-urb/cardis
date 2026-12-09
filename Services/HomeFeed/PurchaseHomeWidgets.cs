using CARDIS.Data;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Services
{
    /// <summary>
    /// Order lines whose goods are due on the selected day, grouped by order: one feed item per
    /// order, with the number of lines in the description and "Přijmout" opening the receipt.
    /// </summary>
    public class PurchaseAwaitingReceiptWidget : IHomeWidget
    {
        private readonly CardisDbContext _context;
        private readonly ICurrentUserService _currentUser;

        public PurchaseAwaitingReceiptWidget(CardisDbContext context, ICurrentUserService currentUser)
        {
            _context = context;
            _currentUser = currentUser;
        }

        public string Code => "PURCH_AWAITING_RECEIPT";
        public string Category => "Nakup";

        public async Task<IReadOnlyList<HomeFeedItem>> GetItemsAsync(DateOnly date)
        {
            // Grouped in SQL: one row per order, no per-order follow-up queries.
            var orders = await PurchaseHomeQueries.OutstandingByOrderAsync(_context,
                exactDate: date, before: null, locations: _currentUser.GetLocationCodes());

            return orders
                .Select(order => new HomeFeedItem(
                    Icon: "bi-box-arrow-in-down",
                    Title: $"Nákupní objednávka {order.OrderNo}",
                    Meta: PurchaseHomeQueries.DescribeOrder(order),
                    StatusKind: HomeStatusKind.Waiting,
                    StatusText: "Čeká na příjem",
                    ActionText: "Přijmout",
                    ActionUrl: $"/PurchaseHeaders/Receive?no={Uri.EscapeDataString(order.OrderNo)}",
                    IsOverdue: false))
                .ToList();
        }
    }

    /// <summary>What was received on the selected day.</summary>
    public class PurchaseReceivedWidget : IHomeWidget
    {
        private readonly CardisDbContext _context;
        private readonly ICurrentUserService _currentUser;

        public PurchaseReceivedWidget(CardisDbContext context, ICurrentUserService currentUser)
        {
            _context = context;
            _currentUser = currentUser;
        }

        public string Code => "PURCH_RECEIVED";
        public string Category => "Nakup";

        public async Task<IReadOnlyList<HomeFeedItem>> GetItemsAsync(DateOnly date)
        {
            var receipts = await (
                from header in _context.PurchaseReceiptHeaders
                where header.Posting_Date == date
                      && _currentUser.GetLocationCodes().Contains(header.Location_Code)
                orderby header.Receipt_No
                select new
                {
                    header.Receipt_No,
                    header.Buy_from_Vendor_No,
                    header.Vendor_Shipment_No,
                    header.Order_No,
                    LineCount = _context.PurchaseReceiptLines.Count(l => l.Receipt_No == header.Receipt_No),
                    OpenQuantity = _context.PurchaseReceiptLines
                        .Where(l => l.Receipt_No == header.Receipt_No)
                        .Sum(l => (l.Quantity ?? 0m) - l.Quantity_Invoiced)
                })
                .ToListAsync();

            return receipts
                .Select(receipt =>
                {
                    var meta = $"Dodavatel {receipt.Buy_from_Vendor_No}";

                    if (!string.IsNullOrWhiteSpace(receipt.Vendor_Shipment_No))
                    {
                        meta += $" · dodací list {receipt.Vendor_Shipment_No}";
                    }

                    if (!string.IsNullOrWhiteSpace(receipt.Order_No))
                    {
                        meta += $" · objednávka {receipt.Order_No}";
                    }

                    meta += $" · {CzechCounts.Rows(receipt.LineCount)}";

                    if (receipt.OpenQuantity > 0m)
                    {
                        meta += $" · nevyfakturováno {receipt.OpenQuantity:0.##}";
                    }

                    return new HomeFeedItem(
                        Icon: "bi-inbox",
                        Title: $"Příjem {receipt.Receipt_No}",
                        Meta: meta,
                        StatusKind: HomeStatusKind.Received,
                        StatusText: "Přijato",
                        ActionText: "Otevřít",
                        ActionUrl: $"/PurchaseReceipts/Card?no={Uri.EscapeDataString(receipt.Receipt_No)}",
                        IsOverdue: false);
                })
                .ToList();
        }
    }

    /// <summary>Goods that were due before today and still have not arrived.</summary>
    public class PurchaseOverdueWidget : IHomeWidget
    {
        private readonly CardisDbContext _context;
        private readonly ICurrentUserService _currentUser;

        public PurchaseOverdueWidget(CardisDbContext context, ICurrentUserService currentUser)
        {
            _context = context;
            _currentUser = currentUser;
        }

        public string Code => "PURCH_OVERDUE";
        public string Category => "Nakup";

        public async Task<IReadOnlyList<HomeFeedItem>> GetItemsAsync(DateOnly date)
        {
            var today = DateOnly.FromDateTime(DateTime.Today);

            var orders = await PurchaseHomeQueries.OutstandingByOrderAsync(_context,
                exactDate: null, before: today, locations: _currentUser.GetLocationCodes());

            return orders
                .Select(order =>
                {
                    var daysLate = order.ExpectedDate.HasValue
                        ? today.DayNumber - order.ExpectedDate.Value.DayNumber
                        : 0;

                    return new HomeFeedItem(
                        Icon: "bi-exclamation-triangle",
                        Title: $"Nákupní objednávka {order.OrderNo}",
                        Meta: PurchaseHomeQueries.DescribeOrder(order),
                        StatusKind: HomeStatusKind.Overdue,
                        StatusText: $"{CzechCounts.Days(daysLate)} po termínu",
                        ActionText: "Přijmout",
                        ActionUrl: $"/PurchaseHeaders/Receive?no={Uri.EscapeDataString(order.OrderNo)}",
                        IsOverdue: true);
                })
                .ToList();
        }
    }

    public record OutstandingOrder(
        string OrderNo, string? VendorNo, string? VendorName, int LineCount, decimal Quantity, DateOnly? ExpectedDate);

    /// <summary>
    /// The one query both purchase widgets need: outstanding Item/Inventory order lines
    /// aggregated per order in SQL (count, quantity, earliest expected date), joined to the
    /// order header for the vendor - two tables, one round trip, no per-order queries.
    /// </summary>
    public static class PurchaseHomeQueries
    {
        public static async Task<List<OutstandingOrder>> OutstandingByOrderAsync(
            CardisDbContext context, DateOnly? exactDate, DateOnly? before,
            IReadOnlyList<string> locations)
        {
            var query =
                from line in context.PurchaseLines
                join item in context.Items on line.No_ equals item.Code
                join header in context.PurchaseHeaders
                    on new { Type = line.Document_Type, No = line.Document_No }
                    equals new { Type = header.Document_Type, No = header.No_ }
                where line.Document_Type == "Order"
                      && line.Type == "Item"
                      && item.Item_Type == "Inventory"
                      && (line.Quantity ?? 0m) - (line.Quantity_Received ?? 0m) > 0m
                      // The work queue only shows what the user could actually receive.
                      && locations.Contains(line.Location_Code ?? header.Location_Code)
                select new { line, header };

            if (exactDate.HasValue)
            {
                query = query.Where(x => x.line.Expected_Receipt_Date == exactDate.Value);
            }

            if (before.HasValue)
            {
                query = query.Where(x => x.line.Expected_Receipt_Date != null
                                         && x.line.Expected_Receipt_Date < before.Value);
            }

            var grouped = await query
                .GroupBy(x => new { x.line.Document_No, x.header.Buy_from_Vendor_No, x.header.Buy_from_Vendor_Name })
                .Select(g => new
                {
                    g.Key.Document_No,
                    g.Key.Buy_from_Vendor_No,
                    g.Key.Buy_from_Vendor_Name,
                    LineCount = g.Count(),
                    Quantity = g.Sum(x => (x.line.Quantity ?? 0m) - (x.line.Quantity_Received ?? 0m)),
                    ExpectedDate = g.Min(x => x.line.Expected_Receipt_Date)
                })
                .OrderBy(g => g.ExpectedDate)
                .ThenBy(g => g.Document_No)
                .ToListAsync();

            return grouped
                .Select(g => new OutstandingOrder(
                    g.Document_No, g.Buy_from_Vendor_No, g.Buy_from_Vendor_Name, g.LineCount, g.Quantity, g.ExpectedDate))
                .ToList();
        }

        public static string DescribeOrder(OutstandingOrder order)
        {
            var vendor = string.IsNullOrWhiteSpace(order.VendorName)
                ? order.VendorNo
                : $"{order.VendorNo} {order.VendorName}";

            var meta = $"Dodavatel {vendor} · {CzechCounts.Rows(order.LineCount)} · {order.Quantity:0.##} ks k příjmu";

            if (order.ExpectedDate.HasValue)
            {
                meta += $" · termín {order.ExpectedDate.Value:dd.MM.yyyy}";
            }

            return meta;
        }
    }
}
