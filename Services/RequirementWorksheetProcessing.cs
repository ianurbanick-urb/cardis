using CARDIS.Data;
using CARDIS.Models;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Services
{
    /// <summary>Why a worksheet line was left where it was.</summary>
    public sealed record WorksheetSkip(int Line_No, string? Item_No, string Reason);

    /// <summary>One purchase order that came out of the worksheet.</summary>
    public sealed record WorksheetOrder(
        string No_,
        string? Vendor_No,
        string? Vendor_Name,
        string? Location_Code,
        string? Purch_Order_Type,
        int LineCount,
        decimal Amount);

    /// <summary>
    /// What processing would do, or did. The same shape serves the preview and the result,
    /// because a preview that is assembled differently from the thing it previews is a
    /// preview of something else.
    /// </summary>
    public sealed class WorksheetProcessResult
    {
        public List<WorksheetOrder> Orders { get; } = new();

        public List<WorksheetSkip> Skipped { get; } = new();

        /// <summary>Groups the preview expects to become orders; filled on preview only.</summary>
        public List<WorksheetGroupPreview> Groups { get; } = new();

        /// <summary>Set when nothing could run at all, as opposed to lines being skipped.</summary>
        public string? ErrorMessage { get; set; }

        public bool Success => ErrorMessage == null;

        public int ProcessedLineCount => Orders.Sum(o => o.LineCount);
    }

    public sealed class WorksheetGroupPreview
    {
        public string? Vendor_No { get; set; }
        public string? Vendor_Name { get; set; }
        public string? Location_Code { get; set; }
        public string? Purch_Order_Type { get; set; }
        public int LineCount { get; set; }
        public decimal Quantity { get; set; }
        public decimal Amount { get; set; }
    }

    public interface IRequirementWorksheetProcessingService
    {
        /// <summary>
        /// What the button would do: the groups that become orders and the lines that would
        /// be left behind, with the reason. Changes nothing.
        /// </summary>
        Task<WorksheetProcessResult> PreviewAsync(string worksheetCode, IReadOnlyCollection<int>? lineNos);

        /// <summary>
        /// Creates one purchase order per group and moves the reservations onto its lines.
        /// Each group is its own transaction: a group that fails leaves the others standing.
        /// </summary>
        Task<WorksheetProcessResult> ProcessAsync(string worksheetCode, IReadOnlyCollection<int>? lineNos);
    }

    /// <summary>
    /// Turning the queue into orders. The worksheet says what has to be bought; this is the
    /// step that actually buys it, and the moment a promise stops pointing at a worksheet
    /// line and starts pointing at a purchase order line somebody can receive.
    ///
    /// Everything about an order here goes through the paths the card uses - the number
    /// series, the vendor defaults, the line defaults - so an order made in one click is
    /// the same document as one typed by hand.
    /// </summary>
    public class RequirementWorksheetProcessingService : IRequirementWorksheetProcessingService
    {
        private readonly CardisDbContext _context;
        private readonly ICurrentUserService _currentUser;
        private readonly IDocumentDefaultsService _defaults;
        private readonly NumberSeriesService _numbers;

        public RequirementWorksheetProcessingService(
            CardisDbContext context,
            ICurrentUserService currentUser,
            IDocumentDefaultsService defaults,
            NumberSeriesService numbers)
        {
            _context = context;
            _currentUser = currentUser;
            _defaults = defaults;
            _numbers = numbers;
        }

        public async Task<WorksheetProcessResult> PreviewAsync(
            string worksheetCode, IReadOnlyCollection<int>? lineNos)
        {
            var result = new WorksheetProcessResult();

            var lines = await SelectedLinesAsync(worksheetCode, lineNos);

            if (lines.Count == 0)
            {
                result.ErrorMessage = "Sešit nemá žádný řádek ke zpracování.";

                return result;
            }

            var usable = new List<RequirementWorksheetLine>();

            foreach (var line in lines)
            {
                var reason = await WhyNotAsync(line);

                if (reason != null)
                {
                    result.Skipped.Add(new WorksheetSkip(line.Line_No, line.Item_No, reason));

                    continue;
                }

                usable.Add(line);
            }

            foreach (var group in GroupLines(usable))
            {
                var vendor = await _context.Vendors
                    .AsNoTracking()
                    .FirstOrDefaultAsync(v => v.No_ == group.Key.Vendor_No);

                result.Groups.Add(new WorksheetGroupPreview
                {
                    Vendor_No = group.Key.Vendor_No,
                    Vendor_Name = vendor?.Name,
                    Location_Code = group.Key.Location_Code,
                    Purch_Order_Type = group.Key.Purch_Order_Type,
                    LineCount = group.Count(),
                    Quantity = group.Sum(l => l.Quantity),
                    Amount = group.Sum(l => l.Quantity * (l.Unit_Cost ?? 0m))
                });
            }

            return result;
        }

        public async Task<WorksheetProcessResult> ProcessAsync(
            string worksheetCode, IReadOnlyCollection<int>? lineNos)
        {
            var result = new WorksheetProcessResult();

            var worksheet = await _context.RequirementWorksheets
                .AsNoTracking()
                .FirstOrDefaultAsync(w => w.Code == worksheetCode);

            if (worksheet == null)
            {
                result.ErrorMessage = $"Sešit {worksheetCode} neexistuje.";

                return result;
            }

            var lines = await SelectedLinesAsync(worksheetCode, lineNos);

            // A line the user ticked that is no longer here was processed by somebody else -
            // or by this user's own second click - between the preview and now. That is not
            // an error, it is the answer: it has already been bought.
            if (lineNos != null)
            {
                foreach (var missing in lineNos.Where(n => lines.All(l => l.Line_No != n)))
                {
                    result.Skipped.Add(new WorksheetSkip(missing, null, "Řádek už byl zpracován."));
                }
            }

            if (lines.Count == 0)
            {
                if (result.Skipped.Count == 0)
                {
                    result.ErrorMessage = "Sešit nemá žádný řádek ke zpracování.";
                }

                return result;
            }

            var usable = new List<RequirementWorksheetLine>();

            foreach (var line in lines)
            {
                var reason = await WhyNotAsync(line);

                if (reason != null)
                {
                    result.Skipped.Add(new WorksheetSkip(line.Line_No, line.Item_No, reason));

                    continue;
                }

                usable.Add(line);
            }

            // One group, one order, one transaction. A vendor whose order cannot be written
            // must not take the other vendors' orders down with it: they are separate
            // documents and there is nothing to be gained by losing them together.
            foreach (var group in GroupLines(usable))
            {
                var numbers = group.Select(l => l.Line_No).ToList();

                try
                {
                    var order = await ReservationPosting.RetryOnDeadlockAsync(
                        _context, () => ProcessGroupAsync(worksheetCode, group.Key, numbers, result));

                    if (order != null)
                    {
                        result.Orders.Add(order);
                    }
                }
                catch (Exception exception)
                {
                    _context.ChangeTracker.Clear();

                    foreach (var lineNo in numbers)
                    {
                        result.Skipped.Add(new WorksheetSkip(
                            lineNo,
                            group.FirstOrDefault(l => l.Line_No == lineNo)?.Item_No,
                            $"Objednávku se nepodařilo založit: {exception.Message}"));
                    }
                }
            }

            return result;
        }

        // --------------------------------------------------------------------

        /// <summary>
        /// One group's order, start to finish, in one transaction: header, lines, the
        /// reservations moved across, and the worksheet lines gone.
        /// </summary>
        private async Task<WorksheetOrder?> ProcessGroupAsync(
            string worksheetCode, WorksheetGroupKey key, List<int> lineNos, WorksheetProcessResult result)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync();

            try
            {
                // The lock order is ReservationPosting's: layers, purchase lines, sales
                // lines, worksheet lines. Nothing here touches a layer, and the purchase
                // lines are new, so the chain starts at the demand.
                var entries = await OpenWorksheetEntriesAsync(worksheetCode, lineNos);

                foreach (var documentNo in entries
                    .Select(e => e.Source_Document_No)
                    .Distinct()
                    .OrderBy(no => no))
                {
                    await ReservationPosting.LockSalesLinesAsync(_context, documentNo);
                }

                await ReservationPosting.LockWorksheetLinesAsync(_context, worksheetCode);

                // Read again under the lock. Somebody else may have processed, emptied or
                // changed these lines between the preview and this click - including the
                // same user clicking twice.
                var locked = await _context.RequirementWorksheetLines
                    .Where(l => l.Worksheet_Code == worksheetCode && lineNos.Contains(l.Line_No))
                    .OrderBy(l => l.Line_No)
                    .ToListAsync();

                var fresh = new List<RequirementWorksheetLine>();

                foreach (var lineNo in lineNos)
                {
                    var line = locked.FirstOrDefault(l => l.Line_No == lineNo);

                    if (line == null)
                    {
                        result.Skipped.Add(new WorksheetSkip(lineNo, null, "Řádek už byl zpracován."));

                        continue;
                    }

                    // The group was decided before the lock; a line somebody edited in the
                    // meantime may no longer belong in it, and a line whose quantity went to
                    // zero has nothing to order.
                    if (!SameGroup(line, key) || line.Quantity <= 0m)
                    {
                        result.Skipped.Add(new WorksheetSkip(
                            lineNo, line.Item_No, "Řádek už byl zpracován."));

                        continue;
                    }

                    fresh.Add(line);
                }

                if (fresh.Count == 0)
                {
                    await transaction.RollbackAsync();

                    return null;
                }

                var header = await CreateHeaderAsync(key, fresh);

                if (header == null)
                {
                    foreach (var line in fresh)
                    {
                        result.Skipped.Add(new WorksheetSkip(
                            line.Line_No, line.Item_No, "Nepodařilo se přidělit číslo objednávky."));
                    }

                    await transaction.RollbackAsync();

                    return null;
                }

                var nextLineNo = 0;
                var amount = 0m;
                var newLineNos = new List<int>();
                var demandLines = new HashSet<(string Document_No, int Line_No)>();

                foreach (var line in fresh)
                {
                    nextLineNo += 10000;

                    var purchaseLine = await CreateLineAsync(header, line, nextLineNo);

                    amount += purchaseLine.Amount ?? 0m;
                    newLineNos.Add(purchaseLine.Line_No);

                    foreach (var demand in await TransferReservationsAsync(
                        worksheetCode, line.Line_No, header.No_, purchaseLine.Line_No))
                    {
                        demandLines.Add(demand);
                    }

                    _context.RequirementWorksheetLines.Remove(line);
                }

                header.Amount = amount;

                header.Amount_Including_VAT = await _context.PurchaseLines
                    .Where(l => l.Document_Type == "Order" && l.Document_No == header.No_)
                    .SumAsync(l => (decimal?)(l.Amount_Including_VAT ?? l.Amount ?? 0m)) ?? 0m;

                await _context.SaveChangesAsync();

                // The caches are read back from the entries, as everywhere else, and only
                // for the rows this transaction touched - a recalculation by item would
                // reach rows somebody else is holding.
                foreach (var newLineNo in newLineNos)
                {
                    await ReservationPosting.RecalculatePurchaseLineAsync(
                        _context, header.No_, newLineNo);
                }

                // The total on the demand line does not change - the promise only moved -
                // but it is recomputed rather than assumed, like every other cache here.
                foreach (var demand in demandLines)
                {
                    await ReservationPosting.RecalculateSalesLineAsync(
                        _context, demand.Document_No, demand.Line_No);
                }

                await transaction.CommitAsync();

                ReservationPosting.ReloadCachedColumns(_context);

                var vendor = await _context.Vendors
                    .AsNoTracking()
                    .FirstOrDefaultAsync(v => v.No_ == header.Buy_from_Vendor_No);

                return new WorksheetOrder(
                    header.No_,
                    header.Buy_from_Vendor_No,
                    vendor?.Name,
                    header.Location_Code,
                    header.Purch_Order_Type,
                    fresh.Count,
                    header.Amount ?? 0m);
            }
            catch
            {
                await transaction.RollbackAsync();

                throw;
            }
        }

        private async Task<PurchaseHeader?> CreateHeaderAsync(
            WorksheetGroupKey key, List<RequirementWorksheetLine> lines)
        {
            var (no, _) = await _numbers.GetNextNoAsync(
                NoSeriesRegisters.PurchaseOrder, _currentUser.BranchCode, key.Location_Code);

            if (string.IsNullOrEmpty(no))
            {
                return null;
            }

            var today = DateOnly.FromDateTime(DateTime.Today);

            var header = new PurchaseHeader
            {
                Document_Type = "Order",
                No_ = no,
                Status = "Draft",
                Branch_ID = _currentUser.BranchCode,
                Location_Code = key.Location_Code,
                Buy_from_Vendor_No = key.Vendor_No,
                Purch_Order_Type = key.Purch_Order_Type,
                Posting_Date = today,
                Document_Date = today,
                // The soonest date anybody on this order is waiting for. A later line is
                // not made late by it; an earlier one would be made late by anything else.
                Expected_Receipt_Date = lines
                    .Where(l => l.Needed_Date.HasValue)
                    .Select(l => l.Needed_Date!.Value)
                    .DefaultIfEmpty()
                    .Min() is var earliest && earliest != default
                    ? earliest
                    : null
            };

            // The vendor's own groups, terms, currency and due date, by the same route the
            // card takes when somebody types the vendor in.
            await _defaults.ApplyToPurchaseHeaderAsync(header, overwrite: true);

            _context.PurchaseHeaders.Add(header);

            await _context.SaveChangesAsync();

            return header;
        }

        private async Task<PurchaseLine> CreateLineAsync(
            PurchaseHeader header, RequirementWorksheetLine source, int lineNo)
        {
            var defaults = await _defaults.ForLineAsync(
                DocumentLineTypes.Item,
                source.Item_No,
                header.General_Group_Code,
                source.Location_Code ?? header.Location_Code,
                new LinePriceContext
                {
                    Target = "Unit Cost",
                    Purch_Order_Type = header.Purch_Order_Type,
                    Document_Date = header.Document_Date
                });

            // The cost the buyer already agreed to on the worksheet line wins; pricing only
            // fills a line nobody priced.
            var cost = source.Unit_Cost ?? defaults.Price;

            var amount = source.Quantity * (cost ?? 0m);
            var vatPercent = defaults.VAT_Percent ?? 0m;

            var line = new PurchaseLine
            {
                Document_Type = "Order",
                Document_No = header.No_,
                Line_No = lineNo,
                Type = DocumentLineTypes.Item,
                No_ = source.Item_No,
                Description = string.IsNullOrWhiteSpace(source.Description)
                    ? defaults.Description
                    : source.Description,
                Description_2 = defaults.Description_2,
                Location_Code = source.Location_Code ?? defaults.Location_Code,
                Product_Group_Code = defaults.Product_Group_Code,
                VAT_Prod_Posting_Group = defaults.VAT_Prod_Posting_Group,
                Unit_of_Measure = string.IsNullOrWhiteSpace(source.Unit_of_Measure)
                    ? defaults.Unit_of_Measure
                    : source.Unit_of_Measure,
                Purch_Order_Type = header.Purch_Order_Type,
                Quantity = source.Quantity,
                Quantity_Received = 0m,
                Direct_Unit_Cost = cost,
                Expected_Receipt_Date = source.Needed_Date ?? header.Expected_Receipt_Date,
                Amount = amount,
                VAT_Percent = defaults.VAT_Percent,
                Amount_Including_VAT = amount * (1 + vatPercent / 100m)
            };

            _context.PurchaseLines.Add(line);

            await _context.SaveChangesAsync();

            return line;
        }

        /// <summary>
        /// The promise moves house. The worksheet entry closes and a purchase-line entry of
        /// the same size takes its place, pointing at the new order line and back at the
        /// entry it came from, so the chain reads sklad ← nákupní řádek ← sešit.
        /// </summary>
        private async Task<List<(string Document_No, int Line_No)>> TransferReservationsAsync(
            string worksheetCode, int worksheetLineNo, string orderNo, int orderLineNo)
        {
            var now = DateTime.Now;
            var user = _currentUser.UserName ?? "";

            var entries = await _context.ReservationEntries
                .Where(e => e.Status == ReservationStatus.Open
                            && e.Reservation_Type == ReservationType.Worksheet
                            && e.Supply_Document_No == worksheetCode
                            && e.Supply_Line_No == worksheetLineNo)
                .OrderBy(e => e.Entry_No)
                .ToListAsync();

            var demand = new List<(string, int)>();

            foreach (var entry in entries)
            {
                demand.Add((entry.Source_Document_No, entry.Source_Line_No));

                entry.Status = ReservationStatus.Closed;
                entry.Status_Changed_By = user;
                entry.Status_Changed_Date = now;

                _context.ReservationEntries.Add(new ReservationEntry
                {
                    Status = ReservationStatus.Open,
                    Reservation_Type = ReservationType.PurchaseLine,
                    Item_No = entry.Item_No,
                    Location_Code = entry.Location_Code,
                    Quantity = entry.Quantity,
                    Source_Type = entry.Source_Type,
                    Source_Document_No = entry.Source_Document_No,
                    Source_Line_No = entry.Source_Line_No,
                    Supply_Document_No = orderNo,
                    Supply_Line_No = orderLineNo,
                    Parent_Entry_No = entry.Entry_No,
                    Created_By = user,
                    Created_Date = now,
                    Status_Changed_By = user,
                    Status_Changed_Date = now
                });
            }

            await _context.SaveChangesAsync();

            return demand;
        }

        private Task<List<ReservationEntry>> OpenWorksheetEntriesAsync(
            string worksheetCode, List<int> lineNos) =>
            _context.ReservationEntries
                .AsNoTracking()
                .Where(e => e.Status == ReservationStatus.Open
                            && e.Reservation_Type == ReservationType.Worksheet
                            && e.Supply_Document_No == worksheetCode
                            && e.Supply_Line_No != null
                            && lineNos.Contains(e.Supply_Line_No.Value))
                .ToListAsync();

        private Task<List<RequirementWorksheetLine>> SelectedLinesAsync(
            string worksheetCode, IReadOnlyCollection<int>? lineNos)
        {
            var query = _context.RequirementWorksheetLines
                .AsNoTracking()
                .Where(l => l.Worksheet_Code == worksheetCode);

            // No ticks means the whole worksheet - the button says so before it is pressed.
            if (lineNos != null && lineNos.Count > 0)
            {
                var wanted = lineNos.ToList();

                query = query.Where(l => wanted.Contains(l.Line_No));
            }

            return query.OrderBy(l => l.Line_No).ToListAsync();
        }

        /// <summary>
        /// Why this line cannot become an order line - or null when it can. A reason is
        /// never fatal to the run: the others go ahead and this one is listed.
        /// </summary>
        private async Task<string?> WhyNotAsync(RequirementWorksheetLine line)
        {
            if (string.IsNullOrWhiteSpace(line.Vendor_No))
            {
                return "Chybí dodavatel.";
            }

            if (line.Quantity <= 0m)
            {
                return "Množství je 0.";
            }

            if (string.IsNullOrWhiteSpace(line.Item_No))
            {
                return "Chybí zboží.";
            }

            // ForVendorAsync is null for unknown and for blocked alike, so the two are told
            // apart here rather than reported as one.
            var vendor = await _context.Vendors
                .AsNoTracking()
                .FirstOrDefaultAsync(v => v.No_ == line.Vendor_No);

            if (vendor == null)
            {
                return $"Dodavatel {line.Vendor_No} neexistuje.";
            }

            if (vendor.Blocked == 1)
            {
                return $"Dodavatel {line.Vendor_No} je blokovaný.";
            }

            var item = await _context.Items
                .AsNoTracking()
                .FirstOrDefaultAsync(i => i.Code == line.Item_No);

            if (item == null)
            {
                return $"Zboží {line.Item_No} neexistuje.";
            }

            if (item.Blocked == true)
            {
                return $"Zboží {line.Item_No} je blokované.";
            }

            if (string.IsNullOrWhiteSpace(line.Location_Code))
            {
                return "Chybí lokace.";
            }

            return null;
        }

        private static IEnumerable<IGrouping<WorksheetGroupKey, RequirementWorksheetLine>> GroupLines(
            IEnumerable<RequirementWorksheetLine> lines) =>
            lines
                .GroupBy(l => new WorksheetGroupKey(
                    l.Vendor_No ?? "", l.Location_Code ?? "", l.Purch_Order_Type ?? ""))
                .OrderBy(g => g.Key.Vendor_No)
                .ThenBy(g => g.Key.Location_Code)
                .ThenBy(g => g.Key.Purch_Order_Type);

        private static bool SameGroup(RequirementWorksheetLine line, WorksheetGroupKey key) =>
            (line.Vendor_No ?? "") == key.Vendor_No
            && (line.Location_Code ?? "") == key.Location_Code
            && (line.Purch_Order_Type ?? "") == key.Purch_Order_Type;

        /// <summary>
        /// One order's worth: the same vendor, the same place it is delivered to, and the
        /// same kind of order. Mixing a customer's part into a stock replenishment would
        /// make the order unreadable for whoever has to chase it.
        /// </summary>
        private sealed record WorksheetGroupKey(
            string Vendor_No, string Location_Code, string Purch_Order_Type);
    }
}
