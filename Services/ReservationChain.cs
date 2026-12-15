using CARDIS.Data;
using CARDIS.Models;
using CARDIS.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Services
{
    /// <summary>
    /// How a promise reads end to end, and how one entry's supply reads in a sentence.
    ///
    /// This lives apart from the pages that show it because two of them do: the diagnostic
    /// list in Setup and the per-line window on the sales order card. A second copy of the
    /// walk would be a second chance to get the parent loop guard wrong.
    /// </summary>
    public interface IReservationChainService
    {
        /// <summary>
        /// The chain containing <paramref name="entryNo"/>: up Parent_Entry_No to whatever
        /// started it, then back down through everything made out of it. The entry asked
        /// about is flagged <see cref="ReservationChainStep.Is_Current"/>.
        /// </summary>
        Task<IReadOnlyList<ReservationChainStep>> BuildChainAsync(int entryNo);
    }

    public class ReservationChainService : IReservationChainService
    {
        /// <summary>
        /// The walk is bounded rather than trusting the data: Parent_Entry_No is not a
        /// foreign key in this database, so a loop written by hand would otherwise hang
        /// the request instead of showing up as a short chain.
        /// </summary>
        private const int MaxLinks = 50;

        private readonly CardisDbContext _context;

        public ReservationChainService(CardisDbContext context)
        {
            _context = context;
        }

        /// <summary>
        /// The supply in one string: the layer for stock, the order or worksheet and its
        /// line for the other two. Static so a view model can be filled without the service.
        /// </summary>
        public static string DescribeSupply(ReservationEntry entry) => entry.Reservation_Type switch
        {
            ReservationType.Stock => entry.Supply_Entry_No.HasValue ? $"ILE {entry.Supply_Entry_No}" : "-",
            ReservationType.PurchaseLine => $"{entry.Supply_Document_No} / {entry.Supply_Line_No}",
            ReservationType.Worksheet => $"{entry.Supply_Document_No} / {entry.Supply_Line_No}",
            _ => "-"
        };

        public async Task<IReadOnlyList<ReservationChainStep>> BuildChainAsync(int entryNo)
        {
            var root = entryNo;
            var seen = new HashSet<int> { entryNo };

            while (seen.Count < MaxLinks)
            {
                var parent = await _context.ReservationEntries
                    .AsNoTracking()
                    .Where(e => e.Entry_No == root)
                    .Select(e => e.Parent_Entry_No)
                    .FirstOrDefaultAsync();

                if (!parent.HasValue || !seen.Add(parent.Value))
                {
                    break;
                }

                root = parent.Value;
            }

            var chain = new List<ReservationChainStep>();

            await AppendDescendantsAsync(root, 0, entryNo, chain);

            return chain;
        }

        private async Task AppendDescendantsAsync(
            int entryNo, int depth, int current, List<ReservationChainStep> chain)
        {
            if (chain.Count >= MaxLinks)
            {
                return;
            }

            var entry = await _context.ReservationEntries
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Entry_No == entryNo);

            if (entry == null)
            {
                return;
            }

            chain.Add(new ReservationChainStep
            {
                Entry_No = entry.Entry_No,
                Parent_Entry_No = entry.Parent_Entry_No,
                Status = entry.Status,
                Reservation_Type = entry.Reservation_Type,
                Quantity = entry.Quantity,
                Supply = DescribeSupply(entry),
                Status_Changed_Date = entry.Status_Changed_Date,
                Status_Changed_By = entry.Status_Changed_By,
                Depth = depth,
                Is_Current = entry.Entry_No == current
            });

            var children = await _context.ReservationEntries
                .AsNoTracking()
                .Where(e => e.Parent_Entry_No == entryNo)
                .OrderBy(e => e.Entry_No)
                .Select(e => e.Entry_No)
                .ToListAsync();

            foreach (var child in children)
            {
                await AppendDescendantsAsync(child, depth + 1, current, chain);
            }
        }
    }
}
