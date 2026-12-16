using CARDIS.Data;
using CARDIS.Models;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Services
{
    /// <summary>What a new or merged worksheet line was given, for the caller to report.</summary>
    public sealed record WorksheetLinePlacement(
        RequirementWorksheetLine Line,
        bool Created);

    public interface IRequirementWorksheetService
    {
        /// <summary>
        /// The worksheet a location's requirements of this kind fall into, created if it is
        /// not there yet. Called on the way into reserving, so a location nobody set up still
        /// works. The code comes from the location (Worksheet_Code_Stock / _Urgent), and only
        /// from the convention when the location leaves it blank.
        /// </summary>
        Task<RequirementWorksheet> EnsureWorksheetAsync(string locationCode, string kind);

        /// <summary>
        /// Creates every missing default worksheet in one pass - for a database that gained
        /// locations before this existed.
        /// </summary>
        Task<int> EnsureAllDefaultWorksheetsAsync();

        /// <summary>
        /// The line a requirement for this item at this location belongs on: an existing
        /// unprocessed line it can be merged into, or a new one. Does not touch any quantity -
        /// the caller writes the reservation and the recalculation reads it back.
        ///
        /// orderType overrides the worksheet's own default, for a caller whose mode decides
        /// the type rather than the worksheet - "rychlý" is URGENT whichever worksheet the
        /// location points at.
        /// </summary>
        Task<WorksheetLinePlacement> FindOrCreateLineAsync(
            RequirementWorksheet worksheet,
            string itemNo,
            string locationCode,
            string? source,
            DateOnly? neededDate,
            string? orderType = null);

        /// <summary>
        /// Who this part is usually bought from: the item card first, then whoever sold it
        /// last, then nobody - and nobody is a legitimate answer the page highlights.
        /// </summary>
        Task<string?> SuggestVendorAsync(string itemNo);

        /// <summary>What it is expected to cost, by the purchase pricing rules.</summary>
        Task<decimal?> SuggestUnitCostAsync(string itemNo, string? purchOrderType);
    }

    /// <summary>
    /// The requirement worksheet is a queue, not a document. Lines arrive from reservations
    /// that nothing on the shelf or on order could cover, and from whoever is doing the
    /// ordering. They are working data: a line whose reason to exist has gone is deleted,
    /// while the reservation entries that put it there stay in the history, because that is
    /// where the promise to the customer is recorded.
    /// </summary>
    public class RequirementWorksheetService : IRequirementWorksheetService
    {
        private readonly CardisDbContext _context;
        private readonly ICurrentUserService _currentUser;
        private readonly ILinePriceService _prices;

        public RequirementWorksheetService(
            CardisDbContext context,
            ICurrentUserService currentUser,
            ILinePriceService prices)
        {
            _context = context;
            _currentUser = currentUser;
            _prices = prices;
        }

        public async Task<RequirementWorksheet> EnsureWorksheetAsync(string locationCode, string kind)
        {
            var locationCodeTrimmed = (locationCode ?? "").Trim();

            var location = await _context.Locations
                .AsNoTracking()
                .FirstOrDefaultAsync(l => l.Code == locationCodeTrimmed);

            // The location says which worksheet it uses; the convention is only the answer
            // for a location that has not been asked yet, or one nobody has set up at all.
            var code = location != null
                ? location.WorksheetCodeFor(kind)
                : RequirementWorksheet.DefaultCodeFor(locationCodeTrimmed, kind);

            var existing = await _context.RequirementWorksheets
                .FirstOrDefaultAsync(w => w.Code == code);

            if (existing != null)
            {
                return existing;
            }

            var worksheet = new RequirementWorksheet
            {
                Code = code,
                Description = RequirementWorksheet.DefaultDescriptionFor(
                    location?.Description, locationCodeTrimmed, kind),
                Location_Code = locationCodeTrimmed,
                Default_Order_Type = RequirementWorksheet.DefaultOrderTypeFor(kind)
            };

            _context.RequirementWorksheets.Add(worksheet);

            await _context.SaveChangesAsync();

            return worksheet;
        }

        public async Task<int> EnsureAllDefaultWorksheetsAsync()
        {
            var locations = await _context.Locations
                .AsNoTracking()
                .ToListAsync();

            var existing = await _context.RequirementWorksheets
                .AsNoTracking()
                .Select(w => w.Code)
                .ToListAsync();

            var known = existing.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var created = 0;

            // Only the stock worksheet: it is the one every location needs, because an
            // ordinary reservation has to land somewhere. The fast one is created the first
            // time somebody actually asks for it, so a dealer who never uses it never sees it.
            foreach (var location in locations)
            {
                var code = location.WorksheetCodeFor(WorksheetKind.Stock);

                if (known.Contains(code))
                {
                    continue;
                }

                _context.RequirementWorksheets.Add(new RequirementWorksheet
                {
                    Code = code,
                    Description = RequirementWorksheet.DefaultDescriptionFor(
                        location.Description, location.Code, WorksheetKind.Stock),
                    Location_Code = location.Code,
                    Default_Order_Type = RequirementWorksheet.DefaultOrderTypeFor(WorksheetKind.Stock)
                });

                created++;
            }

            if (created > 0)
            {
                await _context.SaveChangesAsync();
            }

            return created;
        }

        public async Task<WorksheetLinePlacement> FindOrCreateLineAsync(
            RequirementWorksheet worksheet,
            string itemNo,
            string locationCode,
            string? source,
            DateOnly? neededDate,
            string? orderType = null)
        {
            // Taken before the highest line number is read: the number is only unique if
            // nobody else is picking one at the same moment. Last lock in
            // ReservationPosting's order, so reserving cannot deadlock against itself.
            await ReservationPosting.LockWorksheetLinesAsync(_context, worksheet.Code);

            var type = string.IsNullOrWhiteSpace(orderType) ? worksheet.Default_Order_Type : orderType.Trim();
            var vendorNo = await SuggestVendorAsync(itemNo);

            // Merging is by what an order would be placed on: the same part, to the same
            // place, on the same kind of order, from the same vendor. Differ in any of those
            // and they become two order lines anyway, so they stay two lines here.
            var match = await _context.RequirementWorksheetLines
                .Where(l => l.Worksheet_Code == worksheet.Code
                            && l.Item_No == itemNo
                            && l.Location_Code == locationCode
                            && l.Purch_Order_Type == type
                            && l.Vendor_No == vendorNo)
                .OrderBy(l => l.Line_No)
                .FirstOrDefaultAsync();

            if (match != null)
            {
                // The earliest date wins: the line has to arrive in time for whoever needs it
                // soonest, and a date nobody gave does not move it.
                if (neededDate.HasValue
                    && (!match.Needed_Date.HasValue || neededDate.Value < match.Needed_Date.Value))
                {
                    match.Needed_Date = neededDate;
                }

                return new WorksheetLinePlacement(match, false);
            }

            var item = await _context.Items
                .AsNoTracking()
                .FirstOrDefaultAsync(i => i.Code == itemNo);

            var nextLineNo = (await _context.RequirementWorksheetLines
                .Where(l => l.Worksheet_Code == worksheet.Code)
                .MaxAsync(l => (int?)l.Line_No) ?? 0) + 10000;

            var line = new RequirementWorksheetLine
            {
                Worksheet_Code = worksheet.Code,
                Line_No = nextLineNo,
                Item_No = itemNo,
                Make_Code = item?.Make_Code,
                Description = item?.Description,
                Location_Code = locationCode,
                Unit_of_Measure = item?.Base_Unit_of_Measure,
                Reserved_Quantity = 0m,
                Extra_Quantity = 0m,
                Quantity = 0m,
                Vendor_No = vendorNo,
                Purch_Order_Type = type,
                Needed_Date = neededDate,
                Unit_Cost = await SuggestUnitCostAsync(itemNo, type),
                Source = source,
                Created_By = _currentUser.UserName,
                Created_Date = DateTime.Now
            };

            _context.RequirementWorksheetLines.Add(line);

            return new WorksheetLinePlacement(line, true);
        }

        public async Task<string?> SuggestVendorAsync(string itemNo)
        {
            var fromCard = await _context.Items
                .AsNoTracking()
                .Where(i => i.Code == itemNo)
                .Select(i => i.Vendor_No)
                .FirstOrDefaultAsync();

            if (!string.IsNullOrWhiteSpace(fromCard))
            {
                return fromCard.Trim();
            }

            // Nothing on the card, so whoever sold it last is the best guess there is.
            // Receipts first - a part that actually arrived from somebody beats one that was
            // only ever ordered - and the most recent of those, by posting date rather than
            // by number, which only runs in order within one branch's series.
            var fromReceipt = await (
                from line in _context.PurchaseReceiptLines.AsNoTracking()
                join header in _context.PurchaseReceiptHeaders.AsNoTracking()
                    on line.Receipt_No equals header.Receipt_No
                where line.No_ == itemNo && header.Buy_from_Vendor_No != null
                orderby header.Posting_Date descending, header.Receipt_No descending
                select header.Buy_from_Vendor_No)
                .FirstOrDefaultAsync();

            if (!string.IsNullOrWhiteSpace(fromReceipt))
            {
                return fromReceipt.Trim();
            }

            var fromOrder = await (
                from line in _context.PurchaseLines.AsNoTracking()
                join header in _context.PurchaseHeaders.AsNoTracking()
                    on new { line.Document_Type, No_ = line.Document_No }
                    equals new { header.Document_Type, header.No_ }
                where line.No_ == itemNo
                      && line.Type == DocumentLineTypes.Item
                      && header.Buy_from_Vendor_No != null
                orderby header.Document_Date descending, header.No_ descending
                select header.Buy_from_Vendor_No)
                .FirstOrDefaultAsync();

            return string.IsNullOrWhiteSpace(fromOrder) ? null : fromOrder.Trim();
        }

        public async Task<decimal?> SuggestUnitCostAsync(string itemNo, string? purchOrderType)
        {
            var priced = await _prices.ForLineAsync(
                itemNo, null, purchOrderType, DateOnly.FromDateTime(DateTime.Today), "Unit Cost");

            if (priced.Price.HasValue)
            {
                return priced.Price;
            }

            return await _context.Items
                .AsNoTracking()
                .Where(i => i.Code == itemNo)
                .Select(i => i.Unit_Cost)
                .FirstOrDefaultAsync();
        }
    }
}
