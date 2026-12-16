using CARDIS.Data;
using CARDIS.Models;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Services
{
    /// <summary>
    /// What a location holds and what of it is still free, split into goods on hand and goods
    /// on their way. Reserved is read from the reservation entries themselves, not from the
    /// cached Reserved_Quantity columns, so the figures are right even when a column drifted.
    /// </summary>
    public sealed record ReservationAvailability(
        string ItemNo,
        string LocationCode,
        decimal StockQuantity,
        decimal StockReserved,
        decimal IncomingQuantity,
        decimal IncomingReserved)
    {
        public decimal StockAvailable => StockQuantity - StockReserved;
        public decimal IncomingAvailable => IncomingQuantity - IncomingReserved;
    }

    /// <summary>
    /// The outcome of one Reserve call: how much came from each supply, what could not be
    /// covered at all, and the entries written. Not covered is not a failure - the requisition
    /// worksheet is what will answer for it, in the next phase.
    /// </summary>
    public sealed record ReservationResult(
        bool Success,
        string? ErrorMessage,
        decimal ReservedFromStock,
        decimal ReservedFromPurchase,
        decimal ReservedToWorksheet,
        decimal NotCovered,
        IReadOnlyList<ReservationEntry> Entries)
    {
        public decimal ReservedTotal => ReservedFromStock + ReservedFromPurchase + ReservedToWorksheet;

        /// <summary>Which worksheet line the uncovered part was written onto, when it was.</summary>
        public string? Worksheet_Code { get; init; }

        public int? Worksheet_Line_No { get; init; }

        public static ReservationResult Failed(string message) =>
            new(false, message, 0m, 0m, 0m, 0m, Array.Empty<ReservationEntry>());
    }

    public sealed record ReservationCancelResult(
        bool Success,
        string? ErrorMessage,
        int CanceledCount,
        decimal CanceledQuantity)
    {
        public static ReservationCancelResult Failed(string message) => new(false, message, 0, 0m);
    }

    /// <summary>
    /// One place where a cached Reserved_Quantity disagrees with the entries, or where a layer
    /// promises more than it holds. <see cref="CanRecalculate"/> is false for the second kind:
    /// recomputing the column will not make the over-promise go away, somebody has to decide
    /// which reservation loses.
    /// </summary>
    public sealed record ReservationConsistencyIssue(
        string Kind,
        string Target,
        string ItemNo,
        decimal Stored,
        decimal Expected,
        bool CanRecalculate,
        string Message);

    public interface IReservationService
    {
        Task<ReservationAvailability> GetAvailabilityAsync(string? itemNo, string? locationCode);

        Task<ReservationResult> ReserveAsync(
            string sourceType, string documentNo, int lineNo, string mode, decimal? quantity = null);

        Task<ReservationCancelResult> CancelAsync(
            string sourceType, string documentNo, int lineNo, int? entryNo = null);

        /// <summary>
        /// The one sentence a line action has to hear before it changes anything. Null means
        /// go ahead; anything else is the refusal to show the user. Pass newQuantity = null
        /// for a deletion.
        /// </summary>
        Task<string?> CheckLineChangeAsync(
            string sourceType, string documentNo, int lineNo, decimal? newQuantity);

        /// <summary>Same question for a whole document - deleting an order with reserved lines.</summary>
        Task<string?> CheckDocumentChangeAsync(string sourceType, string documentNo);

        /// <summary>
        /// The same question from the supply side: may this purchase order line be cut down
        /// or deleted? Null means go ahead; otherwise the refusal names the sales order that
        /// is waiting for the goods, because that is who the user has to go and talk to.
        /// Pass newQuantity = null for a deletion.
        /// </summary>
        Task<string?> CheckPurchaseLineChangeAsync(string documentNo, int lineNo, decimal? newQuantity);

        Task<int> RecalculateReservedQuantitiesAsync(string? itemNo = null);

        Task<IReadOnlyList<ReservationConsistencyIssue>> CheckConsistencyAsync(string? itemNo = null);

        /// <summary>
        /// Runs the consistency check over the items a posting touched and writes anything it
        /// finds to the log. Called once a posting has committed, so a path that got the
        /// arithmetic wrong says so on the first document it spoils, instead of being found
        /// weeks later by somebody counting a shelf.
        /// </summary>
        Task AuditAfterPostingAsync(string documentNo, IEnumerable<string?> itemNos);
    }

    /// <summary>
    /// Reservations: promising a particular kept or expected piece of stock to a particular
    /// document line.
    ///
    /// Three rules hold the whole thing together, and every method here follows them:
    ///
    /// 1. The entries are the truth. Reserved_Quantity on a layer, an order line or a purchase
    ///    line is a cached sum, always recomputed from the open entries inside the same
    ///    transaction - never incremented or decremented. A crash mid-way therefore cannot
    ///    leave a number that quietly lies.
    /// 2. Nothing is deleted. Fulfilling or re-pointing closes an entry, a user dropping it
    ///    cancels it, and both record who and when.
    /// 3. Supply is taken under a lock, always through <see cref="ReservationPosting"/> and
    ///    always in its order - layers, then purchase lines, then sales lines - which is the
    ///    same order shipping and receiving use. The free quantity is worked out again after
    ///    the lock is held, so two salespeople reserving the same part at the same moment
    ///    cannot both win.
    /// </summary>
    public class ReservationService : IReservationService
    {
        private readonly CardisDbContext _context;
        private readonly ICurrentUserService _currentUser;
        private readonly IRequirementWorksheetService _worksheets;
        private readonly ILogger<ReservationService> _logger;
        private readonly IHostEnvironment _environment;

        public ReservationService(
            CardisDbContext context,
            ICurrentUserService currentUser,
            IRequirementWorksheetService worksheets,
            ILogger<ReservationService> logger,
            IHostEnvironment environment)
        {
            _context = context;
            _currentUser = currentUser;
            _worksheets = worksheets;
            _logger = logger;
            _environment = environment;
        }

        public async Task AuditAfterPostingAsync(string documentNo, IEnumerable<string?> itemNos)
        {
            var items = itemNos
                .Where(no => !string.IsNullOrWhiteSpace(no))
                .Select(no => no!.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (items.Count == 0)
            {
                return;
            }

            try
            {
                var issues = new List<ReservationConsistencyIssue>();

                foreach (var item in items)
                {
                    issues.AddRange(await CheckConsistencyAsync(item));
                }

                if (issues.Count == 0)
                {
                    // Worth a line while developing, where it is the running confirmation that
                    // the posting paths and the entries still agree.
                    if (_environment.IsDevelopment())
                    {
                        _logger.LogInformation(
                            "Rezervace: kontrola po zaúčtování {DocumentNo} ({ItemCount} položek) je v pořádku.",
                            documentNo, items.Count);
                    }

                    return;
                }

                foreach (var issue in issues)
                {
                    _logger.LogError(
                        "Rezervace: nekonzistence po zaúčtování {DocumentNo} - {Kind} {Target} ({ItemNo}): {Message}",
                        documentNo, issue.Kind, issue.Target, issue.ItemNo, issue.Message);
                }
            }
            catch (Exception exception)
            {
                // The posting is already committed. A check that cannot run is a fault in the
                // check, and must not turn a good posting into an error for the user.
                _logger.LogError(exception,
                    "Rezervace: kontrolu po zaúčtování {DocumentNo} se nepodařilo provést.",
                    documentNo);
            }
        }

        /// <summary>Shown wherever a line cannot be touched because somebody is counting on it.</summary>
        public const string LineHasReservationMessage = "Řádek má rezervaci, nejdřív ji zrušte.";

        // --------------------------------------------------------------------
        // Availability
        // --------------------------------------------------------------------

        public async Task<ReservationAvailability> GetAvailabilityAsync(string? itemNo, string? locationCode)
        {
            var item = (itemNo ?? "").Trim();
            var location = (locationCode ?? "").Trim();

            if (item.Length == 0 || location.Length == 0)
            {
                return new ReservationAvailability(item, location, 0m, 0m, 0m, 0m);
            }

            var stockQuantity = await _context.ItemLedgerEntries
                .Where(e => e.Item_No == item && e.Location_Code == location && e.Is_Open)
                .SumAsync(e => (decimal?)e.Remaining_Quantity) ?? 0m;

            var stockReserved = await OpenEntries()
                .Where(e => e.Reservation_Type == ReservationType.Stock
                            && e.Item_No == item && e.Location_Code == location)
                .SumAsync(e => (decimal?)e.Quantity) ?? 0m;

            var incomingQuantity = await OutstandingPurchaseLines(item, location)
                .SumAsync(x => (decimal?)((x.Quantity ?? 0m) - (x.Quantity_Received ?? 0m))) ?? 0m;

            var incomingReserved = await OpenEntries()
                .Where(e => e.Reservation_Type == ReservationType.PurchaseLine
                            && e.Item_No == item && e.Location_Code == location)
                .SumAsync(e => (decimal?)e.Quantity) ?? 0m;

            return new ReservationAvailability(
                item, location, stockQuantity, stockReserved, incomingQuantity, incomingReserved);
        }

        private IQueryable<ReservationEntry> OpenEntries() =>
            _context.ReservationEntries.Where(e => e.Status == ReservationStatus.Open);

        /// <summary>
        /// Purchase order lines still waiting for goods: an open order, an item line, this item
        /// at this location, something left to receive. The location of a line that has none of
        /// its own is the header's, the same reading the receipt work queue uses.
        /// </summary>
        private IQueryable<PurchaseLine> OutstandingPurchaseLines(string itemNo, string locationCode) =>
            from line in _context.PurchaseLines
            join header in _context.PurchaseHeaders
                on new { Type = line.Document_Type, No = line.Document_No }
                equals new { Type = header.Document_Type, No = header.No_ }
            where line.Document_Type == "Order"
                  && line.Type == DocumentLineTypes.Item
                  && line.No_ == itemNo
                  && (line.Location_Code ?? header.Location_Code) == locationCode
                  && header.Status != PurchaseOrderStatus.Converted
                  && (line.Quantity ?? 0m) - (line.Quantity_Received ?? 0m) > 0m
            select line;

        // --------------------------------------------------------------------
        // Transactions
        // --------------------------------------------------------------------

        /// <summary>
        /// Runs the body in a transaction of its own, unless the caller already opened one, and
        /// gives a deadlock victim another go from the top. A result the body reports as failed
        /// rolls the transaction back, so a refused reservation leaves nothing behind.
        /// </summary>
        private async Task<T> InTransactionAsync<T>(Func<Task<T>> body, Func<T, bool> succeeded)
        {
            for (var attempt = 1; ; attempt++)
            {
                if (_context.Database.CurrentTransaction != null)
                {
                    return await body();
                }

                await using var transaction = await _context.Database.BeginTransactionAsync();

                try
                {
                    var result = await body();

                    if (succeeded(result))
                    {
                        await transaction.CommitAsync();
                    }
                    else
                    {
                        await transaction.RollbackAsync();
                    }

                    return result;
                }
                catch (Exception exception)
                    when (ReservationPosting.IsDeadlock(exception)
                          && attempt < ReservationPosting.DeadlockAttempts)
                {
                    await transaction.RollbackAsync();

                    // Everything this attempt loaded was read under locks that are now gone.
                    _context.ChangeTracker.Clear();
                }
                catch
                {
                    await transaction.RollbackAsync();
                    throw;
                }
            }
        }

        // --------------------------------------------------------------------
        // Reserve
        // --------------------------------------------------------------------

        public async Task<ReservationResult> ReserveAsync(
            string sourceType, string documentNo, int lineNo, string mode, decimal? quantity = null)
        {
            if (!string.Equals(sourceType, ReservationSourceType.SalesLine, StringComparison.OrdinalIgnoreCase))
            {
                return ReservationResult.Failed(
                    $"Rezervovat zatím umí jen řádek prodejní objednávky, ne '{sourceType}'.");
            }

            if (!ReservationMode.All.Contains(mode, StringComparer.OrdinalIgnoreCase))
            {
                return ReservationResult.Failed($"Neznámý režim rezervace '{mode}'.");
            }

            if (quantity.HasValue && quantity.Value <= 0m)
            {
                return ReservationResult.Failed("Rezervované množství musí být kladné.");
            }

            return await InTransactionAsync(
                () => ReserveCoreAsync(documentNo, lineNo, mode, quantity),
                result => result.Success);
        }

        private async Task<ReservationResult> ReserveCoreAsync(
            string documentNo, int lineNo, string mode, decimal? quantity)
        {
            // Which layers to lock is only knowable from the line, so the line is read once
            // without a lock, the locks are then taken in ReservationPosting's order - layers,
            // purchase lines, demand line - and the line is read again under its lock. Nothing
            // is decided on the first reading.
            var preview = await _context.SalesInvoiceLines
                .AsNoTracking()
                .FirstOrDefaultAsync(l => l.Document_Type == "Order"
                                          && l.Document_No == documentNo
                                          && l.Line_No == lineNo);

            if (preview == null)
            {
                return ReservationResult.Failed(
                    $"Řádek {lineNo} prodejní objednávky {documentNo} neexistuje.");
            }

            var header = await _context.SalesInvoiceHeaders
                .FirstOrDefaultAsync(h => h.Document_Type == "Order" && h.Document_No == documentNo);

            if (header == null)
            {
                return ReservationResult.Failed($"Prodejní objednávka {documentNo} neexistuje.");
            }

            if (SalesOrderStatus.IsLocked(header.Status))
            {
                return ReservationResult.Failed(
                    $"Objednávka {documentNo} je ve stavu {header.Status} a nelze ji dál upravovat.");
            }

            var itemNo = (preview.No_ ?? "").Trim();
            var location = (preview.Location_Code ?? header.Location_Code ?? "").Trim();

            if (!string.Equals(preview.Type, DocumentLineTypes.Item, StringComparison.OrdinalIgnoreCase))
            {
                return ReservationResult.Failed("Rezervovat lze jen řádek typu Item (zboží).");
            }

            if (itemNo.Length == 0)
            {
                return ReservationResult.Failed("Řádek nemá vyplněné zboží.");
            }

            if (location.Length == 0)
            {
                return ReservationResult.Failed("Řádek nemá lokaci - bez ní není co rezervovat.");
            }

            var layers = await ReservationPosting.LockOpenLayersAsync(_context, itemNo, location);
            var purchaseLines = await ReservationPosting.LockOutstandingPurchaseLinesAsync(
                _context, itemNo, location);
            var line = await ReservationPosting.LockSalesLineAsync(_context, documentNo, lineNo);

            if (line == null)
            {
                return ReservationResult.Failed(
                    $"Řádek {lineNo} prodejní objednávky {documentNo} neexistuje.");
            }

            // Read without a lock a moment ago, so it could have been retyped in between.
            if ((line.No_ ?? "").Trim() != itemNo
                || ((line.Location_Code ?? header.Location_Code ?? "").Trim()) != location)
            {
                return ReservationResult.Failed(
                    "Řádek se mezitím změnil - otevřete doklad znovu a rezervaci opakujte.");
            }

            var outstanding = (line.Quantity ?? 0m) - (line.Quantity_Shipped ?? 0m);

            if (outstanding <= 0m)
            {
                return ReservationResult.Failed("Řádek nemá nevydané množství - rezervovat není co.");
            }

            var alreadyReserved = await OpenEntriesOfLine(documentNo, lineNo)
                .SumAsync(e => (decimal?)e.Quantity) ?? 0m;

            var requested = quantity ?? (outstanding - alreadyReserved);

            if (requested <= 0m)
            {
                return ReservationResult.Failed(
                    $"Řádek už je celý rezervovaný ({alreadyReserved} z {outstanding}).");
            }

            if (alreadyReserved + requested > outstanding)
            {
                return ReservationResult.Failed(
                    $"Rezervovat lze nejvýš nevydané množství řádku: {outstanding}, "
                    + $"z toho už rezervováno {alreadyReserved}.");
            }

            var now = DateTime.Now;
            var user = _currentUser.UserName;
            var created = new List<ReservationEntry>();
            var remaining = requested;
            var fromStock = 0m;
            var fromPurchase = 0m;

            // Both worksheet modes skip the shelf and open orders: the point of either is the
            // part the customer is to get new, not whatever happens to be lying around.
            var stockAndPurchase = !ReservationMode.IsWorksheetOnly(mode);

            if (stockAndPurchase
                && !string.Equals(mode, ReservationMode.PurchaseOnly, StringComparison.OrdinalIgnoreCase))
            {
                fromStock = await TakeFromStockAsync(
                    layers, itemNo, location, documentNo, lineNo, remaining, now, user, created);

                remaining -= fromStock;
            }

            if (remaining > 0m
                && stockAndPurchase
                && !string.Equals(mode, ReservationMode.StockOnly, StringComparison.OrdinalIgnoreCase))
            {
                fromPurchase = await TakeFromPurchaseAsync(
                    purchaseLines, itemNo, location, documentNo, lineNo, remaining, now, user, created);

                remaining -= fromPurchase;
            }

            var toWorksheet = 0m;
            string? worksheetCode = null;
            int? worksheetLineNo = null;

            // Whatever neither the shelf nor an order could cover becomes a line in the
            // location's worksheet - the queue of what has to be bought. Nothing limits this
            // by availability: the point of the worksheet is precisely the part that is not
            // available, and a promise with nowhere to go is how a customer ends up waiting
            // for something nobody ever ordered.
            if (remaining > 0m
                && !string.Equals(mode, ReservationMode.StockOnly, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(mode, ReservationMode.PurchaseOnly, StringComparison.OrdinalIgnoreCase))
            {
                var placement = await TakeToWorksheetAsync(
                    itemNo, location, documentNo, lineNo, remaining, header, now, user, created,
                    ReservationMode.WorksheetKindOf(mode));

                toWorksheet = placement.Quantity;
                worksheetCode = placement.Worksheet_Code;
                worksheetLineNo = placement.Line_No;
                remaining -= toWorksheet;
            }

            if (created.Count > 0)
            {
                await _context.SaveChangesAsync();
                await ReservationPosting.RecalculateTouchedAsync(_context, created);
            }

            return new ReservationResult(
                true, null, fromStock, fromPurchase, toWorksheet, remaining, created)
            {
                Worksheet_Code = worksheetCode,
                Worksheet_Line_No = worksheetLineNo
            };
        }

        /// <summary>
        /// The part nothing could cover becomes a line in the location's worksheet, and one
        /// reservation entry pointing at that line. Unlike stock and purchase this is never
        /// limited by availability - a worksheet line IS the statement that it is not
        /// available - so the whole remainder goes in, in one entry.
        /// </summary>
        private async Task<(decimal Quantity, string Worksheet_Code, int Line_No)> TakeToWorksheetAsync(
            string itemNo, string location, string documentNo, int lineNo,
            decimal wanted, SalesInvoiceHeader header, DateTime now, string user,
            List<ReservationEntry> created, string kind)
        {
            var worksheet = await _worksheets.EnsureWorksheetAsync(location, kind);

            // The fast queue is URGENT because the mode says so, not because of how whoever
            // set the location up happened to configure that worksheet. The ordinary queue
            // passes nothing and keeps taking the worksheet's own default, as before.
            var orderType = string.Equals(kind, WorksheetKind.Urgent, StringComparison.OrdinalIgnoreCase)
                ? PurchOrderTypeCodes.Urgent
                : null;

            // A sales line carries no date of its own in CARDIS, so when the goods are wanted
            // is the date the whole order was promised for.
            var placement = await _worksheets.FindOrCreateLineAsync(
                worksheet, itemNo, location, RequirementSource.Reservation,
                header.Promised_Delivery_Date, orderType);

            var entry = new ReservationEntry
            {
                Status = ReservationStatus.Open,
                Reservation_Type = ReservationType.Worksheet,
                Item_No = itemNo,
                Location_Code = location,
                Quantity = wanted,
                Source_Type = ReservationSourceType.SalesLine,
                Source_Document_No = documentNo,
                Source_Line_No = lineNo,
                Supply_Document_No = placement.Line.Worksheet_Code,
                Supply_Line_No = placement.Line.Line_No,
                Created_By = user,
                Created_Date = now,
                Status_Changed_By = user,
                Status_Changed_Date = now
            };

            _context.ReservationEntries.Add(entry);
            created.Add(entry);

            return (wanted, placement.Line.Worksheet_Code, placement.Line.Line_No);
        }

        /// <summary>
        /// FIFO over the open layers of the item at the location: oldest posting date first,
        /// entry number to break a tie. Each layer that gives something gets its own entry, so
        /// the promise always names a layer and the cost behind it.
        /// </summary>
        private async Task<decimal> TakeFromStockAsync(
            List<ItemLedgerEntry> layers,
            string itemNo, string location, string documentNo, int lineNo,
            decimal wanted, DateTime now, string user, List<ReservationEntry> created)
        {
            if (layers.Count == 0)
            {
                return 0m;
            }

            // The lock is held now, so what is already promised is read again rather than taken
            // from the cached column - that is what makes two simultaneous reservations safe.
            var entryNos = layers.Select(l => l.Entry_No).ToList();

            var reservedPerLayer = await OpenEntries()
                .Where(e => e.Reservation_Type == ReservationType.Stock
                            && e.Supply_Entry_No != null
                            && entryNos.Contains(e.Supply_Entry_No.Value))
                .GroupBy(e => e.Supply_Entry_No!.Value)
                .Select(g => new { EntryNo = g.Key, Quantity = g.Sum(e => e.Quantity) })
                .ToDictionaryAsync(x => x.EntryNo, x => x.Quantity);

            var remaining = wanted;

            foreach (var layer in ReservationPosting.InFifoOrder(layers))
            {
                if (remaining <= 0m)
                {
                    break;
                }

                reservedPerLayer.TryGetValue(layer.Entry_No, out var reserved);

                var free = layer.Remaining_Quantity - reserved;

                if (free <= 0m)
                {
                    continue;
                }

                var take = Math.Min(free, remaining);

                created.Add(NewEntry(
                    ReservationType.Stock, itemNo, location, take,
                    documentNo, lineNo, now, user,
                    supplyEntryNo: layer.Entry_No));

                remaining -= take;
            }

            return wanted - remaining;
        }

        /// <summary>
        /// Goods on their way, soonest first: expected receipt date, then order number, then
        /// line. A line with no date lands last - an order nobody promised a date for is the
        /// worst thing to promise a customer.
        /// </summary>
        private async Task<decimal> TakeFromPurchaseAsync(
            List<PurchaseLine> candidates,
            string itemNo, string location, string documentNo, int lineNo,
            decimal wanted, DateTime now, string user, List<ReservationEntry> created)
        {
            if (candidates.Count == 0)
            {
                return 0m;
            }

            var documentNos = candidates.Select(l => l.Document_No).Distinct().ToList();

            var reservedPerLine = await OpenEntries()
                .Where(e => e.Reservation_Type == ReservationType.PurchaseLine
                            && e.Supply_Document_No != null
                            && documentNos.Contains(e.Supply_Document_No))
                .GroupBy(e => new { e.Supply_Document_No, e.Supply_Line_No })
                .Select(g => new
                {
                    g.Key.Supply_Document_No,
                    g.Key.Supply_Line_No,
                    Quantity = g.Sum(e => e.Quantity)
                })
                .ToListAsync();

            var reservedLookup = reservedPerLine.ToDictionary(
                x => (x.Supply_Document_No ?? "", x.Supply_Line_No ?? 0), x => x.Quantity);

            var remaining = wanted;

            // The locking statement orders by document and line - that is a lock order, not a
            // business one. Which supply to take first is decided here: soonest expected
            // first, and a line with no expected date last, because an order nobody promised a
            // date for is the worst thing to promise a customer.
            var ordered = candidates
                .OrderBy(l => l.Expected_Receipt_Date.HasValue ? 0 : 1)
                .ThenBy(l => l.Expected_Receipt_Date)
                .ThenBy(l => l.Document_No, StringComparer.Ordinal)
                .ThenBy(l => l.Line_No);

            foreach (var purchaseLine in ordered)
            {
                if (remaining <= 0m)
                {
                    break;
                }

                reservedLookup.TryGetValue((purchaseLine.Document_No, purchaseLine.Line_No), out var reserved);

                var outstanding = (purchaseLine.Quantity ?? 0m) - (purchaseLine.Quantity_Received ?? 0m);
                var free = outstanding - reserved;

                if (free <= 0m)
                {
                    continue;
                }

                var take = Math.Min(free, remaining);

                created.Add(NewEntry(
                    ReservationType.PurchaseLine, itemNo, location, take,
                    documentNo, lineNo, now, user,
                    supplyDocumentNo: purchaseLine.Document_No,
                    supplyLineNo: purchaseLine.Line_No));

                remaining -= take;
            }

            return wanted - remaining;
        }

        private ReservationEntry NewEntry(
            string reservationType, string itemNo, string location, decimal quantity,
            string documentNo, int lineNo, DateTime now, string user,
            int? supplyEntryNo = null, string? supplyDocumentNo = null, int? supplyLineNo = null)
        {
            var entry = new ReservationEntry
            {
                Status = ReservationStatus.Open,
                Reservation_Type = reservationType,
                Item_No = itemNo,
                Location_Code = location,
                Quantity = quantity,
                Source_Type = ReservationSourceType.SalesLine,
                Source_Document_No = documentNo,
                Source_Line_No = lineNo,
                Supply_Entry_No = supplyEntryNo,
                Supply_Document_No = supplyDocumentNo,
                Supply_Line_No = supplyLineNo,
                Created_By = user,
                Created_Date = now,
                // A fresh entry has never had its status changed, so the two stamps agree.
                Status_Changed_By = user,
                Status_Changed_Date = now
            };

            _context.ReservationEntries.Add(entry);

            return entry;
        }

        // --------------------------------------------------------------------
        // Cancel
        // --------------------------------------------------------------------

        public async Task<ReservationCancelResult> CancelAsync(
            string sourceType, string documentNo, int lineNo, int? entryNo = null)
        {
            if (!string.Equals(sourceType, ReservationSourceType.SalesLine, StringComparison.OrdinalIgnoreCase))
            {
                return ReservationCancelResult.Failed(
                    $"Rušit zatím umí jen řádek prodejní objednávky, ne '{sourceType}'.");
            }

            return await InTransactionAsync(
                () => CancelCoreAsync(documentNo, lineNo, entryNo),
                result => result.Success);
        }

        private async Task<ReservationCancelResult> CancelCoreAsync(
            string documentNo, int lineNo, int? entryNo)
        {
            // What to lock is only knowable from the entries, so they are read once without a
            // lock to find the item and location, the locks are taken in ReservationPosting's
            // order, and the entries are read again underneath them.
            var preview = await OpenEntriesOfLine(documentNo, lineNo)
                .AsNoTracking()
                .Select(e => new { e.Item_No, e.Location_Code })
                .Distinct()
                .ToListAsync();

            foreach (var supply in preview
                .OrderBy(x => x.Item_No, StringComparer.Ordinal)
                .ThenBy(x => x.Location_Code, StringComparer.Ordinal))
            {
                await ReservationPosting.LockOpenLayersAsync(_context, supply.Item_No, supply.Location_Code);
                await ReservationPosting.LockOutstandingPurchaseLinesAsync(
                    _context, supply.Item_No, supply.Location_Code);
            }

            await ReservationPosting.LockSalesLineAsync(_context, documentNo, lineNo);

            // Worksheet lines come last in the lock order, the same as when a reservation
            // places one.
            foreach (var worksheetCode in await OpenEntriesOfLine(documentNo, lineNo)
                .AsNoTracking()
                .Where(e => e.Reservation_Type == ReservationType.Worksheet && e.Supply_Document_No != null)
                .Select(e => e.Supply_Document_No!)
                .Distinct()
                .OrderBy(code => code)
                .ToListAsync())
            {
                await ReservationPosting.LockWorksheetLinesAsync(_context, worksheetCode);
            }

            var query = OpenEntriesOfLine(documentNo, lineNo);

            if (entryNo.HasValue)
            {
                query = query.Where(e => e.Entry_No == entryNo.Value);
            }

            var entries = await query.ToListAsync();

            if (entries.Count == 0)
            {
                return ReservationCancelResult.Failed(entryNo.HasValue
                    ? $"Záznam {entryNo} není otevřenou rezervací tohoto řádku."
                    : "Řádek nemá žádnou otevřenou rezervaci.");
            }

            var now = DateTime.Now;
            var user = _currentUser.UserName;

            foreach (var entry in entries)
            {
                // The row stays. Only the state and the stamp change, so it is always
                // answerable who let the goods go and when.
                entry.Status = ReservationStatus.Canceled;
                entry.Status_Changed_By = user;
                entry.Status_Changed_Date = now;
            }

            await _context.SaveChangesAsync();
            await ReservationPosting.RecalculateTouchedAsync(_context, entries);

            return new ReservationCancelResult(
                true, null, entries.Count, entries.Sum(e => e.Quantity));
        }

        private IQueryable<ReservationEntry> OpenEntriesOfLine(string documentNo, int lineNo) =>
            OpenEntries().Where(e => e.Source_Type == ReservationSourceType.SalesLine
                                     && e.Source_Document_No == documentNo
                                     && e.Source_Line_No == lineNo);

        // --------------------------------------------------------------------
        // What a line action has to ask first
        // --------------------------------------------------------------------

        public async Task<string?> CheckLineChangeAsync(
            string sourceType, string documentNo, int lineNo, decimal? newQuantity)
        {
            if (!string.Equals(sourceType, ReservationSourceType.SalesLine, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var reserved = await OpenEntriesOfLine(documentNo, lineNo)
                .SumAsync(e => (decimal?)e.Quantity) ?? 0m;

            if (reserved <= 0m)
            {
                return null;
            }

            // Going down to a quantity that still covers what was promised is nobody's problem;
            // only cutting into the promise, or deleting the line outright, is.
            if (newQuantity.HasValue && newQuantity.Value >= reserved)
            {
                return null;
            }

            return LineHasReservationMessage;
        }

        public async Task<string?> CheckDocumentChangeAsync(string sourceType, string documentNo)
        {
            if (!string.Equals(sourceType, ReservationSourceType.SalesLine, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var reserved = await OpenEntries()
                .Where(e => e.Source_Type == ReservationSourceType.SalesLine
                            && e.Source_Document_No == documentNo)
                .SumAsync(e => (decimal?)e.Quantity) ?? 0m;

            return reserved > 0m ? LineHasReservationMessage : null;
        }

        public async Task<string?> CheckPurchaseLineChangeAsync(
            string documentNo, int lineNo, decimal? newQuantity)
        {
            var open = await OpenEntries()
                .Where(e => e.Reservation_Type == ReservationType.PurchaseLine
                            && e.Supply_Document_No == documentNo
                            && e.Supply_Line_No == lineNo)
                .OrderBy(e => e.Entry_No)
                .Select(e => new { e.Quantity, e.Source_Document_No, e.Source_Line_No })
                .ToListAsync();

            if (open.Count == 0)
            {
                return null;
            }

            var reserved = open.Sum(e => e.Quantity);

            // Cutting the order down to something that still covers every promise made on it
            // is nobody's problem; cutting into a promise, or deleting the line, is.
            if (newQuantity.HasValue && newQuantity.Value >= reserved)
            {
                return null;
            }

            // Named, not counted: the user has to go and talk to whoever is waiting, so the
            // message says which order that is. The oldest promise speaks for the rest.
            var first = open[0];
            var others = open.Select(e => (e.Source_Document_No, e.Source_Line_No)).Distinct().Count() - 1;

            var message = $"Řádek je rezervován pro {first.Source_Document_No} řádek "
                          + $"{first.Source_Line_No}, nejdřív zrušte rezervaci.";

            if (others > 0)
            {
                message += $" (a pro {others} další řádek/řádky)";
            }

            return message;
        }

        // --------------------------------------------------------------------
        // Recalculation and the consistency check
        // --------------------------------------------------------------------

        /// <summary>
        /// The maintenance pass: writes every cached Reserved_Quantity back from the open
        /// entries, for the whole database or for one item. Set-based, and not called from
        /// Reserve or Cancel - they only ever touch their own rows.
        /// </summary>
        public async Task<int> RecalculateReservedQuantitiesAsync(string? itemNo = null)
        {
            var item = string.IsNullOrWhiteSpace(itemNo) ? null : itemNo.Trim();
            var changed = 0;

            changed += await _context.Database.ExecuteSqlInterpolatedAsync($@"
                UPDATE line
                SET Reserved_Quantity = ISNULL(sum_of.Quantity, 0)
                FROM Sales_Invoice_Line line
                OUTER APPLY (
                    SELECT SUM(e.Quantity) AS Quantity
                    FROM Reservation_Entry e
                    WHERE e.[Status] = 'Open'
                      AND e.Source_Type = 'SalesLine'
                      AND e.Source_Document_No = line.Document_No
                      AND e.Source_Line_No = line.Line_No
                ) sum_of
                WHERE line.Document_Type = 'Order'
                  AND ({item} IS NULL OR line.No_ = {item})
                  AND line.Reserved_Quantity <> ISNULL(sum_of.Quantity, 0)");

            changed += await _context.Database.ExecuteSqlInterpolatedAsync($@"
                UPDATE layer
                SET Reserved_Quantity = ISNULL(sum_of.Quantity, 0)
                FROM Item_Ledger_Entry layer
                OUTER APPLY (
                    SELECT SUM(e.Quantity) AS Quantity
                    FROM Reservation_Entry e
                    WHERE e.[Status] = 'Open'
                      AND e.Reservation_Type = 'Stock'
                      AND e.Supply_Entry_No = layer.Entry_No
                ) sum_of
                WHERE ({item} IS NULL OR layer.Item_No = {item})
                  AND layer.Reserved_Quantity <> ISNULL(sum_of.Quantity, 0)");

            changed += await _context.Database.ExecuteSqlInterpolatedAsync($@"
                UPDATE line
                SET Reserved_Quantity = ISNULL(sum_of.Quantity, 0)
                FROM Purchase_Line line
                OUTER APPLY (
                    SELECT SUM(e.Quantity) AS Quantity
                    FROM Reservation_Entry e
                    WHERE e.[Status] = 'Open'
                      AND e.Reservation_Type = 'PurchaseLine'
                      AND e.Supply_Document_No = line.Document_No
                      AND e.Supply_Line_No = line.Line_No
                ) sum_of
                WHERE line.Document_Type = 'Order'
                  AND ({item} IS NULL OR line.No_ = {item})
                  AND line.Reserved_Quantity <> ISNULL(sum_of.Quantity, 0)");

            changed += await _context.Database.ExecuteSqlInterpolatedAsync($@"
                UPDATE line
                SET Reserved_Quantity = ISNULL(sum_of.Quantity, 0),
                    Quantity = ISNULL(sum_of.Quantity, 0) + line.Extra_Quantity
                FROM Requirement_Worksheet_Line line
                OUTER APPLY (
                    SELECT SUM(e.Quantity) AS Quantity
                    FROM Reservation_Entry e
                    WHERE e.[Status] = 'Open'
                      AND e.Reservation_Type = 'Worksheet'
                      AND e.Supply_Document_No = line.Worksheet_Code
                      AND e.Supply_Line_No = line.Line_No
                ) sum_of
                WHERE ({item} IS NULL OR line.Item_No = {item})
                  AND (line.Reserved_Quantity <> ISNULL(sum_of.Quantity, 0)
                       OR line.Quantity <> ISNULL(sum_of.Quantity, 0) + line.Extra_Quantity)");

            // A reservation line the recalculation emptied has no reason to exist any more.
            // Not counted as a fixed value: it is a row that went, not a number that was wrong.
            await _context.Database.ExecuteSqlInterpolatedAsync($@"
                DELETE FROM Requirement_Worksheet_Line
                WHERE [Source] = 'Reservation'
                  AND Reserved_Quantity = 0
                  AND Extra_Quantity = 0
                  AND ({item} IS NULL OR Item_No = {item})");

            ReservationPosting.ReloadCachedColumns(_context);

            return changed;
        }

        public async Task<IReadOnlyList<ReservationConsistencyIssue>> CheckConsistencyAsync(string? itemNo = null)
        {
            var item = string.IsNullOrWhiteSpace(itemNo) ? null : itemNo.Trim();
            var issues = new List<ReservationConsistencyIssue>();

            var lineSums = (await OpenEntries()
                .Where(e => e.Source_Type == ReservationSourceType.SalesLine)
                .GroupBy(e => new { e.Source_Document_No, e.Source_Line_No })
                .Select(g => new
                {
                    g.Key.Source_Document_No,
                    g.Key.Source_Line_No,
                    Quantity = g.Sum(e => e.Quantity)
                })
                .ToListAsync())
                .ToDictionary(x => (x.Source_Document_No, x.Source_Line_No), x => x.Quantity);

            var salesLines = await _context.SalesInvoiceLines
                .AsNoTracking()
                .Where(l => l.Document_Type == "Order" && (item == null || l.No_ == item))
                .Select(l => new { l.Document_No, l.Line_No, l.No_, l.Reserved_Quantity })
                .ToListAsync();

            foreach (var line in salesLines)
            {
                lineSums.TryGetValue((line.Document_No, line.Line_No), out var expected);

                if (line.Reserved_Quantity != expected)
                {
                    issues.Add(new ReservationConsistencyIssue(
                        "Řádek objednávky",
                        $"{line.Document_No} / {line.Line_No}",
                        line.No_ ?? "",
                        line.Reserved_Quantity,
                        expected,
                        true,
                        $"Reserved_Quantity {line.Reserved_Quantity} neodpovídá součtu otevřených rezervací {expected}."));
                }
            }

            var layerSums = (await OpenEntries()
                .Where(e => e.Reservation_Type == ReservationType.Stock && e.Supply_Entry_No != null)
                .GroupBy(e => e.Supply_Entry_No!.Value)
                .Select(g => new { EntryNo = g.Key, Quantity = g.Sum(e => e.Quantity) })
                .ToListAsync())
                .ToDictionary(x => x.EntryNo, x => x.Quantity);

            var layers = await _context.ItemLedgerEntries
                .AsNoTracking()
                .Where(l => item == null || l.Item_No == item)
                .Select(l => new { l.Entry_No, l.Item_No, l.Remaining_Quantity, l.Reserved_Quantity })
                .ToListAsync();

            foreach (var layer in layers)
            {
                layerSums.TryGetValue(layer.Entry_No, out var expected);

                if (layer.Reserved_Quantity != expected)
                {
                    issues.Add(new ReservationConsistencyIssue(
                        "Skladová vrstva",
                        $"ILE {layer.Entry_No}",
                        layer.Item_No,
                        layer.Reserved_Quantity,
                        expected,
                        true,
                        $"Reserved_Quantity {layer.Reserved_Quantity} neodpovídá součtu otevřených rezervací {expected}."));
                }

                // Over-promised: recomputing the column will not fix this one, a reservation
                // has to go. Reported separately so a blind Recalculate cannot hide it.
                if (expected > layer.Remaining_Quantity)
                {
                    issues.Add(new ReservationConsistencyIssue(
                        "Skladová vrstva",
                        $"ILE {layer.Entry_No}",
                        layer.Item_No,
                        expected,
                        layer.Remaining_Quantity,
                        false,
                        $"Rezervováno {expected} převyšuje zbývající množství vrstvy {layer.Remaining_Quantity}."));
                }
            }

            var purchaseSums = (await OpenEntries()
                .Where(e => e.Reservation_Type == ReservationType.PurchaseLine && e.Supply_Document_No != null)
                .GroupBy(e => new { e.Supply_Document_No, e.Supply_Line_No })
                .Select(g => new
                {
                    g.Key.Supply_Document_No,
                    g.Key.Supply_Line_No,
                    Quantity = g.Sum(e => e.Quantity)
                })
                .ToListAsync())
                .ToDictionary(x => (x.Supply_Document_No ?? "", x.Supply_Line_No ?? 0), x => x.Quantity);

            var purchaseLines = await _context.PurchaseLines
                .AsNoTracking()
                .Where(l => l.Document_Type == "Order" && (item == null || l.No_ == item))
                .Select(l => new
                {
                    l.Document_No,
                    l.Line_No,
                    l.No_,
                    l.Reserved_Quantity,
                    Outstanding = (l.Quantity ?? 0m) - (l.Quantity_Received ?? 0m)
                })
                .ToListAsync();

            foreach (var line in purchaseLines)
            {
                purchaseSums.TryGetValue((line.Document_No, line.Line_No), out var expected);

                if (line.Reserved_Quantity != expected)
                {
                    issues.Add(new ReservationConsistencyIssue(
                        "Řádek nákupní objednávky",
                        $"{line.Document_No} / {line.Line_No}",
                        line.No_ ?? "",
                        line.Reserved_Quantity,
                        expected,
                        true,
                        $"Reserved_Quantity {line.Reserved_Quantity} neodpovídá součtu otevřených rezervací {expected}."));
                }

                if (expected > line.Outstanding)
                {
                    issues.Add(new ReservationConsistencyIssue(
                        "Řádek nákupní objednávky",
                        $"{line.Document_No} / {line.Line_No}",
                        line.No_ ?? "",
                        expected,
                        line.Outstanding,
                        false,
                        $"Rezervováno {expected} převyšuje nevyexpedované množství {line.Outstanding}."));
                }
            }

            var worksheetSums = (await OpenEntries()
                .Where(e => e.Reservation_Type == ReservationType.Worksheet && e.Supply_Document_No != null)
                .GroupBy(e => new { e.Supply_Document_No, e.Supply_Line_No })
                .Select(g => new
                {
                    g.Key.Supply_Document_No,
                    g.Key.Supply_Line_No,
                    Quantity = g.Sum(e => e.Quantity)
                })
                .ToListAsync())
                .ToDictionary(x => (x.Supply_Document_No ?? "", x.Supply_Line_No ?? 0), x => x.Quantity);

            var worksheetLines = await _context.RequirementWorksheetLines
                .AsNoTracking()
                .Where(l => item == null || l.Item_No == item)
                .Select(l => new
                {
                    l.Worksheet_Code,
                    l.Line_No,
                    l.Item_No,
                    l.Reserved_Quantity,
                    l.Extra_Quantity,
                    l.Quantity
                })
                .ToListAsync();

            foreach (var line in worksheetLines)
            {
                worksheetSums.TryGetValue((line.Worksheet_Code, line.Line_No), out var expected);

                if (line.Reserved_Quantity != expected)
                {
                    issues.Add(new ReservationConsistencyIssue(
                        "Řádek sešitu požadavků",
                        $"{line.Worksheet_Code} / {line.Line_No}",
                        line.Item_No ?? "",
                        line.Reserved_Quantity,
                        expected,
                        true,
                        $"Reserved_Quantity {line.Reserved_Quantity} neodpovídá součtu otevřených rezervací {expected}."));
                }

                // Quantity is what an order would be placed for, so it being anything other
                // than the two parts added up is the one error nobody would notice by reading
                // the line.
                var total = line.Reserved_Quantity + line.Extra_Quantity;

                if (line.Quantity != total)
                {
                    issues.Add(new ReservationConsistencyIssue(
                        "Řádek sešitu požadavků",
                        $"{line.Worksheet_Code} / {line.Line_No}",
                        line.Item_No ?? "",
                        line.Quantity,
                        total,
                        true,
                        $"Množství {line.Quantity} neodpovídá součtu rezervovaného a navíc ({total})."));
                }
            }

            return issues;
        }
    }
}
