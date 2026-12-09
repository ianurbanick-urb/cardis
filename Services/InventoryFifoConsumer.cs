using CARDIS.Data;
using CARDIS.Models;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Services
{
    /// <summary>
    /// FIFO consumption of open Item_Ledger_Entry layers, shared by any posting flow that needs
    /// to take stock out (Sales Invoice selling it, Purchase Credit Memo returning it to the
    /// vendor). Must be called inside an already-open transaction - the caller commits/rolls
    /// back together with whatever else it does in the same posting.
    /// </summary>
    public static class InventoryFifoConsumer
    {
        public static async Task<(bool Success, string? ErrorMessage, decimal TotalCost)> ConsumeAsync(
            CardisDbContext context, string entryType, string itemNo, string locationCode,
            decimal quantityToConsume, string documentNo, DateOnly postingDate,
            int? documentLineNo = null, string? branchId = null)
        {
            var layers = await context.ItemLedgerEntries
                .FromSqlInterpolated($@"
                    SELECT * FROM Item_Ledger_Entry WITH (UPDLOCK, ROWLOCK)
                    WHERE Item_No = {itemNo} AND Location_Code = {locationCode} AND Is_Open = 1
                    ORDER BY Posting_Date, Entry_No")
                .ToListAsync();

            var availableQuantity = layers.Sum(l => l.Remaining_Quantity);

            if (availableQuantity < quantityToConsume)
            {
                return (false,
                    $"Nedostatek skladu pro položku '{itemNo}' na lokaci '{locationCode}': k dispozici {availableQuantity}, požadováno {quantityToConsume}.",
                    0m);
            }

            var remainingToConsume = quantityToConsume;
            var totalCost = 0m;
            var consumptions = new List<(ItemLedgerEntry Layer, decimal Quantity, decimal Cost)>();

            foreach (var layer in layers)
            {
                if (remainingToConsume <= 0m)
                {
                    break;
                }

                var consumeQty = Math.Min(layer.Remaining_Quantity, remainingToConsume);

                if (consumeQty <= 0m)
                {
                    continue;
                }

                var consumeCost = Math.Round(layer.Unit_Cost * consumeQty, 2);
                totalCost += consumeCost;
                layer.Remaining_Quantity -= consumeQty;

                if (layer.Remaining_Quantity <= 0m)
                {
                    layer.Remaining_Quantity = 0m;
                    layer.Is_Open = false;
                }

                consumptions.Add((layer, consumeQty, consumeCost));
                remainingToConsume -= consumeQty;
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

            return (true, null, totalCost);
        }
    }
}
