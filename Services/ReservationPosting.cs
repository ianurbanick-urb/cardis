using CARDIS.Data;
using CARDIS.Models;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Services
{
    /// <summary>
    /// The handful of statements every reservation-aware path shares: how supply is locked,
    /// how a cached Reserved_Quantity is recomputed, and how an entry is closed or split when
    /// part of it is used up.
    ///
    /// It exists so there is exactly one answer to "in what order are the locks taken".
    /// Reserving, cancelling, shipping, receiving and every other stock movement call these
    /// methods and nothing else, in this order:
    ///
    ///     1. Item_Ledger_Entry layers   (<see cref="LockOpenLayersAsync"/>)
    ///     2. Purchase_Line order lines  (<see cref="LockOutstandingPurchaseLinesAsync"/>)
    ///     3. Sales_Invoice_Line lines   (<see cref="LockSalesLinesAsync"/>)
    ///
    /// A path that needs a value before it can name what to lock reads it without a lock
    /// first and checks it again once the locks are held.
    ///
    /// Every method here must be called inside an already-open transaction: the caller
    /// commits or rolls back whatever else it does in the same posting.
    /// </summary>
    public static class ReservationPosting
    {
        /// <summary>
        /// The open layers of an item at a location, locked. Ordered by Entry_No, which is
        /// the lock order - FIFO is a business question and is applied by the caller with
        /// <see cref="InFifoOrder"/>, not by the statement that takes the locks.
        /// </summary>
        public static Task<List<ItemLedgerEntry>> LockOpenLayersAsync(
            CardisDbContext context, string itemNo, string locationCode) =>
            context.ItemLedgerEntries
                .FromSqlInterpolated($@"
                    SELECT * FROM Item_Ledger_Entry WITH (UPDLOCK, ROWLOCK)
                    WHERE Item_No = {itemNo} AND Location_Code = {locationCode} AND Is_Open = 1
                    ORDER BY Entry_No")
                .ToListAsync();

        /// <summary>Oldest layer first, entry number to break a tie: the FIFO the dealer means.</summary>
        public static IEnumerable<ItemLedgerEntry> InFifoOrder(IEnumerable<ItemLedgerEntry> layers) =>
            layers.OrderBy(layer => layer.Posting_Date).ThenBy(layer => layer.Entry_No);

        /// <summary>The order lines still owing this item to this location, locked.</summary>
        public static Task<List<PurchaseLine>> LockOutstandingPurchaseLinesAsync(
            CardisDbContext context, string itemNo, string locationCode) =>
            context.PurchaseLines
                .FromSqlInterpolated($@"
                    SELECT pl.* FROM Purchase_Line pl WITH (UPDLOCK, ROWLOCK)
                    JOIN Purchase_Header ph
                      ON ph.Document_Type = pl.Document_Type AND ph.No_ = pl.Document_No
                    WHERE pl.Document_Type = 'Order'
                      AND pl.Type = 'Item'
                      AND pl.No_ = {itemNo}
                      AND COALESCE(pl.Location_Code, ph.Location_Code) = {locationCode}
                      AND ISNULL(ph.Status, '') <> 'Converted'
                      AND ISNULL(pl.Quantity, 0) - ISNULL(pl.Quantity_Received, 0) > 0
                    ORDER BY pl.Document_No, pl.Line_No")
                .ToListAsync();

        /// <summary>One purchase order line, locked - for the paths that know which one.</summary>
        public static async Task<PurchaseLine?> LockPurchaseLineAsync(
            CardisDbContext context, string documentNo, int lineNo) =>
            (await context.PurchaseLines
                .FromSqlInterpolated($@"
                    SELECT * FROM Purchase_Line WITH (UPDLOCK, ROWLOCK)
                    WHERE Document_Type = 'Order' AND Document_No = {documentNo} AND Line_No = {lineNo}")
                .ToListAsync())
            .FirstOrDefault();

        /// <summary>The order's demand lines, locked. The last lock any path takes.</summary>
        public static Task<List<SalesInvoiceLine>> LockSalesLinesAsync(
            CardisDbContext context, string documentNo) =>
            context.SalesInvoiceLines
                .FromSqlInterpolated($@"
                    SELECT * FROM Sales_Invoice_Line WITH (UPDLOCK, ROWLOCK)
                    WHERE Document_Type = 'Order' AND Document_No = {documentNo}
                    ORDER BY Line_No")
                .ToListAsync();

        public static async Task<SalesInvoiceLine?> LockSalesLineAsync(
            CardisDbContext context, string documentNo, int lineNo) =>
            (await LockSalesLinesAsync(context, documentNo)).FirstOrDefault(l => l.Line_No == lineNo);

        /// <summary>
        /// A worksheet's lines, locked. Last in the order, after the demand lines: two people
        /// reserving different parts at the same moment would otherwise both read the same
        /// highest line number and collide on the key.
        /// </summary>
        public static Task<List<RequirementWorksheetLine>> LockWorksheetLinesAsync(
            CardisDbContext context, string worksheetCode) =>
            context.RequirementWorksheetLines
                .FromSqlInterpolated($@"
                    SELECT * FROM Requirement_Worksheet_Line WITH (UPDLOCK, ROWLOCK)
                    WHERE Worksheet_Code = {worksheetCode}
                    ORDER BY Line_No")
                .ToListAsync();

        // --------------------------------------------------------------------
        // Using a reservation up
        // --------------------------------------------------------------------

        /// <summary>
        /// Takes <paramref name="quantity"/> out of an open entry because the goods it promised
        /// have been shipped, or because the promise has moved to another supply.
        ///
        /// Used in full, the entry itself closes. Used in part, it splits: the part that is
        /// gone becomes a new Closed entry pointing back at the original through
        /// Parent_Entry_No, and the original stays Open with what is left. Either way the
        /// history reads forwards - no row is ever rewritten out of existence.
        ///
        /// Returns the Closed entry, which is what a caller that re-points the promise hangs
        /// the next link off.
        /// </summary>
        public static ReservationEntry CloseOrSplit(
            CardisDbContext context, ReservationEntry entry, decimal quantity,
            string user, DateTime now)
        {
            if (quantity >= entry.Quantity)
            {
                entry.Status = ReservationStatus.Closed;
                entry.Status_Changed_By = user;
                entry.Status_Changed_Date = now;

                return entry;
            }

            var closed = new ReservationEntry
            {
                Status = ReservationStatus.Closed,
                Reservation_Type = entry.Reservation_Type,
                Item_No = entry.Item_No,
                Location_Code = entry.Location_Code,
                Quantity = quantity,
                Source_Type = entry.Source_Type,
                Source_Document_No = entry.Source_Document_No,
                Source_Line_No = entry.Source_Line_No,
                Supply_Entry_No = entry.Supply_Entry_No,
                Supply_Document_No = entry.Supply_Document_No,
                Supply_Line_No = entry.Supply_Line_No,
                Parent_Entry_No = entry.Entry_No,
                Created_By = entry.Created_By,
                Created_Date = entry.Created_Date,
                Status_Changed_By = user,
                Status_Changed_Date = now
            };

            context.ReservationEntries.Add(closed);

            entry.Quantity -= quantity;

            return closed;
        }

        /// <summary>
        /// A promise that was waiting for a purchase order and is now waiting on the shelf:
        /// a new Open entry of type Stock on the layer the receipt made, for the same demand,
        /// hanging off the entry that was just closed.
        /// </summary>
        public static ReservationEntry TransferToLayer(
            CardisDbContext context, ReservationEntry closedSupplyEntry, decimal quantity,
            int layerEntryNo, string user, DateTime now)
        {
            var moved = new ReservationEntry
            {
                Status = ReservationStatus.Open,
                Reservation_Type = ReservationType.Stock,
                Item_No = closedSupplyEntry.Item_No,
                Location_Code = closedSupplyEntry.Location_Code,
                Quantity = quantity,
                Source_Type = closedSupplyEntry.Source_Type,
                Source_Document_No = closedSupplyEntry.Source_Document_No,
                Source_Line_No = closedSupplyEntry.Source_Line_No,
                Supply_Entry_No = layerEntryNo,
                Parent_Entry_No = closedSupplyEntry.Entry_No,
                Created_By = user,
                Created_Date = now,
                Status_Changed_By = user,
                Status_Changed_Date = now
            };

            context.ReservationEntries.Add(moved);

            return moved;
        }

        // --------------------------------------------------------------------
        // The cached sums
        // --------------------------------------------------------------------

        public static Task<int> RecalculateSalesLineAsync(
            CardisDbContext context, string documentNo, int lineNo) =>
            context.Database.ExecuteSqlInterpolatedAsync($@"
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
                  AND line.Document_No = {documentNo}
                  AND line.Line_No = {lineNo}
                  AND line.Reserved_Quantity <> ISNULL(sum_of.Quantity, 0)");

        public static Task<int> RecalculateLayerAsync(CardisDbContext context, int entryNo) =>
            context.Database.ExecuteSqlInterpolatedAsync($@"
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
                WHERE layer.Entry_No = {entryNo}
                  AND layer.Reserved_Quantity <> ISNULL(sum_of.Quantity, 0)");

        /// <summary>
        /// A worksheet line's two cached figures. Reserved_Quantity is the sum of the open
        /// Worksheet entries that name it, and Quantity is that plus whatever the buyer added
        /// on top - which is the number an order will eventually be placed for.
        /// </summary>
        public static Task<int> RecalculateWorksheetLineAsync(
            CardisDbContext context, string worksheetCode, int lineNo) =>
            context.Database.ExecuteSqlInterpolatedAsync($@"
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
                WHERE line.Worksheet_Code = {worksheetCode}
                  AND line.Line_No = {lineNo}
                  AND (line.Reserved_Quantity <> ISNULL(sum_of.Quantity, 0)
                       OR line.Quantity <> ISNULL(sum_of.Quantity, 0) + line.Extra_Quantity)");

        /// <summary>
        /// A worksheet line that came off a reservation and has nothing left to ask for is
        /// deleted. The line is working data - the reason it existed was the promise, and the
        /// promise is recorded in the entries, which stay. A line somebody typed, or one with
        /// quantity added on top, is theirs to remove and is left alone.
        /// </summary>
        public static Task<int> DropEmptyReservationLineAsync(
            CardisDbContext context, string worksheetCode, int lineNo) =>
            context.Database.ExecuteSqlInterpolatedAsync($@"
                DELETE FROM Requirement_Worksheet_Line
                WHERE Worksheet_Code = {worksheetCode}
                  AND Line_No = {lineNo}
                  AND [Source] = 'Reservation'
                  AND Reserved_Quantity = 0
                  AND Extra_Quantity = 0");

        public static Task<int> RecalculatePurchaseLineAsync(
            CardisDbContext context, string documentNo, int lineNo) =>
            context.Database.ExecuteSqlInterpolatedAsync($@"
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
                  AND line.Document_No = {documentNo}
                  AND line.Line_No = {lineNo}
                  AND line.Reserved_Quantity <> ISNULL(sum_of.Quantity, 0)");

        /// <summary>
        /// Recomputes the cached sums of exactly the rows a transaction touched. Deliberately
        /// not scoped by item: updating every row of the item would reach rows another
        /// transaction holds, which is a deadlock between two people working on the same part,
        /// not a safety measure.
        /// </summary>
        public static async Task RecalculateTouchedAsync(
            CardisDbContext context, IEnumerable<ReservationEntry> entries)
        {
            var touched = entries.ToList();

            foreach (var layerEntryNo in touched
                .Where(e => e.Supply_Entry_No.HasValue)
                .Select(e => e.Supply_Entry_No!.Value)
                .Distinct()
                .OrderBy(entryNo => entryNo))
            {
                await RecalculateLayerAsync(context, layerEntryNo);
            }

            foreach (var supply in touched
                .Where(e => e.Reservation_Type == ReservationType.PurchaseLine
                            && e.Supply_Document_No != null && e.Supply_Line_No.HasValue)
                .Select(e => new { Document_No = e.Supply_Document_No!, Line_No = e.Supply_Line_No!.Value })
                .Distinct()
                .OrderBy(key => key.Document_No, StringComparer.Ordinal)
                .ThenBy(key => key.Line_No))
            {
                await RecalculatePurchaseLineAsync(context, supply.Document_No, supply.Line_No);
            }

            foreach (var supply in touched
                .Where(e => e.Reservation_Type == ReservationType.Worksheet
                            && e.Supply_Document_No != null && e.Supply_Line_No.HasValue)
                .Select(e => new { Document_No = e.Supply_Document_No!, Line_No = e.Supply_Line_No!.Value })
                .Distinct()
                .OrderBy(key => key.Document_No, StringComparer.Ordinal)
                .ThenBy(key => key.Line_No))
            {
                await RecalculateWorksheetLineAsync(context, supply.Document_No, supply.Line_No);
                await DropEmptyReservationLineAsync(context, supply.Document_No, supply.Line_No);
            }

            foreach (var demand in touched
                .Where(e => e.Source_Type == ReservationSourceType.SalesLine)
                .Select(e => new { e.Source_Document_No, e.Source_Line_No })
                .Distinct()
                .OrderBy(key => key.Source_Document_No, StringComparer.Ordinal)
                .ThenBy(key => key.Source_Line_No))
            {
                await RecalculateSalesLineAsync(context, demand.Source_Document_No, demand.Source_Line_No);
            }

            ReloadCachedColumns(context);
        }

        /// <summary>
        /// The updates above went around the change tracker; anything already loaded would
        /// otherwise still show the old number to whoever asked for it next.
        /// </summary>
        public static void ReloadCachedColumns(CardisDbContext context)
        {
            foreach (var entry in context.ChangeTracker.Entries()
                .Where(e => e.Entity is SalesInvoiceLine or PurchaseLine or ItemLedgerEntry
                            or RequirementWorksheetLine)
                .Where(e => e.State == EntityState.Unchanged)
                .ToList())
            {
                entry.Reload();
            }
        }

        // --------------------------------------------------------------------
        // Deadlocks
        // --------------------------------------------------------------------

        /// <summary>
        /// Two people working on the same part at the same second is the normal case at a
        /// parts counter, not an incident: one of them can be picked as the deadlock victim,
        /// and that one simply runs again on the state the other left behind.
        /// </summary>
        public const int DeadlockAttempts = 3;

        public static bool IsDeadlock(Exception exception)
        {
            for (var current = exception; current != null; current = current.InnerException)
            {
                if (current is SqlException sql && sql.Number == 1205)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Runs a posting and gives a deadlock victim another go from the top. Everything the
        /// failed attempt loaded was read under locks that are gone, so the change tracker is
        /// emptied before the retry.
        /// </summary>
        public static async Task<T> RetryOnDeadlockAsync<T>(CardisDbContext context, Func<Task<T>> body)
        {
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    return await body();
                }
                catch (Exception exception) when (IsDeadlock(exception) && attempt < DeadlockAttempts)
                {
                    context.ChangeTracker.Clear();
                }
            }
        }
    }
}
