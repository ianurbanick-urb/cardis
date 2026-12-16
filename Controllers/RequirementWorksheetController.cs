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
    /// Nákup → Sešit požadavků: the queue of what has to be ordered.
    ///
    /// Reservations that neither the shelf nor an open order could cover land here on their
    /// own; the buyer adds what else is worth ordering while the vendor is being ordered from
    /// anyway. The page is read per vendor, because that is the shape the next step takes -
    /// one order per vendor - even though placing those orders is not built yet.
    /// </summary>
    [HasPermission(Permissions.PurchaseWorksheetView)]
    public class RequirementWorksheetController : Controller
    {
        private const int DisplayLimit = 500;

        private readonly CardisDbContext _context;
        private readonly ICurrentUserService _currentUser;
        private readonly IRequirementWorksheetService _worksheets;
        private readonly IRequirementWorksheetProcessingService _processing;

        public RequirementWorksheetController(
            CardisDbContext context,
            ICurrentUserService currentUser,
            IRequirementWorksheetService worksheets,
            IRequirementWorksheetProcessingService processing)
        {
            _context = context;
            _currentUser = currentUser;
            _worksheets = worksheets;
            _processing = processing;
        }

        public async Task<IActionResult> Index(
            string? code, string? vendorNo, string? purchOrderType, string? itemNo,
            string? locationCode)
        {
            var allowed = await AllowedWorksheetsAsync();

            if (allowed.Count == 0)
            {
                // Nothing to show and nothing to create from here: the user's locations have
                // no worksheet, which is a setup question, not an error on this page.
                return View(new RequirementWorksheetViewModel
                {
                    CanEdit = _currentUser.HasPermission(Permissions.PurchaseWorksheetEdit),
                    CanProcess = CanProcess(),
                    DisplayLimit = DisplayLimit
                });
            }

            // A buyer works this page all day and comes back to it from every order it made.
            // Arriving at an unfiltered list each time is how a line gets processed twice.
            var filter = RememberFilter(code, vendorNo, purchOrderType, itemNo, locationCode);

            var selected = allowed.FirstOrDefault(w =>
                               string.Equals(w.Code, filter.Code, StringComparison.OrdinalIgnoreCase))
                           ?? await DefaultWorksheetOfAsync(allowed);

            return View(await BuildAsync(selected, allowed, filter));
        }

        /// <summary>
        /// Who is waiting for this line. Reached from the Reserved column, because a line
        /// cannot be judged - or deleted - without knowing which orders hang off it.
        /// </summary>
        public async Task<IActionResult> LineReservations(string code, int lineNo)
        {
            var worksheet = await FindAllowedAsync(code);

            if (worksheet == null)
            {
                return NotFound();
            }

            var line = await _context.RequirementWorksheetLines
                .AsNoTracking()
                .FirstOrDefaultAsync(l => l.Worksheet_Code == worksheet.Code && l.Line_No == lineNo);

            if (line == null)
            {
                return NotFound();
            }

            var entries = await _context.ReservationEntries
                .AsNoTracking()
                .Where(e => e.Reservation_Type == ReservationType.Worksheet
                            && e.Supply_Document_No == worksheet.Code
                            && e.Supply_Line_No == lineNo)
                .OrderByDescending(e => e.Status == ReservationStatus.Open)
                .ThenBy(e => e.Entry_No)
                .ToListAsync();

            var documentNos = entries.Select(e => e.Source_Document_No).Distinct().ToList();

            var customers = await _context.SalesInvoiceHeaders
                .AsNoTracking()
                .Where(h => h.Document_Type == "Order" && documentNos.Contains(h.Document_No))
                .Select(h => new { h.Document_No, h.Customer_No, h.Sell_to_Customer_Name })
                .ToListAsync();

            var vm = new RequirementWorksheetReservationsViewModel
            {
                Worksheet_Code = worksheet.Code,
                Line_No = lineNo,
                Item_No = line.Item_No,
                Description = line.Description,
                Reserved_Quantity = line.Reserved_Quantity,
                Rows = entries.Select(e =>
                {
                    var customer = customers.FirstOrDefault(c => c.Document_No == e.Source_Document_No);

                    return new RequirementWorksheetReservationRow
                    {
                        Entry_No = e.Entry_No,
                        Status = e.Status,
                        Source_Type = e.Source_Type,
                        Source_Document_No = e.Source_Document_No,
                        Source_Line_No = e.Source_Line_No,
                        Quantity = e.Quantity,
                        Customer_No = customer?.Customer_No,
                        Customer_Name = customer?.Sell_to_Customer_Name,
                        Created_By = e.Created_By,
                        Created_Date = e.Created_Date,
                        Status_Changed_By = e.Status_Changed_By,
                        Status_Changed_Date = e.Status_Changed_Date
                    };
                }).ToList()
            };

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.PurchaseWorksheetEdit)]
        public async Task<IActionResult> AddLine(
            string code, string? itemNo, string? locationCode, decimal? extraQuantity)
        {
            var worksheet = await FindAllowedAsync(code);

            if (worksheet == null)
            {
                return NotFound();
            }

            // The same check the type-ahead made, and the same catalogue fallback: a number
            // the dealer does not stock yet is created from master, so the buyer can queue a
            // part the first time anybody asks for it.
            var resolved = await this.ResolveLineEntityAsync("Item", itemNo);

            if (resolved.Error != null)
            {
                TempData["Error"] = resolved.Error;

                return RedirectToAction(nameof(Index), new { code = worksheet.Code });
            }

            if (!resolved.IsKnown || resolved.Code == null)
            {
                TempData["Error"] = $"Zboží '{itemNo}' není v číselníku Zboží.";

                return RedirectToAction(nameof(Index), new { code = worksheet.Code });
            }

            var location = (locationCode ?? "").Trim();

            if (location.Length == 0)
            {
                location = worksheet.Location_Code ?? "";
            }

            var (isKnown, locationFound) = await this.ResolveAsync("Location", location);

            if (!isKnown || locationFound == null)
            {
                TempData["Error"] = $"Lokace '{location}' není v číselníku Lokace.";

                return RedirectToAction(nameof(Index), new { code = worksheet.Code });
            }

            var extra = extraQuantity ?? 0m;

            if (extra < 0m)
            {
                TempData["Error"] = "Množství navíc nemůže být záporné.";

                return RedirectToAction(nameof(Index), new { code = worksheet.Code });
            }

            await using var transaction = await _context.Database.BeginTransactionAsync();

            var placement = await _worksheets.FindOrCreateLineAsync(
                worksheet, resolved.Code, locationFound, RequirementSource.Manual, null);

            placement.Line.Extra_Quantity += extra;
            placement.Line.Quantity = placement.Line.Reserved_Quantity + placement.Line.Extra_Quantity;

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            TempData["Result"] = placement.Created
                ? $"Řádek pro zboží {resolved.Code} přidán."
                : $"Zboží {resolved.Code} už v sešitu je - množství navíc zvýšeno na "
                  + $"{placement.Line.Extra_Quantity}.";

            if (resolved.Notice != null)
            {
                TempData["Notice"] = resolved.Notice;
            }

            return RedirectToAction(nameof(Index), new { code = worksheet.Code });
        }

        /// <summary>
        /// The editable columns of one line, saved together. Reserved_Quantity is not among
        /// them: it is the sum of the reservations and is only changed by reserving or
        /// cancelling in the sales order.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.PurchaseWorksheetEdit)]
        public async Task<IActionResult> UpdateLine(
            string code, int lineNo, decimal? extraQuantity, string? vendorNo,
            string? purchOrderType, DateOnly? neededDate, decimal? unitCost)
        {
            var worksheet = await FindAllowedAsync(code);

            if (worksheet == null)
            {
                return NotFound();
            }

            var line = await _context.RequirementWorksheetLines
                .FirstOrDefaultAsync(l => l.Worksheet_Code == worksheet.Code && l.Line_No == lineNo);

            if (line == null)
            {
                return NotFound();
            }

            if ((extraQuantity ?? 0m) < 0m)
            {
                TempData["Error"] = "Množství navíc nemůže být záporné.";

                return RedirectToAction(nameof(Index), new { code = worksheet.Code });
            }

            var (vendorKnown, vendorFound) = await this.ResolveAsync("Vendor", vendorNo);

            if (!vendorKnown)
            {
                TempData["Error"] = $"Dodavatel '{vendorNo}' není v číselníku Dodavatelé.";

                return RedirectToAction(nameof(Index), new { code = worksheet.Code });
            }

            var type = (purchOrderType ?? "").Trim();

            if (type.Length > 0 && !await _context.PurchOrderTypes.AnyAsync(t => t.Code == type))
            {
                TempData["Error"] = $"Typ objednávky '{type}' není v číselníku.";

                return RedirectToAction(nameof(Index), new { code = worksheet.Code });
            }

            line.Extra_Quantity = extraQuantity ?? 0m;
            line.Quantity = line.Reserved_Quantity + line.Extra_Quantity;
            line.Vendor_No = vendorFound;
            line.Purch_Order_Type = type.Length == 0 ? null : type;
            line.Needed_Date = neededDate;
            line.Unit_Cost = unitCost;

            await _context.SaveChangesAsync();

            TempData["Result"] = $"Řádek {lineNo} uložen.";

            return RedirectToAction(nameof(Index), new { code = worksheet.Code });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.PurchaseWorksheetEdit)]
        public async Task<IActionResult> DeleteLine(string code, int lineNo)
        {
            var worksheet = await FindAllowedAsync(code);

            if (worksheet == null)
            {
                return NotFound();
            }

            var line = await _context.RequirementWorksheetLines
                .FirstOrDefaultAsync(l => l.Worksheet_Code == worksheet.Code && l.Line_No == lineNo);

            if (line == null)
            {
                return RedirectToAction(nameof(Index), new { code = worksheet.Code });
            }

            // A line somebody's order is waiting on is not this page's to drop - the promise
            // was made on the sales order and has to be withdrawn there.
            if (line.Reserved_Quantity > 0m)
            {
                TempData["Error"] = "Řádek má rezervace, nejdřív je zrušte v prodejních objednávkách.";

                return RedirectToAction(nameof(Index), new { code = worksheet.Code });
            }

            _context.RequirementWorksheetLines.Remove(line);

            await _context.SaveChangesAsync();

            TempData["Result"] = $"Řádek {lineNo} smazán.";

            return RedirectToAction(nameof(Index), new { code = worksheet.Code });
        }

        /// <summary>
        /// The confirmation step. Shows how many orders would be made and which lines would
        /// be left behind, and writes nothing - pressing a button that silently creates
        /// documents for half a dozen vendors is not something anybody should do by accident.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ProcessPreview(
            string code, int[]? lineNos,
            string? vendorNo, string? purchOrderType, string? itemNo, string? locationCode)
        {
            var worksheet = await FindAllowedAsync(code);

            if (worksheet == null)
            {
                return NotFound();
            }

            if (!CanProcess())
            {
                return Forbid();
            }

            var selected = await ScopeAsync(
                worksheet.Code, lineNos, vendorNo, purchOrderType, itemNo, locationCode);

            return View("ProcessPreview", new WorksheetProcessPreviewViewModel
            {
                Worksheet_Code = worksheet.Code,
                Worksheet_Description = worksheet.Description,
                Line_Nos = selected,
                Ticked = lineNos is { Length: > 0 },
                Filter_Vendor_No = vendorNo,
                Filter_Purch_Order_Type = purchOrderType,
                Filter_Item_No = itemNo,
                Filter_Location_Code = locationCode,
                Result = await _processing.PreviewAsync(worksheet.Code, selected)
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Process(
            string code, int[]? lineNos,
            string? vendorNo, string? purchOrderType, string? itemNo, string? locationCode)
        {
            var worksheet = await FindAllowedAsync(code);

            if (worksheet == null)
            {
                return NotFound();
            }

            // Checked here as well as on the page: the page can only hide a button, and a
            // form posted straight at this action never saw it.
            if (!CanProcess())
            {
                return Forbid();
            }

            var selected = await ScopeAsync(
                worksheet.Code, lineNos, vendorNo, purchOrderType, itemNo, locationCode);

            if (selected.Count == 0)
            {
                TempData["Error"] = "Ve filtru není žádný řádek ke zpracování.";

                return RedirectToAction(nameof(Index), new { code = worksheet.Code });
            }

            var result = await _processing.ProcessAsync(worksheet.Code, selected);

            if (!result.Success)
            {
                TempData["Error"] = result.ErrorMessage;

                return RedirectToAction(nameof(Index), new { code = worksheet.Code });
            }

            return View("ProcessResult", new WorksheetProcessResultViewModel
            {
                Worksheet_Code = worksheet.Code,
                Result = result
            });
        }

        // --------------------------------------------------------------------

        /// <summary>
        /// Processing writes purchase orders, so it takes the worksheet right and the right
        /// to make that document. Either one alone would let somebody create a document they
        /// are not allowed to create, by a different door.
        /// </summary>
        private bool CanProcess() =>
            _currentUser.HasPermission(Permissions.PurchaseWorksheetProcess)
            && _currentUser.HasPermission(Permissions.Document("Purchase", "Order", "Edit"));

        private async Task<RequirementWorksheetViewModel> BuildAsync(
            RequirementWorksheetChoice selected,
            List<RequirementWorksheetChoice> allowed,
            WorksheetFilter filter)
        {
            var worksheet = await _context.RequirementWorksheets
                .AsNoTracking()
                .FirstAsync(w => w.Code == selected.Code);

            var vm = new RequirementWorksheetViewModel
            {
                Worksheet_Code = worksheet.Code,
                Worksheet_Description = worksheet.Description,
                Worksheet_Location_Code = worksheet.Location_Code,
                Default_Order_Type = worksheet.Default_Order_Type,
                Worksheets = allowed,
                OrderTypes = await _context.PurchOrderTypes.AsNoTracking().OrderBy(t => t.Code).ToListAsync(),
                Locations = await AllowedLocationsAsync(),
                Filter_Vendor_No = filter.Vendor_No,
                Filter_No_Vendor = filter.Vendor_No == NoVendorFilter,
                Filter_Purch_Order_Type = filter.Purch_Order_Type,
                Filter_Item_No = filter.Item_No,
                Filter_Location_Code = filter.Location_Code,
                CanEdit = _currentUser.HasPermission(Permissions.PurchaseWorksheetEdit),
                CanProcess = CanProcess(),
                DisplayLimit = DisplayLimit
            };

            var query = FilteredQuery(worksheet.Code, filter);

            vm.TotalCount = await query.CountAsync();

            var lines = await query
                .OrderBy(l => l.Vendor_No)
                .ThenBy(l => l.Line_No)
                .Take(DisplayLimit)
                .ToListAsync();

            var vendorNos = lines
                .Select(l => l.Vendor_No)
                .Where(no => !string.IsNullOrWhiteSpace(no))
                .Distinct()
                .ToList();

            var vendorNames = await _context.Vendors
                .AsNoTracking()
                .Where(v => vendorNos.Contains(v.No_))
                .ToDictionaryAsync(v => v.No_, v => v.Name);

            vm.Lines = lines.Select(l => new RequirementWorksheetLineViewModel
            {
                Line_No = l.Line_No,
                Item_No = l.Item_No,
                Description = l.Description,
                Make_Code = l.Make_Code,
                Location_Code = l.Location_Code,
                Unit_of_Measure = l.Unit_of_Measure,
                Reserved_Quantity = l.Reserved_Quantity,
                Extra_Quantity = l.Extra_Quantity,
                Quantity = l.Quantity,
                Vendor_No = l.Vendor_No,
                Vendor_Name = l.Vendor_No != null && vendorNames.TryGetValue(l.Vendor_No, out var name)
                    ? name
                    : null,
                Purch_Order_Type = l.Purch_Order_Type,
                Needed_Date = l.Needed_Date,
                Unit_Cost = l.Unit_Cost,
                Source = l.Source
            }).ToList();

            // The summary is over the whole worksheet, not the filtered page: it is what the
            // buyer checks the filter against.
            var all = await _context.RequirementWorksheetLines
                .AsNoTracking()
                .Where(l => l.Worksheet_Code == worksheet.Code)
                .Select(l => new { l.Vendor_No, l.Quantity, l.Unit_Cost })
                .ToListAsync();

            var allVendorNos = all
                .Select(l => l.Vendor_No)
                .Where(no => !string.IsNullOrWhiteSpace(no))
                .Distinct()
                .ToList();

            var allVendorNames = await _context.Vendors
                .AsNoTracking()
                .Where(v => allVendorNos.Contains(v.No_))
                .ToDictionaryAsync(v => v.No_, v => v.Name);

            vm.VendorTotals = all
                .GroupBy(l => string.IsNullOrWhiteSpace(l.Vendor_No) ? null : l.Vendor_No)
                .Select(g => new RequirementVendorTotal
                {
                    Vendor_No = g.Key,
                    Vendor_Name = g.Key != null && allVendorNames.TryGetValue(g.Key, out var name)
                        ? name
                        : null,
                    Line_Count = g.Count(),
                    Quantity = g.Sum(l => l.Quantity),
                    Amount = g.Sum(l => l.Quantity * (l.Unit_Cost ?? 0m))
                })
                .OrderBy(t => t.Vendor_No == null ? 0 : 1)
                .ThenBy(t => t.Vendor_No)
                .ToList();

            vm.VendorChoices = vm.VendorTotals
                .Where(t => t.Vendor_No != null)
                .Select(t => new RequirementVendorChoice { No_ = t.Vendor_No!, Name = t.Vendor_Name })
                .ToList();

            return vm;
        }

        /// <summary>The vendor filter's value for "nobody", which an empty string cannot say.</summary>
        public const string NoVendorFilter = "(none)";

        /// <summary>
        /// The worksheets of the locations this user may work at. Without Data.AllBranches a
        /// buyer in Brno has no business queuing parts into Prague's warehouse.
        /// </summary>
        private async Task<List<RequirementWorksheetChoice>> AllowedWorksheetsAsync()
        {
            // The location's worksheet is created on demand elsewhere; doing it here too means
            // the page is never empty just because nobody has reserved anything yet.
            await _worksheets.EnsureAllDefaultWorksheetsAsync();

            var query = _context.RequirementWorksheets.AsNoTracking().AsQueryable();

            if (!_currentUser.HasPermission(Permissions.DataAllBranches))
            {
                var locations = _currentUser.GetLocationCodes();

                query = query.Where(w => w.Location_Code != null && locations.Contains(w.Location_Code));
            }

            return await query
                .OrderBy(w => w.Code)
                .Select(w => new RequirementWorksheetChoice
                {
                    Code = w.Code,
                    Description = w.Description,
                    Location_Code = w.Location_Code
                })
                .ToListAsync();
        }

        /// <summary>
        /// Where the page opens: the user's own warehouse, and of its two worksheets the
        /// stock one - the fast queue is a place you go on purpose, not the view you land in.
        /// </summary>
        private async Task<RequirementWorksheetChoice> DefaultWorksheetOfAsync(
            List<RequirementWorksheetChoice> allowed)
        {
            var home = _currentUser.GetDefaultLocationCode();

            if (!string.IsNullOrWhiteSpace(home))
            {
                var location = await _context.Locations
                    .AsNoTracking()
                    .FirstOrDefaultAsync(l => l.Code == home);

                var wanted = location != null
                    ? location.WorksheetCodeFor(WorksheetKind.Stock)
                    : RequirementWorksheet.DefaultCodeFor(home, WorksheetKind.Stock);

                var stock = allowed.FirstOrDefault(w =>
                    string.Equals(w.Code, wanted, StringComparison.OrdinalIgnoreCase));

                if (stock != null)
                {
                    return stock;
                }
            }

            return allowed.FirstOrDefault(w =>
                       string.Equals(w.Location_Code, home, StringComparison.OrdinalIgnoreCase))
                   ?? allowed[0];
        }

        // ----- filters -------------------------------------------------------------

        /// <summary>The filter the page is showing, and the one it remembers.</summary>
        private sealed record WorksheetFilter(
            string? Code,
            string? Vendor_No,
            string? Purch_Order_Type,
            string? Item_No,
            string? Location_Code);

        private const string FilterSessionPrefix = "worksheet.filter.";

        /// <summary>
        /// A filter the request names is used and kept; one it does not name comes back from
        /// the session. Named-but-empty clears it, which is why this asks the query string
        /// whether the key is there rather than whether the value is blank - those are two
        /// different answers and only one of them means "show me everything".
        /// </summary>
        private WorksheetFilter RememberFilter(
            string? code, string? vendorNo, string? purchOrderType, string? itemNo,
            string? locationCode)
        {
            return new WorksheetFilter(
                Remember("code", code),
                Remember("vendorNo", vendorNo),
                Remember("purchOrderType", purchOrderType),
                Remember("itemNo", itemNo),
                Remember("locationCode", locationCode));
        }

        private string? Remember(string name, string? value)
        {
            var session = HttpContext.Session;
            var key = FilterSessionPrefix + name;

            if (!Request.Query.ContainsKey(name))
            {
                var kept = session.GetString(key);

                return string.IsNullOrWhiteSpace(kept) ? null : kept;
            }

            var trimmed = (value ?? "").Trim();

            if (trimmed.Length == 0)
            {
                session.Remove(key);

                return null;
            }

            session.SetString(key, trimmed);

            return trimmed;
        }

        /// <summary>
        /// Which lines the action works on: the ticked ones, or every line the filter is
        /// showing. "All" has to mean what the buyer can see - processing lines hidden by a
        /// filter is how an order appears for a vendor nobody was looking at.
        /// </summary>
        private async Task<List<int>> ScopeAsync(
            string worksheetCode, int[]? lineNos,
            string? vendorNo, string? purchOrderType, string? itemNo, string? locationCode)
        {
            if (lineNos is { Length: > 0 })
            {
                return lineNos.Distinct().OrderBy(n => n).ToList();
            }

            var filter = new WorksheetFilter(worksheetCode, vendorNo, purchOrderType, itemNo, locationCode);

            return await FilteredQuery(worksheetCode, filter)
                .OrderBy(l => l.Line_No)
                .Select(l => l.Line_No)
                .ToListAsync();
        }

        private IQueryable<RequirementWorksheetLine> FilteredQuery(
            string worksheetCode, WorksheetFilter filter)
        {
            var query = _context.RequirementWorksheetLines
                .AsNoTracking()
                .Where(l => l.Worksheet_Code == worksheetCode);

            if (filter.Vendor_No == NoVendorFilter)
            {
                query = query.Where(l => l.Vendor_No == null || l.Vendor_No == "");
            }
            else if (!string.IsNullOrWhiteSpace(filter.Vendor_No))
            {
                var vendor = filter.Vendor_No;

                query = query.Where(l => l.Vendor_No == vendor);
            }

            if (!string.IsNullOrWhiteSpace(filter.Purch_Order_Type))
            {
                var type = filter.Purch_Order_Type;

                query = query.Where(l => l.Purch_Order_Type == type);
            }

            if (!string.IsNullOrWhiteSpace(filter.Location_Code))
            {
                var location = filter.Location_Code;

                query = query.Where(l => l.Location_Code == location);
            }

            if (!string.IsNullOrWhiteSpace(filter.Item_No))
            {
                var term = filter.Item_No.Trim();

                query = query.Where(l => l.Item_No != null && l.Item_No.StartsWith(term));
            }

            return query;
        }

        /// <summary>The locations the filter may offer - the user's own, unless they see all.</summary>
        private async Task<List<Location>> AllowedLocationsAsync()
        {
            var query = _context.Locations.AsNoTracking().AsQueryable();

            if (!_currentUser.HasPermission(Permissions.DataAllBranches))
            {
                var locations = _currentUser.GetLocationCodes();

                query = query.Where(l => locations.Contains(l.Code));
            }

            return await query.OrderBy(l => l.Code).ToListAsync();
        }

        private async Task<RequirementWorksheet?> FindAllowedAsync(string? code)
        {
            if (string.IsNullOrWhiteSpace(code))
            {
                return null;
            }

            var worksheet = await _context.RequirementWorksheets
                .FirstOrDefaultAsync(w => w.Code == code);

            if (worksheet == null)
            {
                return null;
            }

            if (_currentUser.HasPermission(Permissions.DataAllBranches)
                || _currentUser.IsLocationAllowed(worksheet.Location_Code))
            {
                return worksheet;
            }

            return null;
        }
    }
}
