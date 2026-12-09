using CARDIS.Data;
using CARDIS.Models;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Services
{
    public record SalesOpenLine(
        string DocumentNo,
        int LineNo,
        string? CustomerNo,
        string? CustomerName,
        string? ItemNo,
        string? Description,
        decimal Quantity,
        string LocationCode,
        DateOnly? PromisedDeliveryDate,
        bool IsCovered,
        decimal StockAtLocation,
        string? IncomingOrderNo,
        DateOnly? IncomingDate);

    /// <summary>
    /// Loads the open sales order lines once per request and works out which of them stock
    /// covers. All three sales widgets read from here, so the three blocks of the home page
    /// cost one set of queries, not three.
    ///
    /// Coverage is allocated greedily - earliest promise first - rather than comparing each
    /// line against the full stock on its own, so two lines wanting the same part cannot both
    /// be reported as ready when there is only enough for one.
    /// </summary>
    public class SalesOpenLineProvider
    {
        private readonly CardisDbContext _context;
        private readonly ICurrentUserService _currentUser;
        private List<SalesOpenLine>? _cache;

        public SalesOpenLineProvider(CardisDbContext context, ICurrentUserService currentUser)
        {
            _context = context;
            _currentUser = currentUser;
        }

        public async Task<IReadOnlyList<SalesOpenLine>> GetAsync()
        {
            if (_cache != null)
            {
                return _cache;
            }

            var locations = _currentUser.GetLocationCodes();

            var lines = await (
                from line in _context.SalesInvoiceLines
                join header in _context.SalesInvoiceHeaders
                    on new { Type = line.Document_Type, No = line.Document_No }
                    equals new { Type = header.Document_Type, No = header.Document_No }
                join customer in _context.Customers on header.Customer_No equals customer.CustomerNo into customers
                from customer in customers.DefaultIfEmpty()
                where line.Document_Type == "Order"
                      && line.Type == "Item"
                      && header.Status != "Converted"
                      && (line.Quantity ?? 0m) > 0m
                      // Only what the user could pick and ship themselves.
                      && locations.Contains(line.Location_Code ?? header.Location_Code)
                orderby header.Promised_Delivery_Date, line.Document_No, line.Line_No
                select new
                {
                    line.Document_No,
                    line.Line_No,
                    header.Customer_No,
                    CustomerName = header.Sell_to_Customer_Name ?? customer.Name,
                    line.No_,
                    line.Description,
                    Quantity = line.Quantity ?? 0m,
                    LocationCode = line.Location_Code ?? header.Location_Code,
                    header.Promised_Delivery_Date
                })
                .ToListAsync();

            // Stock per item and location, summed in SQL.
            var stock = await _context.ItemLedgerEntries
                .GroupBy(entry => new { entry.Item_No, entry.Location_Code })
                .Select(g => new { g.Key.Item_No, g.Key.Location_Code, Quantity = g.Sum(e => e.Quantity) })
                .ToListAsync();

            var available = stock.ToDictionary(
                s => (s.Item_No, s.Location_Code),
                s => s.Quantity);

            // The nearest incoming purchase order per item, for the "waiting" description.
            var incoming = await (
                from line in _context.PurchaseLines
                where line.Document_Type == "Order"
                      && line.Type == "Item"
                      && (line.Quantity ?? 0m) - (line.Quantity_Received ?? 0m) > 0m
                      && line.No_ != null
                group line by line.No_ into g
                select new
                {
                    ItemNo = g.Key!,
                    Date = g.Min(l => l.Expected_Receipt_Date),
                    OrderNo = g.OrderBy(l => l.Expected_Receipt_Date ?? DateOnly.MaxValue)
                        .Select(l => l.Document_No)
                        .FirstOrDefault()
                })
                .ToListAsync();

            var incomingByItem = incoming.ToDictionary(x => x.ItemNo, x => x);

            var result = new List<SalesOpenLine>();

            foreach (var line in lines)
            {
                var locationCode = string.IsNullOrWhiteSpace(line.LocationCode)
                    ? _currentUser.GetDefaultLocationCode() ?? ""
                    : line.LocationCode;

                var key = (line.No_ ?? "", locationCode);
                var stockHere = available.TryGetValue(key, out var quantity) ? quantity : 0m;

                var covered = line.No_ != null && stockHere >= line.Quantity;

                if (covered)
                {
                    // Claimed, so the next line for the same part sees what is left.
                    available[key] = stockHere - line.Quantity;
                }

                incomingByItem.TryGetValue(line.No_ ?? "", out var incomingForItem);

                result.Add(new SalesOpenLine(
                    line.Document_No,
                    line.Line_No,
                    line.Customer_No,
                    line.CustomerName,
                    line.No_,
                    line.Description,
                    line.Quantity,
                    locationCode,
                    line.Promised_Delivery_Date,
                    covered,
                    stockHere,
                    incomingForItem?.OrderNo,
                    incomingForItem?.Date));
            }

            _cache = result;

            return _cache;
        }
    }

    /// <summary>Shared shaping for the three sales blocks.</summary>
    public static class SalesHomeItems
    {
        public static string CustomerOf(SalesOpenLine line) =>
            string.IsNullOrWhiteSpace(line.CustomerName)
                ? line.CustomerNo ?? "bez zákazníka"
                : $"{line.CustomerNo} {line.CustomerName}";

        public static string Title(SalesOpenLine line) =>
            $"Prodejní objednávka {line.DocumentNo}";

        public static string ReadyMeta(SalesOpenLine line) =>
            $"{CustomerOf(line)} · {line.ItemNo} {line.Description} · {line.Quantity:0.##} ks " +
            $"· sklad {line.LocationCode} {line.StockAtLocation:0.##} ks";

        public static string WaitingMeta(SalesOpenLine line)
        {
            var meta = $"{CustomerOf(line)} · {line.ItemNo} {line.Description} · {line.Quantity:0.##} ks " +
                       $"· na skladě {line.StockAtLocation:0.##} ks";

            if (!string.IsNullOrWhiteSpace(line.IncomingOrderNo))
            {
                meta += line.IncomingDate.HasValue
                    ? $" · očekáváno objednávkou {line.IncomingOrderNo} ({line.IncomingDate.Value:dd.MM.yyyy})"
                    : $" · očekáváno objednávkou {line.IncomingOrderNo}";
            }
            else
            {
                meta += " · není na žádné nákupní objednávce";
            }

            return meta;
        }

        public static string Url(SalesOpenLine line) =>
            $"/SalesInvoiceHeaders/Card?documentType=Order&no={Uri.EscapeDataString(line.DocumentNo)}";

        /// <summary>The Účtovat dialog of the order, opened on the "Vydat" choice.</summary>
        public static string ShipUrl(SalesOpenLine line) =>
            $"/SalesInvoiceHeaders/PostOrder?no={Uri.EscapeDataString(line.DocumentNo)}&mode=ship";
    }

    /// <summary>
    /// Open sales order lines stock covers. Status-determined, so it is only listed in the
    /// Today view; on another day only lines promised for that day show up.
    /// </summary>
    public class SalesReadyWidget : IHomeWidget
    {
        private readonly SalesOpenLineProvider _provider;

        public SalesReadyWidget(SalesOpenLineProvider provider)
        {
            _provider = provider;
        }

        public string Code => "SALES_READY";
        public string Category => "Prodej";

        public async Task<IReadOnlyList<HomeFeedItem>> GetItemsAsync(DateOnly date)
        {
            var today = DateOnly.FromDateTime(DateTime.Today);
            var lines = await _provider.GetAsync();

            return lines
                .Where(line => line.IsCovered)
                .Where(line => !SalesOverdueWidget.IsLate(line, today))
                .Where(line => date == today || line.PromisedDeliveryDate == date)
                .Select(line => new HomeFeedItem(
                    Icon: "bi-box-seam",
                    Title: SalesHomeItems.Title(line),
                    Meta: SalesHomeItems.ReadyMeta(line),
                    StatusKind: HomeStatusKind.Ready,
                    StatusText: "K vydání",
                    // The one thing this line is waiting for, so the button does it rather
                    // than only opening the order: the Účtovat dialog, preset to "Vydat".
                    ActionText: "Vydat",
                    ActionUrl: SalesHomeItems.ShipUrl(line),
                    IsOverdue: false))
                .ToList();
        }
    }

    /// <summary>Open sales order lines stock does not cover.</summary>
    public class SalesWaitingWidget : IHomeWidget
    {
        private readonly SalesOpenLineProvider _provider;

        public SalesWaitingWidget(SalesOpenLineProvider provider)
        {
            _provider = provider;
        }

        public string Code => "SALES_WAITING";
        public string Category => "Prodej";

        public async Task<IReadOnlyList<HomeFeedItem>> GetItemsAsync(DateOnly date)
        {
            var today = DateOnly.FromDateTime(DateTime.Today);
            var lines = await _provider.GetAsync();

            return lines
                .Where(line => !line.IsCovered)
                .Where(line => !SalesOverdueWidget.IsLate(line, today))
                .Where(line => date == today || line.PromisedDeliveryDate == date)
                .Select(line => new HomeFeedItem(
                    Icon: "bi-hourglass-split",
                    Title: SalesHomeItems.Title(line),
                    Meta: SalesHomeItems.WaitingMeta(line),
                    StatusKind: HomeStatusKind.Waiting,
                    StatusText: "Čeká na zboží",
                    ActionText: "Otevřít",
                    ActionUrl: SalesHomeItems.Url(line),
                    IsOverdue: false))
                .ToList();
        }
    }

    /// <summary>Lines promised before today, whether stock covers them or not.</summary>
    public class SalesOverdueWidget : IHomeWidget
    {
        private readonly SalesOpenLineProvider _provider;

        public SalesOverdueWidget(SalesOpenLineProvider provider)
        {
            _provider = provider;
        }

        public string Code => "SALES_OVERDUE";
        public string Category => "Prodej";

        public static bool IsLate(SalesOpenLine line, DateOnly today) =>
            line.PromisedDeliveryDate.HasValue && line.PromisedDeliveryDate.Value < today;

        public async Task<IReadOnlyList<HomeFeedItem>> GetItemsAsync(DateOnly date)
        {
            var today = DateOnly.FromDateTime(DateTime.Today);
            var lines = await _provider.GetAsync();

            return lines
                .Where(line => IsLate(line, today))
                .Select(line =>
                {
                    var daysLate = today.DayNumber - line.PromisedDeliveryDate!.Value.DayNumber;

                    return new HomeFeedItem(
                        Icon: "bi-exclamation-triangle",
                        Title: SalesHomeItems.Title(line),
                        Meta: line.IsCovered ? SalesHomeItems.ReadyMeta(line) : SalesHomeItems.WaitingMeta(line),
                        StatusKind: HomeStatusKind.Overdue,
                        StatusText: $"{CzechCounts.Days(daysLate)} po termínu",
                        ActionText: "Otevřít",
                        ActionUrl: SalesHomeItems.Url(line),
                        IsOverdue: true);
                })
                .ToList();
        }
    }

    /// <summary>
    /// Placeholder: the service module has documents but no scheduled work to list yet, so the
    /// tab exists, counts zero and reads greyed out.
    /// </summary>
    public class ServicePlaceholderWidget : IHomeWidget
    {
        public string Code => "SERVICE_PLACEHOLDER";
        public string Category => "Servis";

        public Task<IReadOnlyList<HomeFeedItem>> GetItemsAsync(DateOnly date) =>
            Task.FromResult<IReadOnlyList<HomeFeedItem>>(Array.Empty<HomeFeedItem>());
    }

    /// <summary>What was shipped on the selected day - the mirror of PURCH_RECEIVED.</summary>
    public class SalesShippedWidget : IHomeWidget
    {
        private readonly CardisDbContext _context;
        private readonly ICurrentUserService _currentUser;

        public SalesShippedWidget(CardisDbContext context, ICurrentUserService currentUser)
        {
            _context = context;
            _currentUser = currentUser;
        }

        public string Code => "SALES_SHIPPED";
        public string Category => "Prodej";

        public async Task<IReadOnlyList<HomeFeedItem>> GetItemsAsync(DateOnly date)
        {
            var shipments = await (
                from header in _context.SalesShipmentHeaders
                where header.Posting_Date == date
                      && _currentUser.GetLocationCodes().Contains(header.Location_Code)
                orderby header.Shipment_No
                select new
                {
                    header.Shipment_No,
                    header.Sell_to_Customer_No,
                    header.Order_No,
                    LineCount = _context.SalesShipmentLines.Count(l => l.Shipment_No == header.Shipment_No),
                    OpenQuantity = _context.SalesShipmentLines
                        .Where(l => l.Shipment_No == header.Shipment_No)
                        .Sum(l => (l.Quantity ?? 0m) - l.Quantity_Invoiced)
                })
                .ToListAsync();

            return shipments
                .Select(shipment =>
                {
                    var meta = $"Zákazník {shipment.Sell_to_Customer_No}";

                    if (!string.IsNullOrWhiteSpace(shipment.Order_No))
                    {
                        meta += $" · objednávka {shipment.Order_No}";
                    }

                    meta += $" · {CzechCounts.Rows(shipment.LineCount)}";

                    if (shipment.OpenQuantity > 0m)
                    {
                        meta += $" · nevyfakturováno {shipment.OpenQuantity:0.##}";
                    }

                    return new HomeFeedItem(
                        Icon: "bi-box-arrow-up",
                        Title: $"Výdej {shipment.Shipment_No}",
                        Meta: meta,
                        StatusKind: HomeStatusKind.Received,
                        StatusText: "Vydáno",
                        ActionText: "Otevřít",
                        ActionUrl: $"/SalesShipments/Card?no={Uri.EscapeDataString(shipment.Shipment_No)}",
                        IsOverdue: false);
                })
                .ToList();
        }
    }

}
