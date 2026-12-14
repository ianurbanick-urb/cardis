using CARDIS.Data;
using CARDIS.Models;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Services
{
    /// <summary>
    /// The document line the goods are leaving for, when that line may have reservations of
    /// its own. Passing it is what tells the consumer "these particular layers are already
    /// this line's, take them first"; leaving it null means the movement has no claim on
    /// anything and may only touch free stock.
    /// </summary>
    public sealed record ReservationDemand(string SourceType, string DocumentNo, int LineNo)
    {
        public static ReservationDemand SalesLine(string documentNo, int lineNo) =>
            new(ReservationSourceType.SalesLine, documentNo, lineNo);
    }

    public sealed record ConsumptionResult(bool Success, string? ErrorMessage, decimal TotalCost)
    {
        public static ConsumptionResult Failed(string message) => new(false, message, 0m);
    }

    /// <summary>
    /// FIFO consumption of open Item_Ledger_Entry layers - the one way stock ever leaves in
    /// CARDIS. Every flow that produces a negative stock movement goes through here: a
    /// shipment off a sales order, a direct sales invoice, a service invoice, a purchase
    /// credit memo returning goods to the vendor.
    ///
    /// Reservations are the reason it is one function and not four. A layer that is promised
    /// to a sales order line is not available to anybody else, and the only way to guarantee
    /// that is to have a single place that knows it. The rule it enforces:
    ///
    ///   1. The demand line's own reservations go first, out of the exact layers they name,
    ///      oldest layer first. Not plain FIFO - the oldest layer may well belong to someone
    ///      else, and taking it would quietly break their promise.
    ///   2. Anything beyond that comes out of free quantity only
    ///      (Remaining_Quantity - what is reserved on that layer), FIFO.
    ///   3. If free quantity does not cover the rest, nothing is posted at all.
    ///
    /// Must be called inside an already-open transaction - the caller commits or rolls back
    /// together with whatever else it does in the same posting.
    /// </summary>
    public static class InventoryFifoConsumer
    {
        public static async Task<ConsumptionResult> ConsumeAsync(
            CardisDbContext context, string entryType, string itemNo, string locationCode,
            decimal quantityToConsume, string documentNo, DateOnly postingDate,
            int? documentLineNo = null, string? branchId = null,
            ReservationDemand? reservedFor = null, string? userName = null)
        {
            var layers = await ReservationPosting.LockOpenLayersAsync(context, itemNo, locationCode);

            // What is promised on these layers, read from the entries rather than the cached
            // column: the lock is held now, so this is the figure that decides.
            var entryNos = layers.Select(l => l.Entry_No).ToList();

            var openOnLayers = await context.ReservationEntries
                .Where(e => e.Status == ReservationStatus.Open
                            && e.Reservation_Type == ReservationType.Stock
                            && e.Supply_Entry_No != null
                            && entryNos.Contains(e.Supply_Entry_No!.Value))
                .ToListAsync();

            var reservedPerLayer = openOnLayers
                .GroupBy(e => e.Supply_Entry_No!.Value)
                .ToDictionary(g => g.Key, g => g.Sum(e => e.Quantity));

            // The entries this very line holds - the ones it is allowed to use up.
            var mine = reservedFor == null
                ? new List<ReservationEntry>()
                : openOnLayers
                    .Where(e => e.Source_Type == reservedFor.SourceType
                                && e.Source_Document_No == reservedFor.DocumentNo
                                && e.Source_Line_No == reservedFor.LineNo)
                    .ToList();

            var byEntryNo = layers.ToDictionary(l => l.Entry_No);

            var freeTotal = layers.Sum(layer =>
                Math.Max(0m, layer.Remaining_Quantity - Reserved(reservedPerLayer, layer.Entry_No)));

            var mineTotal = mine.Sum(e => e.Quantity);

            if (quantityToConsume > mineTotal + freeTotal)
            {
                var anythingReserved = reservedPerLayer.Values.Any(quantity => quantity > 0m);

                // Nothing is reserved anywhere on this item and location, so this is the plain
                // old "there is not enough of it" - the message it has always been.
                if (!anythingReserved)
                {
                    return ConsumptionResult.Failed(
                        $"Nedostatek skladu pro položku '{itemNo}' na lokaci '{locationCode}': "
                        + $"k dispozici {freeTotal}, požadováno {quantityToConsume}.");
                }

                var message = "Zboží je rezervováno pro jiný doklad, volně dostupné množství je "
                              + $"{freeTotal}.";

                if (mineTotal > 0m)
                {
                    message += $" Rezervováno pro tento řádek: {mineTotal}.";
                }

                return ConsumptionResult.Failed(message);
            }

            var user = userName ?? "";
            var now = DateTime.Now;
            var remaining = quantityToConsume;
            var totalCost = 0m;
            var consumptions = new List<(ItemLedgerEntry Layer, decimal Quantity, decimal Cost)>();
            var takenPerLayer = new Dictionary<int, decimal>();
            var touchedReservations = new List<ReservationEntry>();

            void Take(ItemLedgerEntry layer, decimal quantity)
            {
                var cost = Math.Round(layer.Unit_Cost * quantity, 2);
                totalCost += cost;
                layer.Remaining_Quantity -= quantity;

                if (layer.Remaining_Quantity <= 0m)
                {
                    layer.Remaining_Quantity = 0m;
                    layer.Is_Open = false;
                }

                consumptions.Add((layer, quantity, cost));
                takenPerLayer[layer.Entry_No] = Reserved(takenPerLayer, layer.Entry_No) + quantity;
                remaining -= quantity;
            }

            // ---- 1. the line's own reservations, in the order of the layers they sit on ----
            foreach (var reservation in mine
                .Where(e => byEntryNo.ContainsKey(e.Supply_Entry_No!.Value))
                .OrderBy(e => byEntryNo[e.Supply_Entry_No!.Value].Posting_Date)
                .ThenBy(e => byEntryNo[e.Supply_Entry_No!.Value].Entry_No)
                .ThenBy(e => e.Entry_No))
            {
                if (remaining <= 0m)
                {
                    break;
                }

                var layer = byEntryNo[reservation.Supply_Entry_No!.Value];
                var take = Math.Min(Math.Min(reservation.Quantity, layer.Remaining_Quantity), remaining);

                if (take <= 0m)
                {
                    continue;
                }

                Take(layer, take);

                // The promise has been kept, in full or in part - either way the entry says so
                // and stays readable afterwards.
                touchedReservations.Add(
                    ReservationPosting.CloseOrSplit(context, reservation, take, user, now));

                if (reservation.Status == ReservationStatus.Open)
                {
                    touchedReservations.Add(reservation);
                }
            }

            // ---- 2. the rest out of free quantity, plain FIFO ----
            foreach (var layer in ReservationPosting.InFifoOrder(layers))
            {
                if (remaining <= 0m)
                {
                    break;
                }

                var reservedHere = Reserved(reservedPerLayer, layer.Entry_No)
                                   - Reserved(takenPerLayer, layer.Entry_No);

                var free = layer.Remaining_Quantity - Math.Max(0m, reservedHere);

                if (free <= 0m)
                {
                    continue;
                }

                Take(layer, Math.Min(free, remaining));
            }

            if (remaining > 0m)
            {
                // The arithmetic above said it would fit. If it does not, the ledger moved
                // under us and the caller's transaction has to go back.
                return ConsumptionResult.Failed(
                    $"Nedostatek skladu pro položku '{itemNo}' na lokaci '{locationCode}': "
                    + $"chybí {remaining}.");
            }

            var outboundEntry = new ItemLedgerEntry
            {
                Entry_Type = entryType,
                Item_No = itemNo,
                Location_Code = locationCode,
                Document_No = documentNo,
                Posting_Date = postingDate,
                Quantity = -quantityToConsume,
                Cost_Amount = -totalCost,
                Unit_Cost = quantityToConsume == 0m ? 0m : Math.Round(totalCost / quantityToConsume, 2),
                Remaining_Quantity = 0m,
                Is_Open = false,
                Document_Line_No = documentLineNo,
                Branch_ID = branchId
            };

            context.ItemLedgerEntries.Add(outboundEntry);

            // Flushed immediately so the identity Entry_No is generated - Item_Application_Entry
            // rows below need the real value, not the default 0 of an unsaved entity.
            await context.SaveChangesAsync();

            foreach (var (layer, quantity, cost) in consumptions)
            {
                context.ItemApplicationEntries.Add(new ItemApplicationEntry
                {
                    Outbound_Entry_No = outboundEntry.Entry_No,
                    Inbound_Entry_No = layer.Entry_No,
                    Quantity = quantity,
                    Cost_Amount = cost
                });
            }

            await context.SaveChangesAsync();

            // The layers that gave goods up and the line that took them both have a cached
            // sum that is now one reservation out of date.
            if (touchedReservations.Count > 0)
            {
                await ReservationPosting.RecalculateTouchedAsync(context, touchedReservations);
            }

            return new ConsumptionResult(true, null, totalCost);
        }

        private static decimal Reserved(IReadOnlyDictionary<int, decimal> map, int entryNo) =>
            map.TryGetValue(entryNo, out var quantity) ? quantity : 0m;

        /// <summary>
        /// How much of an item a location could actually give out right now: everything open
        /// minus everything promised, plus what this line has promised to itself. The figure
        /// the forms show and the posting checks agree on, because both ask here.
        /// </summary>
        public static async Task<(decimal Free, decimal ReservedForLine)> AvailableAsync(
            CardisDbContext context, string itemNo, string locationCode, ReservationDemand? reservedFor)
        {
            var layers = await context.ItemLedgerEntries
                .AsNoTracking()
                .Where(e => e.Item_No == itemNo && e.Location_Code == locationCode && e.Is_Open)
                .Select(e => new { e.Entry_No, e.Remaining_Quantity })
                .ToListAsync();

            var entryNos = layers.Select(l => l.Entry_No).ToList();

            var open = await context.ReservationEntries
                .AsNoTracking()
                .Where(e => e.Status == ReservationStatus.Open
                            && e.Reservation_Type == ReservationType.Stock
                            && e.Supply_Entry_No != null
                            && entryNos.Contains(e.Supply_Entry_No!.Value))
                .Select(e => new
                {
                    EntryNo = e.Supply_Entry_No!.Value,
                    e.Quantity,
                    e.Source_Type,
                    e.Source_Document_No,
                    e.Source_Line_No
                })
                .ToListAsync();

            var reservedPerLayer = open
                .GroupBy(e => e.EntryNo)
                .ToDictionary(g => g.Key, g => g.Sum(e => e.Quantity));

            var free = layers.Sum(layer =>
                Math.Max(0m, layer.Remaining_Quantity - Reserved(reservedPerLayer, layer.Entry_No)));

            var mine = reservedFor == null
                ? 0m
                : open
                    .Where(e => e.Source_Type == reservedFor.SourceType
                                && e.Source_Document_No == reservedFor.DocumentNo
                                && e.Source_Line_No == reservedFor.LineNo)
                    .Sum(e => e.Quantity);

            return (free, mine);
        }
    }
}
