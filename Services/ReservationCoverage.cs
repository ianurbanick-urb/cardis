using CARDIS.Data;
using CARDIS.Models;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Services
{
    /// <summary>
    /// What a sales order line's promise looks like from the outside: how much is covered,
    /// out of what, and by which kind of supply. The card shows it as one label per line,
    /// because "reserved 4" alone does not say whether the goods are on the shelf or on a
    /// purchase order somebody has yet to send.
    /// </summary>
    public sealed record ReservationCoverage(
        decimal Outstanding,
        decimal FromStock,
        decimal FromPurchase,
        decimal InWorksheet,
        IReadOnlyList<string> PurchaseOrders)
    {
        public decimal Covered => FromStock + FromPurchase + InWorksheet;

        /// <summary>Of the outstanding quantity, what nothing is promising yet.</summary>
        public decimal Uncovered => Math.Max(0m, Outstanding - Covered);

        /// <summary>How many kinds of supply are involved: more than one is mixed cover.</summary>
        public int Kinds =>
            (FromStock > 0m ? 1 : 0) + (FromPurchase > 0m ? 1 : 0) + (InWorksheet > 0m ? 1 : 0);

        public static ReservationCoverage None(decimal outstanding) =>
            new(outstanding, 0m, 0m, 0m, Array.Empty<string>());
    }

    /// <summary>
    /// The label a line carries, worked out on the server so the card only renders it.
    /// <see cref="Variant"/> names a CARDIS chip (cardis-chip-* in document-card.css):
    /// stock is green, transit blue, worksheet yellow, none red, and mixed cover grey -
    /// which is not one of the four, and must not borrow one of their colours.
    /// </summary>
    public sealed record CoverageBadge(string Text, string Variant, string? Tooltip);

    public interface IReservationCoverageService
    {
        /// <summary>
        /// Cover for every line of one sales order, keyed by line number. Lines that cannot
        /// be reserved at all - a type other than Item, or no location - are left out, so a
        /// caller that finds nothing knows not to draw a label.
        /// </summary>
        Task<IReadOnlyDictionary<int, ReservationCoverage>> ForOrderAsync(string documentNo);

        /// <summary>The label for one line's cover, or null when there is nothing to say.</summary>
        CoverageBadge? BadgeFor(ReservationCoverage? coverage);
    }

    public class ReservationCoverageService : IReservationCoverageService
    {
        /// <summary>How many purchase orders a label names before it starts counting.</summary>
        private const int OrdersNamed = 1;

        private readonly CardisDbContext _context;

        public ReservationCoverageService(CardisDbContext context)
        {
            _context = context;
        }

        public async Task<IReadOnlyDictionary<int, ReservationCoverage>> ForOrderAsync(string documentNo)
        {
            var lines = await _context.SalesInvoiceLines
                .AsNoTracking()
                .Where(l => l.Document_Type == "Order" && l.Document_No == documentNo)
                .Select(l => new
                {
                    l.Line_No,
                    l.Type,
                    l.No_,
                    l.Location_Code,
                    l.Quantity,
                    l.Quantity_Shipped
                })
                .ToListAsync();

            var entries = await _context.ReservationEntries
                .AsNoTracking()
                .Where(e => e.Source_Type == ReservationSourceType.SalesLine
                    && e.Source_Document_No == documentNo
                    && e.Status == ReservationStatus.Open)
                .Select(e => new
                {
                    e.Source_Line_No,
                    e.Reservation_Type,
                    e.Quantity,
                    e.Supply_Document_No
                })
                .ToListAsync();

            var byLine = entries
                .GroupBy(e => e.Source_Line_No)
                .ToDictionary(g => g.Key, g => g.ToList());

            var result = new Dictionary<int, ReservationCoverage>();

            foreach (var line in lines)
            {
                // A line nobody can reserve gets no entry here at all - the card then knows
                // to leave the column empty rather than print a confident "Bez krytí" about
                // a comment line.
                if (!DocumentLineTypes.IsItem(line.Type)
                    || string.IsNullOrWhiteSpace(line.Location_Code)
                    || string.IsNullOrWhiteSpace(line.No_))
                {
                    continue;
                }

                var outstanding = Math.Max(0m, (line.Quantity ?? 0m) - (line.Quantity_Shipped ?? 0m));

                if (!byLine.TryGetValue(line.Line_No, out var lineEntries))
                {
                    result[line.Line_No] = ReservationCoverage.None(outstanding);
                    continue;
                }

                var orders = lineEntries
                    .Where(e => e.Reservation_Type == ReservationType.PurchaseLine
                        && !string.IsNullOrWhiteSpace(e.Supply_Document_No))
                    .Select(e => e.Supply_Document_No!)
                    .Distinct()
                    .OrderBy(no => no)
                    .ToList();

                result[line.Line_No] = new ReservationCoverage(
                    outstanding,
                    lineEntries.Where(e => e.Reservation_Type == ReservationType.Stock).Sum(e => e.Quantity),
                    lineEntries.Where(e => e.Reservation_Type == ReservationType.PurchaseLine).Sum(e => e.Quantity),
                    lineEntries.Where(e => e.Reservation_Type == ReservationType.Worksheet).Sum(e => e.Quantity),
                    orders);
            }

            return result;
        }

        public CoverageBadge? BadgeFor(ReservationCoverage? coverage)
        {
            if (coverage == null)
            {
                return null;
            }

            if (coverage.Covered <= 0m)
            {
                return new CoverageBadge("Bez krytí", "none", null);
            }

            var breakdown = Breakdown(coverage);

            // Mixed cover, or cover that does not reach the whole outstanding quantity, is
            // told apart from the clean cases: a line half on the shelf and half on order
            // is neither "kryto ze skladu" nor "čeká na dodávku", and reading it as either
            // would hide the half that is not what it says.
            if (coverage.Kinds > 1 || coverage.Uncovered > 0m)
            {
                return new CoverageBadge("Částečně", "mixed", breakdown);
            }

            if (coverage.FromStock > 0m)
            {
                return new CoverageBadge("Kryto ze skladu", "stock", breakdown);
            }

            if (coverage.FromPurchase > 0m)
            {
                return new CoverageBadge($"Čeká na dodávku {NameOrders(coverage.PurchaseOrders)}", "transit", breakdown);
            }

            return new CoverageBadge("V sešitu", "worksheet", breakdown);
        }

        /// <summary>
        /// One order is named; the rest are counted, because a label wide enough for five
        /// order numbers would push the amounts off the card.
        /// </summary>
        private static string NameOrders(IReadOnlyList<string> orders)
        {
            if (orders.Count == 0)
            {
                return "nákupní objednávky";
            }

            var named = string.Join(", ", orders.Take(OrdersNamed));

            return orders.Count > OrdersNamed
                ? $"{named} +{orders.Count - OrdersNamed}"
                : named;
        }

        private static string Breakdown(ReservationCoverage coverage)
        {
            var parts = new List<string> { $"Nevydáno: {coverage.Outstanding:0.##}" };

            if (coverage.FromStock > 0m)
            {
                parts.Add($"ze skladu: {coverage.FromStock:0.##}");
            }

            if (coverage.FromPurchase > 0m)
            {
                parts.Add($"na nákupu ({string.Join(", ", coverage.PurchaseOrders)}): {coverage.FromPurchase:0.##}");
            }

            if (coverage.InWorksheet > 0m)
            {
                parts.Add($"v sešitu: {coverage.InWorksheet:0.##}");
            }

            if (coverage.Uncovered > 0m)
            {
                parts.Add($"bez krytí: {coverage.Uncovered:0.##}");
            }

            return string.Join(", ", parts);
        }
    }
}
