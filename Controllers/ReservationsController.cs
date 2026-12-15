using CARDIS.Authorization;
using CARDIS.Data;
using CARDIS.Models;
using CARDIS.Services;
using CARDIS.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Controllers
{
    /// <summary>
    /// Setup → Sklad: the reservation overview.
    ///
    /// A temporary diagnostic page. Reservations are going to live on the sales order card
    /// itself; until they do, this is where they can be seen and exercised - the entries with
    /// their filters, what one entry points at, the availability calculation, and a test form
    /// that reserves or cancels on a named order line. Everything here goes through
    /// <see cref="IReservationService"/>, so what it shows is what the document card will do.
    /// </summary>
    [HasPermission(Permissions.InventoryReservationView)]
    public class ReservationsController : Controller
    {
        /// <summary>
        /// The grid is for looking at, not for exporting. A dealer with a year of reservations
        /// behind them would otherwise get a page nobody can read.
        /// </summary>
        private const int DisplayLimit = 200;

        private readonly CardisDbContext _context;
        private readonly IReservationService _reservations;
        private readonly ICurrentUserService _currentUser;

        public ReservationsController(
            CardisDbContext context, IReservationService reservations, ICurrentUserService currentUser)
        {
            _context = context;
            _reservations = reservations;
            _currentUser = currentUser;
        }

        public async Task<IActionResult> Index(
            string? itemNo, string? documentNo, string? status, string? type,
            int? entryNo,
            string? availabilityItemNo, string? availabilityLocationCode,
            string? testDocumentNo, int? testLineNo, string? testMode, decimal? testQuantity)
        {
            var vm = await BuildAsync(
                itemNo, documentNo, status, type, entryNo,
                availabilityItemNo, availabilityLocationCode,
                testDocumentNo, testLineNo, testMode, testQuantity);

            return View(vm);
        }

        // --------------------------------------------------------------------
        // Test actions - the same calls the order card will make
        // --------------------------------------------------------------------

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.SalesOrderReserve)]
        public async Task<IActionResult> Reserve(
            string? testDocumentNo, int? testLineNo, string? testMode, decimal? testQuantity)
        {
            if (string.IsNullOrWhiteSpace(testDocumentNo) || !testLineNo.HasValue)
            {
                TempData["Error"] = "Zadejte číslo prodejní objednávky a číslo řádku.";
                return RedirectToTest(testDocumentNo, testLineNo, testMode, testQuantity);
            }

            var result = await _reservations.ReserveAsync(
                ReservationSourceType.SalesLine,
                testDocumentNo.Trim(),
                testLineNo.Value,
                testMode ?? ReservationMode.Auto,
                testQuantity);

            if (!result.Success)
            {
                TempData["Error"] = result.ErrorMessage;
            }
            else
            {
                var parts = new List<string>
                {
                    $"ze skladu {result.ReservedFromStock}",
                    $"z nákupu {result.ReservedFromPurchase}",
                    $"do sešitu {result.ReservedToWorksheet}",
                    $"nepokryto {result.NotCovered}"
                };

                if (result.Worksheet_Code != null)
                {
                    parts.Add($"sešit {result.Worksheet_Code} / {result.Worksheet_Line_No}");
                }

                TempData["Result"] =
                    $"Rezervace řádku {testDocumentNo} / {testLineNo}: {string.Join(", ", parts)}. "
                    + $"Nových záznamů: {result.Entries.Count}"
                    + (result.Entries.Count > 0
                        ? $" ({string.Join(", ", result.Entries.Select(e => "#" + e.Entry_No))})."
                        : ".");
            }

            return RedirectToTest(testDocumentNo, testLineNo, testMode, testQuantity);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.SalesOrderCancelReservation)]
        public async Task<IActionResult> Cancel(
            string? testDocumentNo, int? testLineNo, string? testMode, decimal? testQuantity, int? entryNo)
        {
            if (string.IsNullOrWhiteSpace(testDocumentNo) || !testLineNo.HasValue)
            {
                TempData["Error"] = "Zadejte číslo prodejní objednávky a číslo řádku.";
                return RedirectToTest(testDocumentNo, testLineNo, testMode, testQuantity);
            }

            var result = await _reservations.CancelAsync(
                ReservationSourceType.SalesLine, testDocumentNo.Trim(), testLineNo.Value, entryNo);

            if (!result.Success)
            {
                TempData["Error"] = result.ErrorMessage;
            }
            else
            {
                TempData["Result"] =
                    $"Zrušeno {result.CanceledCount} záznamů o celkovém množství {result.CanceledQuantity}. "
                    + "Záznamy zůstávají ve stavu Canceled.";
            }

            return RedirectToTest(testDocumentNo, testLineNo, testMode, testQuantity);
        }

        /// <summary>
        /// Changing the quantity of a reserved line. There is no quantity editor on the sales
        /// card yet, so this is where the rule can be tried out: the check runs first and the
        /// quantity is only written when it says the change is allowed.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.SalesOrderEdit)]
        public async Task<IActionResult> ChangeLineQuantity(
            string? testDocumentNo, int? testLineNo, string? testMode, decimal? testQuantity)
        {
            if (string.IsNullOrWhiteSpace(testDocumentNo) || !testLineNo.HasValue || !testQuantity.HasValue)
            {
                TempData["Error"] = "Zadejte objednávku, řádek a nové množství.";
                return RedirectToTest(testDocumentNo, testLineNo, testMode, testQuantity);
            }

            var documentNo = testDocumentNo.Trim();

            var refusal = await _reservations.CheckLineChangeAsync(
                ReservationSourceType.SalesLine, documentNo, testLineNo.Value, testQuantity.Value);

            if (refusal != null)
            {
                TempData["Error"] = refusal;
                return RedirectToTest(testDocumentNo, testLineNo, testMode, testQuantity);
            }

            var line = await _context.SalesInvoiceLines.FirstOrDefaultAsync(l =>
                l.Document_Type == "Order" && l.Document_No == documentNo && l.Line_No == testLineNo.Value);

            if (line == null)
            {
                TempData["Error"] = $"Řádek {testLineNo} objednávky {documentNo} neexistuje.";
                return RedirectToTest(testDocumentNo, testLineNo, testMode, testQuantity);
            }

            line.Quantity = testQuantity.Value;
            line.Qty_to_Ship = testQuantity.Value - (line.Quantity_Shipped ?? 0m);
            await _context.SaveChangesAsync();

            TempData["Result"] = $"Množství řádku {documentNo} / {testLineNo} změněno na {testQuantity.Value}.";

            return RedirectToTest(testDocumentNo, testLineNo, testMode, testQuantity);
        }

        /// <summary>
        /// The same rule from the supply side. Also test-only: the purchase card has no line
        /// quantity editor either, so without this there is nothing to try the refusal on.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.SalesOrderEdit)]
        public async Task<IActionResult> ChangePurchaseLineQuantity(
            string? testDocumentNo, int? testLineNo, string? testMode, decimal? testQuantity)
        {
            if (string.IsNullOrWhiteSpace(testDocumentNo) || !testLineNo.HasValue || !testQuantity.HasValue)
            {
                TempData["Error"] = "Zadejte nákupní objednávku, řádek a nové množství.";
                return RedirectToTest(testDocumentNo, testLineNo, testMode, testQuantity);
            }

            var documentNo = testDocumentNo.Trim();

            var refusal = await _reservations.CheckPurchaseLineChangeAsync(
                documentNo, testLineNo.Value, testQuantity.Value);

            if (refusal != null)
            {
                TempData["Error"] = refusal;
                return RedirectToTest(testDocumentNo, testLineNo, testMode, testQuantity);
            }

            var line = await _context.PurchaseLines.FirstOrDefaultAsync(l =>
                l.Document_Type == "Order" && l.Document_No == documentNo && l.Line_No == testLineNo.Value);

            if (line == null)
            {
                TempData["Error"] = $"Řádek {testLineNo} nákupní objednávky {documentNo} neexistuje.";
                return RedirectToTest(testDocumentNo, testLineNo, testMode, testQuantity);
            }

            line.Quantity = testQuantity.Value;
            line.Qty_to_Receive = testQuantity.Value - (line.Quantity_Received ?? 0m);
            await _context.SaveChangesAsync();

            TempData["Result"] =
                $"Množství nákupního řádku {documentNo} / {testLineNo} změněno na {testQuantity.Value}.";

            return RedirectToTest(testDocumentNo, testLineNo, testMode, testQuantity);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CheckConsistency(string? itemNo, string? documentNo, string? status, string? type)
        {
            var vm = await BuildAsync(itemNo, documentNo, status, type, null, itemNo, null, null, null, null, null);

            vm.ConsistencyChecked = true;
            vm.Issues = await _reservations.CheckConsistencyAsync(itemNo);

            return View("Index", vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.SalesOrderReserve)]
        public async Task<IActionResult> Recalculate(string? itemNo, string? documentNo, string? status, string? type)
        {
            var changed = await _reservations.RecalculateReservedQuantitiesAsync(itemNo);

            TempData["Result"] = string.IsNullOrWhiteSpace(itemNo)
                ? $"Přepočet Reserved_Quantity hotov, opraveno {changed} hodnot."
                : $"Přepočet Reserved_Quantity pro zboží {itemNo} hotov, opraveno {changed} hodnot.";

            return RedirectToAction(nameof(Index), new { itemNo, documentNo, status, type });
        }

        private IActionResult RedirectToTest(
            string? testDocumentNo, int? testLineNo, string? testMode, decimal? testQuantity) =>
            RedirectToAction(nameof(Index), new
            {
                documentNo = testDocumentNo,
                testDocumentNo,
                testLineNo,
                testMode,
                testQuantity
            });

        // --------------------------------------------------------------------
        // Building the page
        // --------------------------------------------------------------------

        private async Task<ReservationsViewModel> BuildAsync(
            string? itemNo, string? documentNo, string? status, string? type, int? entryNo,
            string? availabilityItemNo, string? availabilityLocationCode,
            string? testDocumentNo, int? testLineNo, string? testMode, decimal? testQuantity)
        {
            var vm = new ReservationsViewModel
            {
                ItemNo = (itemNo ?? "").Trim(),
                DocumentNo = (documentNo ?? "").Trim(),
                Status = (status ?? "").Trim(),
                Type = (type ?? "").Trim(),
                AvailabilityItemNo = (availabilityItemNo ?? "").Trim(),
                AvailabilityLocationCode = (availabilityLocationCode ?? "").Trim(),
                TestDocumentNo = (testDocumentNo ?? "").Trim(),
                TestLineNo = testLineNo,
                TestMode = string.IsNullOrWhiteSpace(testMode) ? ReservationMode.Auto : testMode,
                TestQuantity = testQuantity,
                DisplayLimit = DisplayLimit,
                CanReserve = _currentUser.HasPermission(Permissions.SalesOrderReserve),
                CanCancel = _currentUser.HasPermission(Permissions.SalesOrderCancelReservation),
                CanEditLines = _currentUser.HasPermission(Permissions.SalesOrderEdit)
            };

            var query = _context.ReservationEntries.AsNoTracking().AsQueryable();

            if (vm.ItemNo.Length > 0)
            {
                query = query.Where(e => e.Item_No == vm.ItemNo);
            }

            // One box for both ends: a document number is as likely to be looked for as the
            // order it was promised against.
            if (vm.DocumentNo.Length > 0)
            {
                query = query.Where(e => e.Source_Document_No == vm.DocumentNo
                                         || e.Supply_Document_No == vm.DocumentNo);
            }

            if (vm.Status.Length > 0)
            {
                query = query.Where(e => e.Status == vm.Status);
            }

            if (vm.Type.Length > 0)
            {
                query = query.Where(e => e.Reservation_Type == vm.Type);
            }

            vm.TotalCount = await query.CountAsync();

            var entries = await query
                .OrderByDescending(e => e.Entry_No)
                .Take(DisplayLimit)
                .ToListAsync();

            var itemNos = entries.Select(e => e.Item_No).Distinct().ToList();

            var descriptions = await _context.Items
                .AsNoTracking()
                .Where(i => itemNos.Contains(i.Code))
                .ToDictionaryAsync(i => i.Code, i => i.Description);

            vm.Entries = entries
                .Select(e => new ReservationListRow
                {
                    Entry_No = e.Entry_No,
                    Status = e.Status,
                    Reservation_Type = e.Reservation_Type,
                    Item_No = e.Item_No,
                    Item_Description = descriptions.TryGetValue(e.Item_No, out var description) ? description : null,
                    Location_Code = e.Location_Code,
                    Quantity = e.Quantity,
                    Source_Type = e.Source_Type,
                    Source_Document_No = e.Source_Document_No,
                    Source_Line_No = e.Source_Line_No,
                    Supply = DescribeSupply(e),
                    Created_Date = e.Created_Date,
                    Created_By = e.Created_By
                })
                .ToList();

            if (entryNo.HasValue)
            {
                vm.Detail = await BuildDetailAsync(entryNo.Value);
            }

            if (vm.AvailabilityItemNo.Length > 0 && vm.AvailabilityLocationCode.Length > 0)
            {
                vm.Availability = await _reservations.GetAvailabilityAsync(
                    vm.AvailabilityItemNo, vm.AvailabilityLocationCode);
            }

            return vm;
        }

        private static string DescribeSupply(ReservationEntry entry) => entry.Reservation_Type switch
        {
            ReservationType.Stock => entry.Supply_Entry_No.HasValue ? $"ILE {entry.Supply_Entry_No}" : "-",
            ReservationType.PurchaseLine => $"{entry.Supply_Document_No} / {entry.Supply_Line_No}",
            ReservationType.Worksheet => $"{entry.Supply_Document_No} / {entry.Supply_Line_No}",
            _ => "-"
        };

        /// <summary>
        /// The promise read end to end. Walks up Parent_Entry_No to whatever started it, then
        /// back down through everything made out of it, so one open stock reservation can be
        /// traced back to the purchase order it was originally placed against and forward to
        /// however it ended.
        ///
        /// A diagnostic page, so the walk is bounded rather than trusting the data: a parent
        /// loop would otherwise hang the request.
        /// </summary>
        private async Task<IReadOnlyList<ReservationChainStep>> BuildChainAsync(int entryNo)
        {
            const int MaxLinks = 50;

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
            await AppendDescendantsAsync(root, 0, entryNo, chain, MaxLinks);

            return chain;
        }

        private async Task AppendDescendantsAsync(
            int entryNo, int depth, int current, List<ReservationChainStep> chain, int max)
        {
            if (chain.Count >= max)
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
                await AppendDescendantsAsync(child, depth + 1, current, chain, max);
            }
        }

        private async Task<ReservationDetailViewModel?> BuildDetailAsync(int entryNo)
        {
            var entry = await _context.ReservationEntries
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Entry_No == entryNo);

            if (entry == null)
            {
                return null;
            }

            var detail = new ReservationDetailViewModel
            {
                Entry = entry,
                Item_Description = await _context.Items
                    .AsNoTracking()
                    .Where(i => i.Code == entry.Item_No)
                    .Select(i => i.Description)
                    .FirstOrDefaultAsync(),
                Child_Entry_Nos = await _context.ReservationEntries
                    .AsNoTracking()
                    .Where(e => e.Parent_Entry_No == entryNo)
                    .OrderBy(e => e.Entry_No)
                    .Select(e => e.Entry_No)
                    .ToListAsync(),
                Chain = await BuildChainAsync(entryNo)
            };

            var line = await _context.SalesInvoiceLines
                .AsNoTracking()
                .Where(l => l.Document_Type == "Order"
                            && l.Document_No == entry.Source_Document_No
                            && l.Line_No == entry.Source_Line_No)
                .Select(l => new { l.Quantity, l.Quantity_Shipped, l.Reserved_Quantity })
                .FirstOrDefaultAsync();

            if (line != null)
            {
                detail.Line_Quantity = line.Quantity;
                detail.Line_Quantity_Shipped = line.Quantity_Shipped;
                detail.Line_Reserved_Quantity = line.Reserved_Quantity;
            }

            if (entry.Reservation_Type == ReservationType.Stock && entry.Supply_Entry_No.HasValue)
            {
                var layer = await _context.ItemLedgerEntries
                    .AsNoTracking()
                    .Where(l => l.Entry_No == entry.Supply_Entry_No.Value)
                    .Select(l => new { l.Remaining_Quantity, l.Reserved_Quantity, l.Posting_Date })
                    .FirstOrDefaultAsync();

                if (layer != null)
                {
                    detail.Layer_Remaining_Quantity = layer.Remaining_Quantity;
                    detail.Layer_Reserved_Quantity = layer.Reserved_Quantity;
                    detail.Layer_Posting_Date = layer.Posting_Date;
                }
            }

            if (entry.Reservation_Type == ReservationType.PurchaseLine
                && entry.Supply_Document_No != null && entry.Supply_Line_No.HasValue)
            {
                var purchaseLine = await _context.PurchaseLines
                    .AsNoTracking()
                    .Where(l => l.Document_Type == "Order"
                                && l.Document_No == entry.Supply_Document_No
                                && l.Line_No == entry.Supply_Line_No.Value)
                    .Select(l => new
                    {
                        Outstanding = (l.Quantity ?? 0m) - (l.Quantity_Received ?? 0m),
                        l.Reserved_Quantity,
                        l.Expected_Receipt_Date
                    })
                    .FirstOrDefaultAsync();

                if (purchaseLine != null)
                {
                    detail.Supply_Outstanding_Quantity = purchaseLine.Outstanding;
                    detail.Supply_Reserved_Quantity = purchaseLine.Reserved_Quantity;
                    detail.Supply_Expected_Receipt_Date = purchaseLine.Expected_Receipt_Date;
                }
            }

            return detail;
        }
    }
}
