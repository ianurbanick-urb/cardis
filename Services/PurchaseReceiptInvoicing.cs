using CARDIS.Data;
using CARDIS.Models;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Services
{
    /// <summary>One receipt line, and how much of it is still waiting for an invoice.</summary>
    public sealed class ReceiptLineAvailability
    {
        public string Receipt_No { get; init; } = "";
        public int Line_No { get; init; }
        public DateOnly? Posting_Date { get; init; }
        public string? Vendor_Shipment_No { get; init; }
        public string? Buy_from_Vendor_No { get; init; }
        public string? Order_No { get; init; }
        public int? Order_Line_No { get; init; }
        public string? Type { get; init; }
        public string? No_ { get; init; }
        public string? Description { get; init; }
        public string? Unit_of_Measure { get; init; }
        public string? Location_Code { get; init; }
        public decimal Quantity { get; init; }
        public decimal Quantity_Invoiced { get; init; }

        /// <summary>On lines of other drafts that already point at this receipt line.</summary>
        public decimal Quantity_On_Drafts { get; set; }

        public decimal? Direct_Unit_Cost { get; init; }

        /// <summary>What the invoice line should cost - see <see cref="PurchaseReceiptInvoicing"/>.</summary>
        public decimal Unit_Cost { get; set; }

        /// <summary>Received, less what is invoiced, less what other drafts have claimed.</summary>
        public decimal Available => Quantity - Quantity_Invoiced - Quantity_On_Drafts;
    }

    public interface IPurchaseReceiptInvoicingService
    {
        /// <summary>
        /// This vendor's receipt lines that still have something left to invoice.
        /// </summary>
        /// <param name="exceptInvoiceNo">
        /// The draft being filled in: its own lines are not counted as somebody else's claim,
        /// or re-opening the picker would hide what the user has already pulled in.
        /// </param>
        Task<List<ReceiptLineAvailability>> OpenForVendorAsync(
            string? vendorNo, string? exceptInvoiceNo, ReceiptLineFilter? filter = null);

        /// <summary>The receipt lines of one order that still have something left to invoice.</summary>
        Task<List<ReceiptLineAvailability>> OpenForOrderAsync(string orderNo, string? exceptInvoiceNo);

        /// <summary>
        /// One receipt line's availability, or null when the line is not there. Read outside a
        /// lock, so posting checks it again under one before it believes it.
        /// </summary>
        Task<ReceiptLineAvailability?> AvailabilityAsync(
            string receiptNo, int receiptLineNo, string? exceptInvoiceNo);
    }

    /// <summary>
    /// What is left to invoice on a goods receipt, and at what price.
    ///
    /// "Left" is not simply received minus invoiced: a draft invoice that already points at
    /// the line has spoken for that quantity, even though nothing is posted yet. Without
    /// counting drafts, the same receipt could be pulled into two invoices in full and only
    /// the second one would fail - at posting, in front of somebody who had no way to know.
    /// </summary>
    public class PurchaseReceiptInvoicingService : IPurchaseReceiptInvoicingService
    {
        private readonly CardisDbContext _context;

        public PurchaseReceiptInvoicingService(CardisDbContext context)
        {
            _context = context;
        }

        public async Task<List<ReceiptLineAvailability>> OpenForVendorAsync(
            string? vendorNo, string? exceptInvoiceNo, ReceiptLineFilter? filter = null)
        {
            if (string.IsNullOrWhiteSpace(vendorNo))
            {
                return new List<ReceiptLineAvailability>();
            }

            var query = BaseQuery().Where(r => r.Buy_from_Vendor_No == vendorNo);

            query = Apply(query, filter);

            return await FinishAsync(query, exceptInvoiceNo);
        }

        public async Task<List<ReceiptLineAvailability>> OpenForOrderAsync(string orderNo, string? exceptInvoiceNo) =>
            await FinishAsync(BaseQuery().Where(r => r.Order_No == orderNo), exceptInvoiceNo);

        public async Task<ReceiptLineAvailability?> AvailabilityAsync(
            string receiptNo, int receiptLineNo, string? exceptInvoiceNo)
        {
            var rows = await FinishAsync(
                BaseQuery().Where(r => r.Receipt_No == receiptNo && r.Line_No == receiptLineNo),
                exceptInvoiceNo,
                onlyAvailable: false);

            return rows.FirstOrDefault();
        }

        // ------------------------------------------------------------------

        private IQueryable<ReceiptLineAvailability> BaseQuery() =>
            from receiptLine in _context.PurchaseReceiptLines
            join receiptHeader in _context.PurchaseReceiptHeaders
                on receiptLine.Receipt_No equals receiptHeader.Receipt_No
            select new ReceiptLineAvailability
            {
                Receipt_No = receiptLine.Receipt_No,
                Line_No = receiptLine.Line_No,
                Posting_Date = receiptHeader.Posting_Date,
                Vendor_Shipment_No = receiptHeader.Vendor_Shipment_No,
                Buy_from_Vendor_No = receiptHeader.Buy_from_Vendor_No,
                Order_No = receiptLine.Order_No,
                Order_Line_No = receiptLine.Order_Line_No,
                Type = receiptLine.Type,
                No_ = receiptLine.No_,
                Description = receiptLine.Description,
                Unit_of_Measure = receiptLine.Unit_of_Measure,
                Location_Code = receiptLine.Location_Code,
                Quantity = receiptLine.Quantity ?? 0m,
                Quantity_Invoiced = receiptLine.Quantity_Invoiced,
                Direct_Unit_Cost = receiptLine.Direct_Unit_Cost
            };

        private static IQueryable<ReceiptLineAvailability> Apply(
            IQueryable<ReceiptLineAvailability> query, ReceiptLineFilter? filter)
        {
            if (filter == null)
            {
                return query;
            }

            if (!string.IsNullOrWhiteSpace(filter.Order_No))
            {
                query = query.Where(r => r.Order_No != null && r.Order_No.Contains(filter.Order_No));
            }

            if (!string.IsNullOrWhiteSpace(filter.Receipt_No))
            {
                query = query.Where(r => r.Receipt_No.Contains(filter.Receipt_No));
            }

            if (!string.IsNullOrWhiteSpace(filter.Item_No))
            {
                query = query.Where(r => r.No_ != null && r.No_.Contains(filter.Item_No));
            }

            if (filter.From_Date != null)
            {
                query = query.Where(r => r.Posting_Date >= filter.From_Date);
            }

            if (filter.To_Date != null)
            {
                query = query.Where(r => r.Posting_Date <= filter.To_Date);
            }

            return query;
        }

        /// <summary>
        /// Subtracts what draft invoices have claimed, works out the price, and - unless the
        /// caller is asking about one named line - drops whatever has nothing left.
        /// </summary>
        private async Task<List<ReceiptLineAvailability>> FinishAsync(
            IQueryable<ReceiptLineAvailability> query, string? exceptInvoiceNo, bool onlyAvailable = true)
        {
            var rows = await query
                .Where(r => r.Quantity - r.Quantity_Invoiced > 0m || !onlyAvailable)
                .OrderBy(r => r.Receipt_No)
                .ThenBy(r => r.Line_No)
                .ToListAsync();

            if (rows.Count == 0)
            {
                return rows;
            }

            var receiptNos = rows.Select(r => r.Receipt_No).Distinct().ToList();

            var claimed = await _context.PurchaseLines
                .Where(l => l.Document_Type == "Invoice"
                            && l.Receipt_No != null
                            && receiptNos.Contains(l.Receipt_No)
                            && l.Document_No != exceptInvoiceNo)
                .GroupBy(l => new { l.Receipt_No, l.Receipt_Line_No })
                .Select(g => new
                {
                    g.Key.Receipt_No,
                    g.Key.Receipt_Line_No,
                    Quantity = g.Sum(l => l.Quantity ?? 0m)
                })
                .ToListAsync();

            foreach (var row in rows)
            {
                row.Quantity_On_Drafts = claimed
                    .Where(c => c.Receipt_No == row.Receipt_No && c.Receipt_Line_No == row.Line_No)
                    .Sum(c => c.Quantity);
            }

            await PriceAsync(rows);

            return onlyAvailable
                ? rows.Where(r => r.Available > 0m).ToList()
                : rows;
        }

        /// <summary>
        /// What the invoice line starts at: the price agreed on the order this was received
        /// against, else what the receipt recorded, else the item's own cost. The vendor may
        /// still bill something else - the figure is a starting point, not a verdict - so the
        /// invoice line keeps it editable.
        /// </summary>
        private async Task PriceAsync(List<ReceiptLineAvailability> rows)
        {
            var orderNos = rows
                .Where(r => r.Order_No != null)
                .Select(r => r.Order_No!)
                .Distinct()
                .ToList();

            var orderLines = orderNos.Count == 0
                ? new List<PurchaseLine>()
                : await _context.PurchaseLines
                    .Where(l => l.Document_Type == "Order" && orderNos.Contains(l.Document_No))
                    .ToListAsync();

            var itemNos = rows
                .Where(r => r.No_ != null)
                .Select(r => r.No_!)
                .Distinct()
                .ToList();

            var items = itemNos.Count == 0
                ? new List<Item>()
                : await _context.Items
                    .Where(i => itemNos.Contains(i.Code))
                    .Select(i => new Item { Code = i.Code, Unit_Cost = i.Unit_Cost })
                    .ToListAsync();

            foreach (var row in rows)
            {
                var orderLine = orderLines.FirstOrDefault(l =>
                    l.Document_No == row.Order_No && l.Line_No == row.Order_Line_No);

                row.Unit_Cost =
                    orderLine?.Direct_Unit_Cost
                    ?? row.Direct_Unit_Cost
                    ?? items.FirstOrDefault(i => i.Code == row.No_)?.Unit_Cost
                    ?? 0m;
            }
        }
    }

    public sealed class ReceiptLineFilter
    {
        public string? Vendor_No { get; set; }
        public string? Order_No { get; set; }
        public string? Receipt_No { get; set; }
        public string? Item_No { get; set; }
        public DateOnly? From_Date { get; set; }
        public DateOnly? To_Date { get; set; }
    }
}
