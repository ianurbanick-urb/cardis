using System.Globalization;
using CARDIS.Authorization;
using CARDIS.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using CARDIS.Models;
using CARDIS.Services;
using CARDIS.ViewModels;

namespace CARDIS.Controllers
{
    [HasDocumentPermission("Sales", "View")]
    public class SalesInvoiceHeadersController : DocumentCardController
    {
        // The document types a new Sales document can be created as - i.e. the ones that
        // have a No. Series behind them. Document_Type itself is never shown on the card
        // (it comes from the route and travels in a hidden field), so this list is what
        // the Index page offers in its "New ..." buttons.
        private static readonly string[] DocumentTypes = { "Quote", "Order", "Invoice", "Credit Memo" };

        // What a line on a sales document can be. A vehicle is sold by its VIN - the car in
        // stock, not a model from the catalogue - which is what the vehicle sales entry
        // writes onto the invoice it makes, so there is no Model here.
        private static readonly string[] LineTypes =
        {
            DocumentLineTypes.Item,
            DocumentLineTypes.Vehicle,
            DocumentLineTypes.Account,
            DocumentLineTypes.Labor,
            DocumentLineTypes.Comment
        };

        private readonly CardisDbContext _context;
        private readonly NumberSeriesService _numberSeriesService;
        private readonly SalesInvoicePostingService _postingService;
        private readonly SalesShipmentPostingService _shipmentPostingService;
        private readonly ICurrentUserService _currentUser;
        private readonly IDocumentDefaultsService _defaults;
        private readonly IReservationService _reservations;
        private readonly IReservationChainService _chains;
        private readonly IReservationCoverageService _coverage;
        private readonly IDeletionGuard _deletionGuard;

        /// <summary>
        /// Cancelling is not one of the service's modes - it is the opposite of reserving -
        /// but on the card it is a fourth item in the same menu, so it travels as a mode.
        /// </summary>
        private const string ReserveMode_Cancel = "Cancel";

        /// <summary>Where the Rezervovat outcome waits while the card is redirected to.</summary>
        private const string ReservationSummaryKey = "ReservationSummary";

        /// <summary>Where the Vydat outcome waits while the card is redirected to.</summary>
        private const string ShipSummaryKey = "ShipSummary";

        private const string ShipModeAll = "All";
        private const string ShipModeSelected = "Selected";

        public SalesInvoiceHeadersController(
            CardisDbContext context, NumberSeriesService numberSeriesService, SalesInvoicePostingService postingService,
            SalesShipmentPostingService shipmentPostingService, ICurrentUserService currentUser,
            IDocumentDefaultsService defaults, IReservationService reservations,
            IReservationChainService chains, IReservationCoverageService coverage,
            IDeletionGuard deletionGuard)
        {
            _context = context;
            _numberSeriesService = numberSeriesService;
            _postingService = postingService;
            _shipmentPostingService = shipmentPostingService;
            _currentUser = currentUser;
            _defaults = defaults;
            _reservations = reservations;
            _chains = chains;
            _coverage = coverage;
            _deletionGuard = deletionGuard;
        }

        private static string? GetNoSeriesRegisterFor(string documentType) => documentType switch
        {
            "Quote" => NoSeriesRegisters.SalesQuote,
            "Order" => NoSeriesRegisters.SalesOrder,
            "Invoice" => NoSeriesRegisters.SalesInvoice,
            "Credit Memo" => NoSeriesRegisters.SalesCreditMemo,
            _ => null
        };

        public async Task<IActionResult> Index(string? documentType = null, string? branch = null)
        {
            var query = _context.SalesInvoiceHeaders.AsQueryable();

            if (!string.IsNullOrWhiteSpace(documentType))
            {
                query = query.Where(h => h.Document_Type == documentType);
            }

            // A user sees their own branch. Data.AllBranches lifts that and offers a filter
            // instead, so one person can look across branches without leaving the list.
            var seesAllBranches = _currentUser.HasPermission(Permissions.DataAllBranches);

            if (!seesAllBranches)
            {
                query = query.Where(h => h.Branch_ID == _currentUser.BranchCode);
            }
            else if (!string.IsNullOrWhiteSpace(branch))
            {
                query = query.Where(h => h.Branch_ID == branch);
            }

            var headers = await query
                .OrderBy(h => h.Document_Type)
                .ThenBy(h => h.Document_No)
                .ToListAsync();

            ViewBag.DocumentTypeFilter = documentType;
            ViewBag.DocumentTypes = DocumentTypes;
            ViewBag.BranchFilter = branch;
            ViewBag.ShowBranchFilter = seesAllBranches;
            ViewBag.Branches = seesAllBranches
                ? await _context.Branches
                    .AsNoTracking()
                    .Where(b => b.Code != null)
                    .OrderBy(b => b.Code)
                    .Select(b => b.Code!)
                    .ToListAsync()
                : new List<string>();

            return View(headers);
        }

        /// <summary>
        /// A document is made at one of the user's locations - that location picks the number
        /// series and is then fixed. With a single location there is nothing to ask, so the
        /// document is created straight away.
        /// </summary>
        [HttpGet]
        [HasDocumentPermission("Sales", "Edit")]
        public async Task<IActionResult> New(string documentType = "Invoice")
        {
            if (!DocumentTypes.Contains(documentType))
            {
                TempData["PostError"] = $"Typ dokladu '{documentType}' nelze vytvořit.";
                return RedirectToAction("Index");
            }

            var locations = _currentUser.GetLocationCodes();

            if (locations.Count == 0)
            {
                TempData["PostError"] = "Nemáte přiřazenou žádnou lokaci, doklad nelze založit.";
                return RedirectToAction("Index", new { documentType });
            }

            if (locations.Count == 1)
            {
                return await CreateDocumentAsync(documentType, locations[0]);
            }

            return View("NewDocument", new NewDocumentViewModel
            {
                Controller = "SalesInvoiceHeaders",
                DocumentType = documentType,
                Caption = $"Sales {documentType}",
                BranchCode = _currentUser.BranchCode,
                Locations = locations,
                SelectedLocation = _currentUser.GetDefaultLocationCode()
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasDocumentPermission("Sales", "Edit")]
        public Task<IActionResult> New(string documentType, string locationCode) =>
            CreateDocumentAsync(documentType, locationCode);

        private async Task<IActionResult> CreateDocumentAsync(string documentType, string? locationCode)
        {
            if (!DocumentTypes.Contains(documentType))
            {
                TempData["PostError"] = $"Typ dokladu '{documentType}' nelze vytvořit.";
                return RedirectToAction("Index");
            }

            if (!_currentUser.IsLocationAllowed(locationCode))
            {
                TempData["PostError"] = $"Lokace {locationCode} není mezi vašimi lokacemi.";
                return RedirectToAction("Index", new { documentType });
            }

            var registerCode = GetNoSeriesRegisterFor(documentType);

            if (registerCode == null)
            {
                TempData["PostError"] = $"Typ dokladu '{documentType}' nemá číselnou řadu.";
                return RedirectToAction("Index", new { documentType });
            }

            var (documentNo, error) = await _numberSeriesService.GetNextNoAsync(
                registerCode, _currentUser.BranchCode, locationCode);

            // Every document card shows its No., so there is no point opening one without a
            // number - send the user back to the list with the reason instead.
            if (string.IsNullOrEmpty(documentNo))
            {
                TempData["PostError"] = error ?? "Nepodařilo se přidělit číslo dokladu.";
                return RedirectToAction("Index", new { documentType });
            }

            var header = new SalesInvoiceHeader
            {
                Document_Type = documentType,
                Document_No = documentNo,
                Status = "Draft",
                Branch_ID = _currentUser.BranchCode,

                // The day the document came into being. Filled here rather than left for the
                // user: every document has one, it is almost always today, and a card that
                // opens with the box empty makes the user type what the system already knows.
                Document_Date = DateOnly.FromDateTime(DateTime.Today),

                Location_Code = locationCode
            };

            // Who is selling. AspNetUsers.Salesperson_Code is the link, the same one the
            // defaults service reads when a customer is picked - so the document and the card
            // agree about it from the moment it exists.
            header.Salesperson_Code = await _context.Users
                .AsNoTracking()
                .Where(u => u.Id == _currentUser.UserId)
                .Select(u => u.Salesperson_Code)
                .FirstOrDefaultAsync();

            _context.SalesInvoiceHeaders.Add(header);
            await _context.SaveChangesAsync();

            return RedirectToAction("Card", new { documentType = header.Document_Type, no = header.Document_No });
        }

        public async Task<IActionResult> Card(string documentType, string no)
        {
            var header = await _context.SalesInvoiceHeaders
                .FirstOrDefaultAsync(h => h.Document_Type == documentType && h.Document_No == no);

            if (header == null)
            {
                return NotFound();
            }

            var vm = new SalesInvoiceHeaderCardViewModel
            {
                OriginalDocumentType = header.Document_Type,
                OriginalNo = header.Document_No,
                Document_Type = header.Document_Type,
                Document_No = header.Document_No,
                Order_No = header.Order_No,
                Quote_No = header.Quote_No,
                Posting_Date = header.Posting_Date,
                Document_Date = header.Document_Date,
                Due_Date = header.Due_Date,
                Promised_Delivery_Date = header.Promised_Delivery_Date,
                Customer_No = header.Customer_No,
                Sell_to_Customer_Name = header.Sell_to_Customer_Name,
                Bill_to_Customer_No = header.Bill_to_Customer_No,
                Bill_to_Customer_Name = header.Bill_to_Customer_Name,
                Phone_No = header.Phone_No,
                E_Mail = header.E_Mail,
                General_Group_Code = header.General_Group_Code,
                VAT_Group_Code = header.VAT_Group_Code,
                Currency_Code = header.Currency_Code,
                Payment_Terms_Code = header.Payment_Terms_Code,
                Payment_Method_Code = header.Payment_Method_Code,
                Customer_Posting_Group = header.Customer_Posting_Group,
                Salesperson_Code = header.Salesperson_Code,
                Purch_Order_Type = header.Purch_Order_Type,
                Branch_ID = header.Branch_ID,
                Location_Code = header.Location_Code,
                Amount = header.Amount,
                Amount_Including_VAT = header.Amount_Including_VAT,
                Status = header.Status
            };

            // Handed to the card so the pricing query can say who is buying; the header
            // has no price band of its own, it is the customer's.
            ViewBag.SalesPriceGroup = await SalesPriceGroupAsync(header);

            if (header.Document_Type == "Order" && header.Status == "Converted")
            {
                var convertedInvoice = await _context.SalesInvoiceHeaders
                    .Where(h => h.Document_Type == "Invoice" && h.Order_No == header.Document_No)
                    .Select(h => h.Document_No)
                    .FirstOrDefaultAsync();

                ViewBag.ConvertedToInvoiceNo = convertedInvoice;
            }

            if (header.Document_Type == "Quote" && header.Status == "Converted")
            {
                var convertedOrder = await _context.SalesInvoiceHeaders
                    .Where(h => h.Document_Type == "Order" && h.Quote_No == header.Document_No)
                    .Select(h => h.Document_No)
                    .FirstOrDefaultAsync();

                ViewBag.ConvertedToOrderNo = convertedOrder;
            }

            vm.Lines = await LineRowsAsync(documentType, no);

            FillLineTypeChoices(vm, vm.Lines.Select(l => l.Type));

            // Only an order promises goods, so only an order shows the column, the labels
            // and the button. A quote has not been agreed to and an invoice is the
            // settlement of a promise already kept.
            vm.ReservationsApply = header.Document_Type == "Order" && header.Status != "Converted";

            if (vm.ReservationsApply)
            {
                vm.CanReserve = _currentUser.HasPermission(Permissions.SalesOrderReserve);
                vm.CanCancelReservation =
                    _currentUser.HasPermission(Permissions.SalesOrderCancelReservation);

                await ApplyCoverageAsync(header, vm.Lines);

                vm.CanShip = _currentUser.HasPermission(Permissions.SalesShipmentPost);

                if (vm.CanShip)
                {
                    var lines = await _context.SalesInvoiceLines
                        .AsNoTracking()
                        .Where(l => l.Document_Type == "Order" && l.Document_No == header.Document_No)
                        .ToListAsync();

                    (vm.ShipAvailableLineCount, vm.ShipOutstandingLineCount) =
                        await ShipCountsAsync(header, lines);
                }
            }

            if (TempData[ReservationSummaryKey] is string summaryJson)
            {
                ViewBag.ReservationSummary = System.Text.Json.JsonSerializer
                    .Deserialize<ReservationActionSummary>(summaryJson);
            }

            if (TempData[ShipSummaryKey] is string shipSummaryJson)
            {
                ViewBag.ShipSummary = System.Text.Json.JsonSerializer
                    .Deserialize<ShipActionSummary>(shipSummaryJson);
            }

            // Why Smazat cannot be pressed, straight from the guard that would refuse the
            // post anyway - so the button says it instead of the user finding out by trying.
            var deleteRefusal = (await _deletionGuard.CheckDocumentAsync(
                DeletionModules.Sales, header.Document_Type, header.Document_No)).Message;

            ViewBag.DeleteRefusal = deleteRefusal;

            // The sales order is the one document on the new skeleton. The others render the
            // card they always have - the brief moves one document at a time, and the old
            // view is untouched so nothing of theirs can be lost on the way.
            if (header.Document_Type != "Order")
            {
                return View(vm);
            }

            await FillOrderCardAsync(vm, header, deleteRefusal);

            return View("OrderCard", vm);
        }

        // ==================================================================
        // The new document skeleton: title bar + header + lines
        //
        // Everything the shared pieces need is worked out here rather than in the view, so
        // another document type can fill the same two view models and get the same card.
        // ==================================================================

        /// <summary>
        /// Fills <see cref="SalesInvoiceHeaderCardViewModel.TitleBar"/> and
        /// <see cref="SalesInvoiceHeaderCardViewModel.LinesPanel"/>, plus the spelled-out
        /// values the header shows as plain text.
        /// </summary>
        private async Task FillOrderCardAsync(
            SalesInvoiceHeaderCardViewModel vm, SalesInvoiceHeader header, string? deleteRefusal)
        {
            var editable = header.Status != "Converted";

            vm.CustomerDisplayName = string.IsNullOrWhiteSpace(header.Customer_No)
                ? null
                : header.Sell_to_Customer_Name
                  ?? await _context.Customers
                      .AsNoTracking()
                      .Where(c => c.CustomerNo == header.Customer_No)
                      .Select(c => c.Name)
                      .FirstOrDefaultAsync();

            vm.BranchDisplay = string.IsNullOrWhiteSpace(header.Branch_ID)
                ? null
                : await _context.Branches
                    .AsNoTracking()
                    .Where(b => b.Code == header.Branch_ID)
                    .Select(b => b.Description ?? b.Code)
                    .FirstOrDefaultAsync() ?? header.Branch_ID;

            vm.LocationDisplay = string.IsNullOrWhiteSpace(header.Location_Code)
                ? null
                : await _context.Locations
                    .AsNoTracking()
                    .Where(l => l.Code == header.Location_Code)
                    .Select(l => l.Description)
                    .FirstOrDefaultAsync() ?? header.Location_Code;

            vm.SalespersonDisplay = await SalespersonDisplayAsync(header.Salesperson_Code);

            // IČ and DIČ belong to the customer, not to the document, so they are read from
            // the customer's own record every time the card is drawn. When the customer is
            // swapped on the open page, document-defaults.js refreshes them from the same
            // values the defaults endpoint already answers with.
            if (!string.IsNullOrWhiteSpace(header.Customer_No))
            {
                var registration = await _context.Customers
                    .AsNoTracking()
                    .Where(c => c.CustomerNo == header.Customer_No)
                    .Select(c => new { c.RegistrationNo, c.VATRegistrationNo })
                    .FirstOrDefaultAsync();

                vm.CustomerRegistrationNo = registration?.RegistrationNo;
                vm.CustomerVatRegistrationNo = registration?.VATRegistrationNo;
            }

            vm.TitleBar = new DocumentTitleBarViewModel
            {
                Caption = "Prodejní objednávka",
                DocumentNo = header.Document_No,
                PartyName = vm.CustomerDisplayName,
                PartyMissing = "zákazník nevybrán",
                Status = OrderStatusChip(header, vm.Lines),
                ShowSaveStatus = editable,
                Actions = BuildOrderActions(header, editable, deleteRefusal)
            };

            vm.LinesPanel = BuildLinesPanel(vm, header, editable);
        }

        /// <summary>
        /// Who is selling, in words. The document's own salesperson when it has one;
        /// otherwise the signed-in user, which is what a document created now would be
        /// stamped with - so the card never shows a blank where a name belongs.
        /// </summary>
        private async Task<string?> SalespersonDisplayAsync(string? code)
        {
            if (string.IsNullOrWhiteSpace(code))
            {
                return _currentUser.IsSignedIn ? _currentUser.DisplayName : null;
            }

            var description = await _context.Salespersons
                .AsNoTracking()
                .Where(s => s.Code == code)
                .Select(s => s.Description)
                .FirstOrDefaultAsync();

            return string.IsNullOrWhiteSpace(description) ? code : $"{description} ({code})";
        }

        /// <summary>
        /// The state label beside the title, read from what the document already records -
        /// no new column, and nothing that posting does not already decide.
        /// </summary>
        private static DocumentStatusChip OrderStatusChip(
            SalesInvoiceHeader header, IReadOnlyList<SalesInvoiceLineRowViewModel> lines)
        {
            // Billing is the one state the order itself does not record - SalesOrderStatus
            // stops at Shipped - so it is read from the lines, and only when everything that
            // went out has been billed. Everything else is the stored status, translated.
            var ordered = lines.Sum(l => l.Quantity ?? 0m);
            var invoiced = lines.Sum(l => l.Quantity_Invoiced ?? 0m);

            if (header.Status != SalesOrderStatus.Converted && invoiced > 0m)
            {
                return invoiced >= ordered && ordered > 0m
                    ? new DocumentStatusChip("Fakturováno", "invoiced")
                    : new DocumentStatusChip("Částečně fakturováno", "invoiced");
            }

            return header.Status switch
            {
                SalesOrderStatus.Converted => new DocumentStatusChip("Zkonvertováno", "closed"),
                SalesOrderStatus.Shipped => new DocumentStatusChip("Vydáno", "shipped"),
                SalesOrderStatus.PartiallyShipped => new DocumentStatusChip("Částečně vydáno", "shipped"),
                _ => new DocumentStatusChip("Rozpracováno", "draft")
            };
        }

        /// <summary>
        /// The buttons that act on the document as a whole. A list rather than markup, so a
        /// card gains a button by adding an entry here and the bar lays it out.
        /// </summary>
        private List<DocumentActionViewModel> BuildOrderActions(
            SalesInvoiceHeader header, bool editable, string? deleteRefusal)
        {
            var actions = new List<DocumentActionViewModel>();

            // Účtovat used to open one dialog that could ship, invoice, or both. Shipping
            // moved to Vydat above the lines (its own button, its own confirmation) and no
            // longer lives here at all. Billing has nowhere to go yet, so it is shown but
            // dead until "Vytvořit fakturu" is built - see Fakturovat below for where the
            // old dialog's invoicing half still runs in the meantime.
            if (editable && _currentUser.HasAnyPermission(
                    Permissions.SalesShipmentPost, Permissions.SalesInvoicePost))
            {
                actions.Add(new DocumentActionViewModel
                {
                    Text = "Vytvořit fakturu",
                    Style = "btn-success",
                    TestId = "create-invoice",
                    DisabledReason = "Připravujeme"
                });
            }

            // Not asked for by name, but Účtovat's billing half (CreateInvoiceFromShipmentsAsync,
            // via the PostOrder dialog) has to stay reachable from somewhere until Vytvořit
            // fakturu above actually works - see the brief's own instruction not to drop a
            // working capability without one. The dialog still offers to ship too; that is
            // harmless (ShipAsync is the same call either way) but is not the way in any more,
            // which "(dočasně)" is here to say out loud rather than leave to be discovered.
            if (editable && _currentUser.HasPermission(Permissions.SalesInvoicePost))
            {
                actions.Add(new DocumentActionViewModel
                {
                    Text = "Fakturovat (dočasně)",
                    Style = "btn-outline-success",
                    TestId = "post-document",
                    Url = Url.Action("PostOrder", "SalesInvoiceHeaders", new { no = header.Document_No })
                });
            }

            // Smazat sits apart from Účtovat: destructive, outlined, and last but for the way
            // back. Drawn even when it cannot be used, with the guard's reason in its
            // tooltip, so the user reads why instead of pressing to find out.
            actions.Add(new DocumentActionViewModel
            {
                Text = "Smazat",
                Style = "btn-outline-danger",
                Controller = "SalesInvoiceHeaders",
                Action = "Delete",
                RequiredPermission = Permissions.Document("Sales", header.Document_Type, "Delete"),
                DisabledReason = deleteRefusal,
                SkipSave = true,
                TestId = "delete-document",
                Confirm = $"Smazat doklad {header.Document_No}? Doklad i všechny jeho řádky budou "
                    + "nenávratně smazány a jeho číslo se znovu nepoužije.",
                FormValues = new Dictionary<string, string?>
                {
                    ["documentType"] = header.Document_Type,
                    ["no"] = header.Document_No
                }
            });

            actions.Add(new DocumentActionViewModel
            {
                Text = "Zpět na seznam",
                Style = "btn-secondary",
                TestId = "back-to-list",
                Url = Url.Action("Index", "SalesInvoiceHeaders", new { documentType = header.Document_Type })
            });

            return actions;
        }

        /// <summary>The lines panel: the rows, and where a change to one is posted.</summary>
        private DocumentLinesViewModel BuildLinesPanel(
            SalesInvoiceHeaderCardViewModel vm, SalesInvoiceHeader header, bool editable) =>
            new()
            {
                DocumentType = header.Document_Type,
                DocumentNo = header.Document_No,
                Controller = "SalesInvoiceHeaders",
                Editable = editable,

                // Deleting a row is its own right, and the bin is drawn only for somebody who
                // holds it - the server asks the guard again when one is pressed.
                CanDelete = editable && _currentUser.HasPermission(
                    Permissions.Document("Sales", header.Document_Type, "Delete")),

                ShowSelection = vm.ShowReservationButton,
                ShowCoverage = vm.ReservationsApply,
                Rows = vm.Lines,
                LineTypes = vm.LineTypes,
                DefaultLineType = vm.DefaultLineType,
                DefaultQuantity = vm.DefaultQuantity,
                GeneralGroupCode = header.General_Group_Code,
                LocationCode = header.Location_Code,
                SalesPriceGroup = ViewBag.SalesPriceGroup as string,
                Amount = header.Amount,
                AmountIncludingVAT = header.Amount_Including_VAT,
                CurrencyCode = header.Currency_Code
            };

        /// <summary>The rows of one document, as the card and the lines table show them.</summary>
        private Task<List<SalesInvoiceLineRowViewModel>> LineRowsAsync(string documentType, string no) =>
            _context.SalesInvoiceLines
                .AsNoTracking()
                .Where(l => l.Document_Type == documentType && l.Document_No == no)
                .OrderBy(l => l.Line_No)
                .Select(l => new SalesInvoiceLineRowViewModel
                {
                    Line_No = l.Line_No,
                    Type = l.Type,
                    No_ = l.No_,
                    Location_Code = l.Location_Code,
                    Description = l.Description,
                    Unit_of_Measure = l.Unit_of_Measure,
                    Quantity = l.Quantity,
                    Unit_Price = l.Unit_Price,
                    Product_Group_Code = l.Product_Group_Code,
                    VAT_Prod_Posting_Group = l.VAT_Prod_Posting_Group,
                    Line_Discount_Percent = l.Line_Discount_Percent,
                    Line_Amount = l.Line_Amount,
                    VAT_Percent = l.VAT_Percent,
                    Amount_Including_VAT = l.Amount_Including_VAT,
                    Reserved_Quantity = l.Reserved_Quantity,
                    Quantity_Shipped = l.Quantity_Shipped,
                    Quantity_Invoiced = l.Quantity_Invoiced
                })
                .ToListAsync();

        /// <summary>
        /// What is promising each row, for the cover label. A row the service says nothing
        /// about cannot be reserved at all, and is left without a label - which the card
        /// reads differently from a label saying "Bez krytí".
        /// </summary>
        private async Task ApplyCoverageAsync(
            SalesInvoiceHeader header, List<SalesInvoiceLineRowViewModel> rows)
        {
            var coverage = await _coverage.ForOrderAsync(header.Document_No);

            foreach (var line in rows)
            {
                if (coverage.TryGetValue(line.Line_No, out var lineCoverage))
                {
                    line.Coverage = lineCoverage;
                    line.Coverage_Badge = _coverage.BadgeFor(lineCoverage);
                }
            }
        }

        /// <summary>
        /// What the new-line row offers and what it starts on. Both come from the server, so
        /// a line added without JavaScript starts as the same type as one added from the card.
        /// </summary>
        private static void FillLineTypeChoices(SalesInvoiceHeaderCardViewModel vm, IEnumerable<string?> lineTypes)
        {
            vm.LineTypes = LineTypes;
            vm.DefaultLineType = DocumentLineTypes.DefaultFor(lineTypes, LineTypes);
        }

        /// <summary>The types of the lines this document already has.</summary>
        private async Task<List<string?>> LineTypesOfAsync(string documentType, string no) =>
            await _context.SalesInvoiceLines
                .Where(l => l.Document_Type == documentType && l.Document_No == no)
                .Select(l => l.Type)
                .ToListAsync();

        private Task<List<string?>> LineTypesOfAsync(SalesInvoiceHeader header) =>
            LineTypesOfAsync(header.Document_Type, header.Document_No);

        /// <summary>
        /// The type a new line on this document starts as, read from the document itself -
        /// used when a line is posted without one at all.
        /// </summary>
        private async Task<string> DefaultLineTypeAsync(string documentType, string no) =>
            DocumentLineTypes.DefaultFor(await LineTypesOfAsync(documentType, no), LineTypes);

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasDocumentPermission("Sales", "Edit")]
        public async Task<IActionResult> Card(SalesInvoiceHeaderCardViewModel vm)
        {
            var existing = await _context.SalesInvoiceHeaders
                .FirstOrDefaultAsync(h => h.Document_Type == vm.OriginalDocumentType && h.Document_No == vm.OriginalNo);

            if (existing == null)
            {
                return NotFound();
            }

            await ValidateLookupFieldsAsync(vm);

            if (!ModelState.IsValid)
            {
                FillLineTypeChoices(vm, await LineTypesOfAsync(existing));

                return View(vm);
            }

            if (existing.Status == "Converted")
            {
                TempData["PostError"] = "Order byl již zkonvertován na Invoice a nelze dále upravovat.";
                return RedirectToAction("Card", new { documentType = existing.Document_Type, no = existing.Document_No });
            }

            var verdict = await CustomerChangeVerdictAsync(existing, vm);

            if (verdict.Refusal != null)
            {
                ModelState.AddModelError(nameof(vm.Customer_No), verdict.Refusal);

                FillLineTypeChoices(vm, await LineTypesOfAsync(existing));

                return View(vm);
            }

            if (verdict.Warning != null)
            {
                TempData["HeaderWarning"] = verdict.Warning;
            }

            await ApplyHeaderEditsAsync(existing, vm);

            await _context.SaveChangesAsync();

            return RedirectToAction("Card", new { documentType = existing.Document_Type, no = existing.Document_No });
        }

        /// <summary>
        /// Copies the card's fields onto the document and then lets the customer fill what
        /// is still blank. The browser normally filled those the moment the customer was
        /// picked; doing it again here is what makes a document written without JavaScript
        /// - an import, a direct post - come out the same.
        /// </summary>
        /// <summary>
        /// Returns whether the customer or the payer just moved - the one thing an autosave
        /// cannot patch back into the page on its own, because it re-prices lines that live
        /// in a form of their own and names a payer that autosave's field list never carried.
        /// SaveHeader uses this to ask the browser for a full reload instead.
        /// </summary>
        private async Task<bool> ApplyHeaderEditsAsync(SalesInvoiceHeader existing, SalesInvoiceHeaderCardViewModel vm)
        {
            // Only the fields this post actually carried are written. A post that says
            // nothing about the customer leaves the customer as the database has it, so no
            // action can blank a header by posting less than the whole card.
            var posted = PostedHeaderFields();

            var customerChanged = posted.Has(nameof(vm.Customer_No))
                && !string.Equals(existing.Customer_No, vm.Customer_No, StringComparison.OrdinalIgnoreCase);

            if (posted.Has(nameof(vm.Posting_Date))) existing.Posting_Date = vm.Posting_Date;
            if (posted.Has(nameof(vm.Document_Date))) existing.Document_Date = vm.Document_Date;
            if (posted.Has(nameof(vm.Due_Date))) existing.Due_Date = vm.Due_Date;
            if (posted.Has(nameof(vm.Promised_Delivery_Date))) existing.Promised_Delivery_Date = vm.Promised_Delivery_Date;
            if (posted.Has(nameof(vm.Customer_No))) existing.Customer_No = vm.Customer_No;
            if (posted.Has(nameof(vm.Sell_to_Customer_Name))) existing.Sell_to_Customer_Name = vm.Sell_to_Customer_Name;
            if (posted.Has(nameof(vm.General_Group_Code))) existing.General_Group_Code = vm.General_Group_Code;
            if (posted.Has(nameof(vm.VAT_Group_Code))) existing.VAT_Group_Code = vm.VAT_Group_Code;
            if (posted.Has(nameof(vm.Customer_Posting_Group))) existing.Customer_Posting_Group = vm.Customer_Posting_Group;
            if (posted.Has(nameof(vm.Salesperson_Code))) existing.Salesperson_Code = vm.Salesperson_Code;
            if (posted.Has(nameof(vm.Purch_Order_Type))) existing.Purch_Order_Type = vm.Purch_Order_Type;
            if (posted.Has(nameof(vm.Currency_Code))) existing.Currency_Code = vm.Currency_Code;
            if (posted.Has(nameof(vm.Payment_Terms_Code))) existing.Payment_Terms_Code = vm.Payment_Terms_Code;
            if (posted.Has(nameof(vm.Payment_Method_Code))) existing.Payment_Method_Code = vm.Payment_Method_Code;
            if (posted.Has(nameof(vm.Phone_No))) existing.Phone_No = vm.Phone_No;
            if (posted.Has(nameof(vm.E_Mail))) existing.E_Mail = vm.E_Mail;

            // The payer follows the customer unless the post names one of their own.
            var payerChanged = posted.Has(nameof(vm.Bill_to_Customer_No))
                && !string.Equals(existing.Bill_to_Customer_No, vm.Bill_to_Customer_No, StringComparison.OrdinalIgnoreCase);

            if (payerChanged)
            {
                existing.Bill_to_Customer_No = vm.Bill_to_Customer_No;
            }

            // The card locks these, so what the form says about them is ignored: the No. and
            // the branch identify the document, the location picked the number series it was
            // given, and the totals are added up from the lines.
            //   Document_No, Branch_ID, Location_Code, Amount, Amount_Including_VAT, Order_No, Quote_No

            // A status the form left out keeps the one the document has.
            if (posted.Has(nameof(vm.Status)) && !string.IsNullOrWhiteSpace(vm.Status))
            {
                existing.Status = vm.Status;
            }

            // A new customer brings their own terms wholesale; otherwise only the gaps are
            // filled, so a value someone typed over is never pulled back. This also resets
            // the payer to the customer when the customer moved, and fills the payer in when
            // the post cleared it - the payer is the customer until somebody says otherwise.
            await _defaults.ApplyToSalesHeaderAsync(existing, overwrite: customerChanged);

            // Whoever the payer ended up being - their own, or the customer the defaults
            // just put back - has the last word on who the invoice is made out to and how
            // to reach them. Their name, address and contact replace what was there
            // outright, empty ones included: an invoice addressed to one company carrying
            // another's e-mail is worse than an invoice carrying none.
            if (payerChanged || customerChanged)
            {
                var payer = string.IsNullOrWhiteSpace(existing.Bill_to_Customer_No)
                    ? null
                    : await _defaults.ForCustomerAsync(existing.Bill_to_Customer_No);

                existing.Bill_to_Customer_Name = payer?.Sell_to_Customer_Name;
                existing.Bill_to_Address_ID = payer?.Sell_to_Address_ID;
                existing.Phone_No = payer?.Phone_No;
                existing.E_Mail = payer?.E_Mail;

                // The receivable is the payer's, so the group that says which account it
                // lands on is theirs too. Left empty when they have none, so posting says
                // so instead of quietly booking the debt against the buyer's account.
                existing.Customer_Posting_Group = payer?.Customer_Posting_Group;

                // The price band is the payer's, not the sell-to customer's: a customer
                // change moves the payer (above), which moves the band; a payer change on
                // its own moves it the same way, the customer never having to move at all.
                existing.Item_Sales_Price_Group = payer?.Item_Sales_Price_Group;
            }

            // Either change can have just moved the price band, and CustomerChangeVerdictAsync
            // used to only warn about that and leave the old prices standing on every Item
            // line. Re-quote them now that the band is settled.
            if (customerChanged || payerChanged)
            {
                await RecalculateLinePricesAsync(existing);
            }

            return customerChanged || payerChanged;
        }

        /// <summary>
        /// Re-quotes every Item line from the price list after the customer just changed -
        /// what the warning in <see cref="CustomerChangeVerdictAsync"/> used to be the whole
        /// answer to. Only Unit_Price (and what is added up from it) moves: a
        /// Line_Discount_Percent someone typed in by hand is theirs and is left alone, the
        /// same way AddLine never overwrites a price someone typed.
        /// </summary>
        private async Task RecalculateLinePricesAsync(SalesInvoiceHeader header)
        {
            var lines = await _context.SalesInvoiceLines
                .Where(l => l.Document_Type == header.Document_Type
                            && l.Document_No == header.Document_No
                            && l.Type == DocumentLineTypes.Item)
                .ToListAsync();

            if (lines.Count == 0)
            {
                return;
            }

            var salesPriceGroup = await SalesPriceGroupAsync(header);

            foreach (var line in lines)
            {
                var priced = await _defaults.ForLineAsync(
                    line.Type, line.No_, header.General_Group_Code, line.Location_Code,
                    new LinePriceContext
                    {
                        Target = "Unit Price",
                        Sales_Price_Group = salesPriceGroup,
                        Purch_Order_Type = header.Purch_Order_Type,
                        Document_Date = header.Document_Date
                    });

                if (priced.Price == null)
                {
                    continue;
                }

                line.Unit_Price = priced.Price;
                line.Line_Amount = LineAmountOf(line.Quantity, line.Unit_Price, line.Line_Discount_Percent);

                var vatPercent = line.VAT_Percent ?? 0m;
                line.Amount_Including_VAT = line.Line_Amount.HasValue
                    ? line.Line_Amount * (1 + vatPercent / 100m)
                    : null;
            }

            await _context.SaveChangesAsync();
            await RecalculateHeaderTotalsAsync(header.Document_Type, header.Document_No);
        }

        /// <summary>
        /// The price band the document is priced in. Stored on the header (see
        /// Item_Sales_Price_Group's own comment for why) rather than read from the customer
        /// fresh each time - ApplyHeaderEditsAsync is what keeps it in step with the payer.
        /// </summary>
        private static Task<string?> SalesPriceGroupAsync(SalesInvoiceHeader header)
        {
            return Task.FromResult(header.Item_Sales_Price_Group);
        }

        /// <summary>
        /// What a change of customer on this document costs. Lines alone are not a reason to
        /// refuse: ApplyHeaderEditsAsync re-quotes every Item line from the new customer's
        /// price group right after this verdict is returned, so the only thing left to warn
        /// about is what re-pricing cannot reach - a counter sale typed under the wrong
        /// customer is an ordinary mistake and a whole new document is a heavy way to fix it.
        ///
        /// What cannot be moved is a line that has already been posted. A shipment or an
        /// invoice was made out to the customer on the header, and the stock and the ledger
        /// entries carry that name; swapping it afterwards would leave the document claiming
        /// one customer and the posted documents another.
        /// </summary>
        private readonly record struct CustomerChangeVerdict(string? Refusal, string? Warning)
        {
            public static readonly CustomerChangeVerdict Allowed = new(null, null);

            public static CustomerChangeVerdict No(string reason) => new(reason, null);

            public static CustomerChangeVerdict Yes(string caveat) => new(null, caveat);
        }

        private async Task<CustomerChangeVerdict> CustomerChangeVerdictAsync(
            SalesInvoiceHeader existing, SalesInvoiceHeaderCardViewModel vm)
        {
            // A post that says nothing about the customer is not changing the customer - the
            // field simply did not travel with it, and the stored one stays.
            if (!PostedHeaderFields().Has(nameof(vm.Customer_No)))
            {
                return CustomerChangeVerdict.Allowed;
            }

            if (string.Equals(existing.Customer_No, vm.Customer_No, StringComparison.OrdinalIgnoreCase))
            {
                return CustomerChangeVerdict.Allowed;
            }

            if (!string.IsNullOrWhiteSpace(vm.Customer_No)
                && await _defaults.ForCustomerAsync(vm.Customer_No) == null)
            {
                return CustomerChangeVerdict.No($"Zákazník '{vm.Customer_No}' neexistuje nebo je blokovaný.");
            }

            var lines = await _context.SalesInvoiceLines
                .Where(l => l.Document_Type == existing.Document_Type && l.Document_No == existing.Document_No)
                .Select(l => new
                {
                    l.Line_No,
                    l.Type,
                    Shipped = l.Quantity_Shipped ?? 0m,
                    Invoiced = l.Quantity_Invoiced ?? 0m
                })
                .OrderBy(l => l.Line_No)
                .ToListAsync();

            if (lines.Count == 0)
            {
                return CustomerChangeVerdict.Allowed;
            }

            var posted = lines.Where(l => l.Shipped != 0m || l.Invoiced != 0m).ToList();

            if (posted.Count > 0)
            {
                var first = posted[0];
                var what = first.Shipped != 0m && first.Invoiced != 0m
                    ? $"vydáno {DocumentMoney.Quantity(first.Shipped)}, fakturováno {DocumentMoney.Quantity(first.Invoiced)}"
                    : first.Shipped != 0m
                        ? $"vydáno {DocumentMoney.Quantity(first.Shipped)}"
                        : $"fakturováno {DocumentMoney.Quantity(first.Invoiced)}";

                var more = posted.Count > 1 ? $" a dalších {posted.Count - 1}" : "";

                return CustomerChangeVerdict.No(
                    $"Zákazníka nelze změnit: řádek {first.Line_No} ({what}){more} už je zaúčtovaný. "
                    + "Výdejky a faktury jsou vystavené na původního zákazníka. "
                    + "Dokud se z dokladu nic nevydá ani nevyfakturuje, změnit ho jde.");
            }

            // Only an Item line has a price list behind it - re-pricing never touches a
            // Vehicle, an Account or a Labor line, so that is the one thing still worth
            // telling the user about after the swap.
            var itemLines = lines.Count(l => l.Type == DocumentLineTypes.Item);
            var otherLines = lines.Count - itemLines;

            if (itemLines == 0)
            {
                return CustomerChangeVerdict.Allowed;
            }

            var many = itemLines == 1
                ? "řádku byla přepočítána cena"
                : itemLines < 5 ? "řádcích byly přepočítány ceny" : "řádcích bylo přepočítáno cen";

            var otherNote = otherLines > 0
                ? $" ({otherLines} {(otherLines == 1 ? "ostatní řádek" : "ostatních řádků")} se netýká - nemá cenový ceník.)"
                : "";

            return CustomerChangeVerdict.Yes(
                $"Zákazník byl změněn, na {itemLines} {many} podle nové cenové skupiny - "
                + $"zkontrolujte je.{otherNote}");
        }

        /// <summary>
        /// The card has no Save button: each change to the header is sent here and answered
        /// with JSON (see wwwroot/js/document-autosave.js). Validation is the same as the full
        /// post, so a value the card refuses when posted is refused here too - the difference
        /// is only that the answer names the fields instead of re-rendering the page.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasDocumentPermission("Sales", "Edit")]
        public async Task<IActionResult> SaveHeader(SalesInvoiceHeaderCardViewModel vm)
        {
            var existing = await _context.SalesInvoiceHeaders
                .FirstOrDefaultAsync(h => h.Document_Type == vm.OriginalDocumentType && h.Document_No == vm.OriginalNo);

            if (existing == null)
            {
                return HeaderMissing();
            }

            if (existing.Status == "Converted")
            {
                return HeaderLocked("Doklad byl zkonvertován a nelze ho dále upravovat.");
            }

            await ValidateLookupFieldsAsync(vm);

            if (!ModelState.IsValid)
            {
                return HeaderInvalid();
            }

            var verdict = await CustomerChangeVerdictAsync(existing, vm);

            if (verdict.Refusal != null)
            {
                return HeaderRefused(verdict.Refusal, nameof(vm.Customer_No));
            }

            var needsReload = await ApplyHeaderEditsAsync(existing, vm);

            await _context.SaveChangesAsync();

            // A reload throws away the JSON response before document-autosave.js ever reads
            // the warning out of it, so it travels the same way a plain POST to Card carries
            // it: through TempData, to whatever the reload's own Card GET renders.
            if (needsReload && verdict.Warning != null)
            {
                TempData["HeaderWarning"] = verdict.Warning;
            }

            // What the server owns goes back to the card: the totals computed from the lines,
            // the lookup codes as they were normalized (a code typed in the wrong case or
            // picked by description snaps back to the stored one), and anything the customer
            // filled in - so a card whose JavaScript did not fire still catches up on save.
            //
            // A customer or payer change is not one of these patches: it re-prices Item lines
            // that live in a form of their own, which this field list cannot reach, and (on
            // the shared card) names a payer the page has no input for at all. The browser is
            // told to reload instead of being handed fields it cannot apply.
            return HeaderSaved(new Dictionary<string, string?>
            {
                ["Amount"] = existing.Amount?.ToString(),
                ["Amount_Including_VAT"] = existing.Amount_Including_VAT?.ToString(),
                ["Customer_No"] = existing.Customer_No,
                ["Sell_to_Customer_Name"] = existing.Sell_to_Customer_Name,
                ["General_Group_Code"] = existing.General_Group_Code,
                ["VAT_Group_Code"] = existing.VAT_Group_Code,
                ["Customer_Posting_Group"] = existing.Customer_Posting_Group,
                ["Salesperson_Code"] = existing.Salesperson_Code,
                ["Currency_Code"] = existing.Currency_Code,
                ["Payment_Terms_Code"] = existing.Payment_Terms_Code,
                ["Payment_Method_Code"] = existing.Payment_Method_Code,
                ["Due_Date"] = existing.Due_Date?.ToString("yyyy-MM-dd"),
                ["Location_Code"] = existing.Location_Code,
                ["Status"] = existing.Status,
                ["Bill_to_Customer_No"] = existing.Bill_to_Customer_No,
                ["Bill_to_Customer_Name"] = existing.Bill_to_Customer_Name,
                ["Phone_No"] = existing.Phone_No,
                ["E_Mail"] = existing.E_Mail
            }, verdict.Warning, reload: needsReload);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasDocumentPermission("Sales", "Post")]
        public async Task<IActionResult> Post(string documentType, string no)
        {
            var result = await _postingService.PostAsync(documentType, no);

            if (!result.Success)
            {
                TempData["PostError"] = result.ErrorMessage;
                return RedirectToAction("Card", new { documentType, no });
            }

            TempData["PostSuccess"] = $"Doklad {no} byl zaúčtován.";
            return RedirectToAction("Index", new { documentType });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasDocumentPermission("Sales", "Edit")]
        public async Task<IActionResult> ConvertToOrder(string documentType, string no)
        {
            var quote = await _context.SalesInvoiceHeaders
                .FirstOrDefaultAsync(h => h.Document_Type == documentType && h.Document_No == no);

            if (quote == null)
            {
                return NotFound();
            }

            if (quote.Document_Type != "Quote")
            {
                TempData["PostError"] = "Na Order lze konvertovat jen doklad typu Quote.";
                return RedirectToAction("Card", new { documentType, no });
            }

            if (quote.Status == "Converted")
            {
                TempData["PostError"] = $"Quote {no} byl již zkonvertován na Order.";
                return RedirectToAction("Card", new { documentType, no });
            }

            var lines = await _context.SalesInvoiceLines
                .Where(l => l.Document_Type == documentType && l.Document_No == no)
                .OrderBy(l => l.Line_No)
                .ToListAsync();

            if (lines.Count == 0)
            {
                TempData["PostError"] = "Quote nemá žádné řádky.";
                return RedirectToAction("Card", new { documentType, no });
            }

            var (orderNo, orderError) = await _numberSeriesService.GetNextNoAsync(
                NoSeriesRegisters.SalesOrder, quote.Branch_ID, quote.Location_Code);

            if (string.IsNullOrEmpty(orderNo))
            {
                TempData["PostError"] = "Nepodařilo se přidělit číslo dokladu (No. Series pro Sales Order není nastavena).";
                return RedirectToAction("Card", new { documentType, no });
            }

            await using var transaction = await _context.Database.BeginTransactionAsync();

            try
            {
                _context.SalesInvoiceHeaders.Add(new SalesInvoiceHeader
                {
                    Document_Type = "Order",
                    Document_No = orderNo,
                    Quote_No = quote.Document_No,
                    Posting_Date = quote.Posting_Date,
                    Document_Date = quote.Document_Date,
                    Due_Date = quote.Due_Date,
                    Promised_Delivery_Date = quote.Promised_Delivery_Date,
                    Customer_No = quote.Customer_No,
                    Sell_to_Customer_Name = quote.Sell_to_Customer_Name,
                    // Who the invoice is made out to and how to reach them travels with it:
                    // that is the whole point of naming a payer on the order.
                    Bill_to_Customer_No = quote.Bill_to_Customer_No,
                    Bill_to_Customer_Name = quote.Bill_to_Customer_Name,
                    Bill_to_Address_ID = quote.Bill_to_Address_ID,
                    Phone_No = quote.Phone_No,
                    E_Mail = quote.E_Mail,
                    General_Group_Code = quote.General_Group_Code,
                    VAT_Group_Code = quote.VAT_Group_Code,
                    Currency_Code = quote.Currency_Code,
                    Payment_Terms_Code = quote.Payment_Terms_Code,
                    Payment_Method_Code = quote.Payment_Method_Code,
                    Location_Code = quote.Location_Code,
                    Item_Sales_Price_Group = quote.Item_Sales_Price_Group,
                    Status = "Draft",
                    Amount = quote.Amount,
                    Amount_Including_VAT = quote.Amount_Including_VAT
                });

                foreach (var line in lines)
                {
                    _context.SalesInvoiceLines.Add(new SalesInvoiceLine
                    {
                        Document_Type = "Order",
                        Document_No = orderNo,
                        Line_No = line.Line_No,
                        Type = line.Type,
                        No_ = line.No_,
                        Location_Code = line.Location_Code,
                        Description = line.Description,
                        Unit_of_Measure = line.Unit_of_Measure,
                        Quantity = line.Quantity,
                        Unit_Price = line.Unit_Price,
                        Product_Group_Code = line.Product_Group_Code,
                        Line_Amount = line.Line_Amount,
                        VAT_Percent = line.VAT_Percent,
                        Amount_Including_VAT = line.Amount_Including_VAT
                    });
                }

                quote.Status = "Converted";

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                TempData["PostError"] = $"Konverze na Order selhala, transakce byla vrácena zpět: {ex.Message}";
                return RedirectToAction("Card", new { documentType, no });
            }

            TempData["PostSuccess"] = $"Quote {no} byl zkonvertován na Order {orderNo}.";
            return RedirectToAction("Card", new { documentType = "Order", no = orderNo });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasDocumentPermission("Sales", "Edit")]
        public async Task<IActionResult> AddLine(
            string documentType, string no, string? type, string? itemNo, string? description,
            string? locationCode, string? productGroupCode, decimal? quantity, decimal? unitPrice,
            decimal? discountPercent = null, string? unitOfMeasure = null)
        {
            var header = await _context.SalesInvoiceHeaders
                .FirstOrDefaultAsync(h => h.Document_Type == documentType && h.Document_No == no);

            if (header == null)
            {
                return NotFound();
            }

            if (header.Status == "Converted")
            {
                TempData["PostError"] = "Order byl již zkonvertován na Invoice a nelze dále upravovat.";
                return await LineOutcomeAsync(documentType, no);
            }

            // The card shows the default picked already, but the server is what decides it:
            // a line posted without a type - straight to this action, no JavaScript - starts
            // as the same type as one added from the card.
            if (string.IsNullOrWhiteSpace(type))
            {
                type = await DefaultLineTypeAsync(documentType, no);
            }

            // Likewise the quantity: a goods line starts at one of the thing. Only an empty
            // box is filled in, so a quantity the user typed - 0 included - is theirs.
            quantity ??= DocumentLineTypes.DefaultQuantityFor(type);

            // No. is typed into a type-ahead field, so what arrives here is whatever the user
            // wrote - it has to be checked against the lookup table and normalised to the
            // code as that table spells it.
            var lineNo = await ResolveLineNoAsync(type, itemNo);

            // A number the catalogue holds under several makes, a blocked catalogue row, a
            // user who may not create items: each has its own sentence, so none of them is
            // reported as "not in the lookup".
            if (lineNo.Error != null)
            {
                TempData["PostError"] = lineNo.Error;
                return await LineOutcomeAsync(documentType, no);
            }

            if (!lineNo.IsKnown)
            {
                TempData["PostError"] = $"'{itemNo}' není v číselníku {type} - vyberte hodnotu z nabídky.";
                return await LineOutcomeAsync(documentType, no);
            }

            var resolvedNo = lineNo.Code;

            if (lineNo.Notice != null)
            {
                TempData["LineNotice"] = lineNo.Notice;
            }

            if (lineNo.Warnings.Count > 0)
            {
                TempData["LineWarning"] = string.Join(" ", lineNo.Warnings);
            }

            var (isKnownLocation, resolvedLocationCode) = await this.ResolveAsync("Location", locationCode);

            if (!isKnownLocation)
            {
                TempData["PostError"] = $"'{locationCode}' není v číselníku Location - vyberte hodnotu z nabídky.";
                return await LineOutcomeAsync(documentType, no);
            }

            locationCode = resolvedLocationCode;

            // A line defaults to the header's location and may only be moved to another
            // location the user is allowed to work at.
            if (string.IsNullOrWhiteSpace(locationCode))
            {
                locationCode = header.Location_Code;
            }
            else if (!_currentUser.IsLocationAllowed(locationCode))
            {
                TempData["PostError"] = $"Lokace {locationCode} není mezi vašimi lokacemi.";
                return await LineOutcomeAsync(documentType, no);
            }

            var (isKnownProductGroup, resolvedPostedProductGroupCode) = await this.ResolveAsync("ProductGroup", productGroupCode);

            if (!isKnownProductGroup)
            {
                TempData["PostError"] = $"'{productGroupCode}' není v číselníku Product Group - vyberte hodnotu z nabídky.";
                return await LineOutcomeAsync(documentType, no);
            }

            productGroupCode = resolvedPostedProductGroupCode;

            var lastLineNo = await _context.SalesInvoiceLines
                .Where(l => l.Document_Type == documentType && l.Document_No == no)
                .Select(l => (int?)l.Line_No)
                .MaxAsync() ?? 0;

            // The same values the card filled in when the item was picked. Running them
            // again here is what makes a line added without JavaScript come out the same.
            var defaults = await _defaults.ForLineAsync(
                type, resolvedNo, header.General_Group_Code,
                string.IsNullOrWhiteSpace(locationCode) ? header.Location_Code : locationCode,
                new LinePriceContext
                {
                    Target = "Unit Price",
                    Sales_Price_Group = await SalesPriceGroupAsync(header),
                    Purch_Order_Type = header.Purch_Order_Type,
                    Document_Date = header.Document_Date
                });

            // A blocked part may not be sold or bought, and the refusal belongs here too:
            // the lookup hides it, but a direct post does not go through the lookup.
            if (defaults.Rejected)
            {
                TempData["PostError"] = defaults.Warning;

                return await LineOutcomeAsync(documentType, no);
            }

            if (defaults.Warning != null)
            {
                TempData["LineWarning"] = defaults.Warning;
            }

            // A price typed into the form is the user's; only an empty one is filled in.
            unitPrice ??= defaults.Price;

            var vatPercent = defaults.VAT_Percent ?? 0m;
            var lineAmount = LineAmountOf(quantity, unitPrice, discountPercent);

            _context.SalesInvoiceLines.Add(new SalesInvoiceLine
            {
                Document_Type = documentType,
                Document_No = no,
                Line_No = lastLineNo + 10000,
                Type = type,
                No_ = resolvedNo,
                Location_Code = string.IsNullOrWhiteSpace(locationCode) ? defaults.Location_Code : locationCode,
                Description = string.IsNullOrWhiteSpace(description) ? defaults.Description : description,
                Description_2 = defaults.Description_2,
                Product_Group_Code = string.IsNullOrWhiteSpace(productGroupCode) ? defaults.Product_Group_Code : productGroupCode,
                VAT_Prod_Posting_Group = defaults.VAT_Prod_Posting_Group,
                Unit_of_Measure = string.IsNullOrWhiteSpace(unitOfMeasure)
                    ? defaults.Unit_of_Measure
                    : unitOfMeasure,
                Quantity = quantity,
                Unit_Price = unitPrice,
                Line_Discount_Percent = discountPercent,
                Line_Amount = lineAmount,
                VAT_Percent = defaults.VAT_Percent,
                Amount_Including_VAT = lineAmount.HasValue ? lineAmount * (1 + vatPercent / 100m) : null
            });

            await _context.SaveChangesAsync();
            await RecalculateHeaderTotalsAsync(documentType, no);

            return await LineOutcomeAsync(documentType, no);
        }

        /// <summary>
        /// One row, changed in place. The card posts the whole row - every cell points at
        /// the row's own form - so a value the server fixed on the way is not left behind by
        /// a later edit to the cell beside it.
        ///
        /// Type and No. are not here: they are what the rest of the row was derived from,
        /// and changing them would mean re-deriving every default and re-checking the
        /// promises standing on the line. A row is retyped by deleting it and adding another.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasDocumentPermission("Sales", "Edit")]
        public async Task<IActionResult> UpdateLine(
            string documentType, string no, int lineNo,
            string? description, string? unitOfMeasure, decimal? quantity, decimal? unitPrice,
            decimal? discountPercent, string? locationCode, string? productGroupCode)
        {
            var header = await _context.SalesInvoiceHeaders
                .FirstOrDefaultAsync(h => h.Document_Type == documentType && h.Document_No == no);

            if (header == null)
            {
                return NotFound();
            }

            if (header.Status == "Converted")
            {
                TempData["PostError"] = "Doklad byl zkonvertován a nelze ho dále upravovat.";

                return await LineOutcomeAsync(documentType, no);
            }

            var line = await _context.SalesInvoiceLines
                .FirstOrDefaultAsync(l => l.Document_Type == documentType
                                          && l.Document_No == no
                                          && l.Line_No == lineNo);

            if (line == null)
            {
                TempData["PostError"] = $"Řádek {lineNo} už neexistuje.";

                return await LineOutcomeAsync(documentType, no);
            }

            // What has gone out or been billed is history, and the card draws those cells as
            // text - but a direct post does not go through the card.
            if ((line.Quantity_Shipped ?? 0m) > 0m || (line.Quantity_Invoiced ?? 0m) > 0m)
            {
                TempData["PostError"] =
                    $"Řádek {lineNo} už byl vydán nebo vyfakturován a nelze ho měnit.";

                return await LineOutcomeAsync(documentType, no);
            }

            // Cutting a line below what somebody is counting on is the reservation service's
            // decision, not this action's - the same question deleting a line asks.
            if (quantity != line.Quantity)
            {
                var refusal = await _reservations.CheckLineChangeAsync(
                    ReservationSourceType.SalesLine, no, lineNo, quantity);

                if (refusal != null)
                {
                    // The service says what is wrong; the card says where to put it right,
                    // the same way a refused line deletion does.
                    TempData["PostError"] = $"Řádek {lineNo}: {refusal} Rezervace zrušíte "
                        + "nad řádky přes Rezervovat -> Zrušit rezervaci, nebo v okně "
                        + "Rezervace řádku (odkaz u rezervovaného množství).";
                    TempData["ReservationRefusalLine"] = lineNo;

                    return await LineOutcomeAsync(documentType, no);
                }
            }

            // Both are type-ahead fields over a lookup table, so what arrives is whatever was
            // typed: it has to be checked and spelled the way the table spells it.
            var (isKnownLocation, resolvedLocation) = await this.ResolveAsync("Location", locationCode);

            if (!isKnownLocation)
            {
                TempData["PostError"] = $"'{locationCode}' není v číselníku Location - vyberte hodnotu z nabídky.";

                return await LineOutcomeAsync(documentType, no);
            }

            if (!string.IsNullOrWhiteSpace(resolvedLocation)
                && !_currentUser.IsLocationAllowed(resolvedLocation))
            {
                TempData["PostError"] = $"Lokace {resolvedLocation} není mezi vašimi lokacemi.";

                return await LineOutcomeAsync(documentType, no);
            }

            var (isKnownGroup, resolvedGroup) = await this.ResolveAsync("ProductGroup", productGroupCode);

            if (!isKnownGroup)
            {
                TempData["PostError"] = $"'{productGroupCode}' není v číselníku Product Group - vyberte hodnotu z nabídky.";

                return await LineOutcomeAsync(documentType, no);
            }

            if (discountPercent is < 0m or > 100m)
            {
                TempData["PostError"] = "Sleva musí být mezi 0 a 100 %.";

                return await LineOutcomeAsync(documentType, no);
            }

            line.Description = string.IsNullOrWhiteSpace(description) ? null : description;
            line.Unit_of_Measure = string.IsNullOrWhiteSpace(unitOfMeasure) ? null : unitOfMeasure;
            line.Quantity = quantity;
            line.Unit_Price = unitPrice;
            line.Line_Discount_Percent = discountPercent;
            line.Product_Group_Code = string.IsNullOrWhiteSpace(resolvedGroup) ? null : resolvedGroup;

            // An empty location falls back to the document's own, the same rule a new line
            // follows - a stock line with no location cannot be reserved or shipped.
            line.Location_Code = string.IsNullOrWhiteSpace(resolvedLocation)
                ? header.Location_Code
                : resolvedLocation;

            var vatPercent = line.VAT_Percent ?? 0m;

            line.Line_Amount = LineAmountOf(quantity, unitPrice, discountPercent);
            line.Amount_Including_VAT = line.Line_Amount.HasValue
                ? line.Line_Amount * (1 + vatPercent / 100m)
                : null;

            await _context.SaveChangesAsync();
            await RecalculateHeaderTotalsAsync(documentType, no);

            if (!this.IsFetchRequest())
            {
                return RedirectToAction("Card", new { documentType, no });
            }

            // Only what changed goes back: the row's amount, the document's totals, the
            // cover, and the values the server spelled differently. Re-rendering the table
            // would move the cursor out from under whoever is still typing in it.
            await _context.Entry(header).ReloadAsync();

            var row = (await LineRowsAsync(documentType, no))
                .FirstOrDefault(r => r.Line_No == lineNo);

            string? coverHtml = null;

            if (row != null && documentType == "Order")
            {
                await ApplyCoverageAsync(header, new List<SalesInvoiceLineRowViewModel> { row });

                coverHtml = await this.RenderPartialToStringAsync(
                    "Documents/_DocumentLineCover",
                    new DocumentLineCoverViewModel(row, "SalesInvoiceHeaders", no));
            }

            return Json(new
            {
                ok = true,
                lineNo,
                lineAmount = DocumentMoney.Amount(line.Line_Amount),
                amount = DocumentMoney.WithCurrency(header.Amount, header.Currency_Code),
                amountInclVat = DocumentMoney.WithCurrency(header.Amount_Including_VAT, header.Currency_Code),
                coverHtml,
                warning = TakeMessage("LineWarning"),
                fields = new Dictionary<string, string?>
                {
                    ["description"] = line.Description,
                    ["unitOfMeasure"] = line.Unit_of_Measure,
                    ["locationCode"] = line.Location_Code,
                    ["productGroupCode"] = line.Product_Group_Code
                }
            });
        }

        // ------------------------------------------------------------------
        // What a line action answers with
        // ------------------------------------------------------------------

        /// <summary>
        /// Quantity times price, less the discount. The one place the figure is worked out,
        /// so adding a row and changing one cannot come to different answers. An empty
        /// discount is no discount, which is what every line written before it existed has.
        /// </summary>
        private static decimal? LineAmountOf(decimal? quantity, decimal? unitPrice, decimal? discountPercent)
        {
            if (!quantity.HasValue || !unitPrice.HasValue)
            {
                return null;
            }

            var gross = quantity.Value * unitPrice.Value;

            return discountPercent is > 0m
                ? gross * (1m - discountPercent.Value / 100m)
                : gross;
        }

        /// <summary>Reads a one-off message and takes it off the next page's hands.</summary>
        private string? TakeMessage(string key)
        {
            var value = TempData[key] as string;

            TempData.Remove(key);

            return value;
        }

        /// <summary>
        /// How a line action answers. Without fetch it is the redirect it has always been, so
        /// a form posted with no JavaScript behaves exactly as before. With fetch it is the
        /// table re-rendered and the totals the header shows, so the page is not reloaded and
        /// the sticky header stays where it is.
        /// </summary>
        private async Task<IActionResult> LineOutcomeAsync(string documentType, string no)
        {
            if (!this.IsFetchRequest())
            {
                return RedirectToAction("Card", new { documentType, no });
            }

            var error = TakeMessage("PostError");
            var warning = TakeMessage("LineWarning");
            var notice = TakeMessage("LineNotice");

            // A refusal leaves the table exactly as the user left it. Re-rendering would
            // throw away whatever is half-typed in the insert row, which is the one thing
            // they would then have to type again.
            if (error != null)
            {
                return Json(new { ok = false, error, warning, notice });
            }

            var panel = await LinesPanelAsync(documentType, no);

            if (panel == null)
            {
                return Json(new { ok = false, error = "Doklad už neexistuje." });
            }

            return Json(new
            {
                ok = true,
                html = await this.RenderPartialToStringAsync("Documents/_DocumentLines", panel),
                actionsHtml = await ActionBarHtmlAsync(documentType, no),
                amount = DocumentMoney.WithCurrency(panel.Amount, panel.CurrencyCode),
                amountInclVat = DocumentMoney.WithCurrency(panel.AmountIncludingVAT, panel.CurrencyCode),
                warning,
                notice
            });
        }

        /// <summary>
        /// The action bar as it stands now, for a fetch that may have changed what the
        /// document allows. Cancelling the last reservation is the case that matters:
        /// Smazat becomes possible, and the button would otherwise stay dead until the
        /// next page load.
        /// </summary>
        private async Task<string?> ActionBarHtmlAsync(string documentType, string no)
        {
            var header = await _context.SalesInvoiceHeaders
                .FirstOrDefaultAsync(h => h.Document_Type == documentType && h.Document_No == no);

            if (header == null)
            {
                return null;
            }

            var refusal = (await _deletionGuard.CheckDocumentAsync(
                DeletionModules.Sales, documentType, no)).Message;

            var actions = BuildOrderActions(header, header.Status != "Converted", refusal);

            return await this.RenderPartialToStringAsync("Documents/_DocumentActionList", actions);
        }

        /// <summary>
        /// The lines panel on its own, for the fragment a fetch gets back. Built out of the
        /// same pieces the card builds it from, so the table that comes back is the table the
        /// card would have rendered.
        /// </summary>
        private async Task<DocumentLinesViewModel?> LinesPanelAsync(string documentType, string no)
        {
            var header = await _context.SalesInvoiceHeaders
                .AsNoTracking()
                .FirstOrDefaultAsync(h => h.Document_Type == documentType && h.Document_No == no);

            if (header == null)
            {
                return null;
            }

            var vm = new SalesInvoiceHeaderCardViewModel
            {
                Document_Type = documentType,
                Document_No = no,
                Lines = await LineRowsAsync(documentType, no)
            };

            FillLineTypeChoices(vm, vm.Lines.Select(l => l.Type));

            vm.ReservationsApply = documentType == "Order" && header.Status != "Converted";

            if (vm.ReservationsApply)
            {
                vm.CanReserve = _currentUser.HasPermission(Permissions.SalesOrderReserve);
                vm.CanCancelReservation =
                    _currentUser.HasPermission(Permissions.SalesOrderCancelReservation);

                await ApplyCoverageAsync(header, vm.Lines);
            }

            ViewBag.SalesPriceGroup = await SalesPriceGroupAsync(header);

            return BuildLinesPanel(vm, header, header.Status != "Converted");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasDocumentPermission("Sales", "Delete")]
        public async Task<IActionResult> DeleteLine(string documentType, string no, int lineNo)
        {
            // Every rule about what may go - a converted document, a line that has already
            // shipped or been invoiced, a line somebody is counting on - is the guard's, and
            // it checks them again inside the transaction that deletes.
            var outcome = await _deletionGuard.DeleteLineAsync(
                DeletionModules.Sales, documentType, no, lineNo);

            if (!outcome.Success)
            {
                TempData["PostError"] = outcome.Message;

                // The refusal states the fact; on its own it leaves the user stuck, because
                // nothing on the card says where a reservation is cancelled. The line number
                // travels with it so the card can offer the window itself.
                if (outcome.ReservationLineNo is int reservedLine)
                {
                    TempData["ReservationRefusalLine"] = reservedLine;
                }

                // The document itself is gone - somebody deleted the whole thing while this
                // line was being looked at. The card would answer 404; the list can speak.
                if (outcome.TargetMissing)
                {
                    return RedirectToAction("Index", new { documentType });
                }

                return await LineOutcomeAsync(documentType, no);
            }

            await RecalculateHeaderTotalsAsync(documentType, no);

            return await LineOutcomeAsync(documentType, no);
        }

        /// <summary>
        /// Throws the whole document away, lines and all. Only a draft nothing has happened to
        /// yet: the guard refuses one that has shipped, been received, been invoiced or has a
        /// promise standing on it.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasDocumentPermission("Sales", "Delete")]
        public async Task<IActionResult> Delete(string documentType, string no)
        {
            var outcome = await _deletionGuard.DeleteDocumentAsync(
                DeletionModules.Sales, documentType, no);

            if (!outcome.Success)
            {
                TempData["PostError"] = outcome.Message;

                // Somebody deleted it first. Sending the user back to the card would answer
                // 404 and the message would be lost with it, so the list says what happened.
                if (outcome.TargetMissing)
                {
                    return RedirectToAction("Index", new { documentType });
                }

                return RedirectToAction("Card", new { documentType, no });
            }

            TempData["PostSuccess"] = outcome.Message;

            return RedirectToAction("Index", new { documentType });
        }

        // Each of these header fields is a type-ahead over a lookup table, so the posted
        // value is checked and normalised to the code as that table spells it; an unknown one
        // lands in ModelState and the card comes back with the error next to the field.
        private async Task ValidateLookupFieldsAsync(SalesInvoiceHeaderCardViewModel vm)
        {
            vm.Customer_No = await this.ResolveOrInvalidAsync(vm.Customer_No, nameof(vm.Customer_No), "Customer");

            vm.Bill_to_Customer_No = await this.ResolveOrInvalidAsync(
                vm.Bill_to_Customer_No, nameof(vm.Bill_to_Customer_No), "Customer");

            vm.Payment_Terms_Code = await this.ResolveOrInvalidAsync(vm.Payment_Terms_Code, nameof(vm.Payment_Terms_Code), "PaymentTerm");

            vm.Payment_Method_Code = await this.ResolveOrInvalidAsync(vm.Payment_Method_Code, nameof(vm.Payment_Method_Code), "PaymentMethod");

            vm.Location_Code = await this.ResolveOrInvalidAsync(vm.Location_Code, nameof(vm.Location_Code), "Location");

            vm.General_Group_Code = await this.ResolveOrInvalidAsync(vm.General_Group_Code, nameof(vm.General_Group_Code), "GeneralGroup");

            vm.VAT_Group_Code = await this.ResolveOrInvalidAsync(vm.VAT_Group_Code, nameof(vm.VAT_Group_Code), "VatGroup");

            vm.Customer_Posting_Group = await this.ResolveOrInvalidAsync(
                vm.Customer_Posting_Group, nameof(vm.Customer_Posting_Group), "CustomerPostingGroup");

            vm.Salesperson_Code = await this.ResolveOrInvalidAsync(
                vm.Salesperson_Code, nameof(vm.Salesperson_Code), "Salesperson");

            vm.Purch_Order_Type = await this.ResolveOrInvalidAsync(
                vm.Purch_Order_Type, nameof(vm.Purch_Order_Type), "PurchOrderType");
        }

        // Looks the typed No. up in the lookup table that belongs to the line's Type and
        // gives back the code as that table spells it, so a lowercase or differently cased
        // entry still ends up stored canonically. IsKnown is false only when something was
        // typed and no such record exists; an empty No. stays empty, and a Type without a
        // lookup (Comment) keeps whatever was typed.
        /// <summary>
        /// A line's No. reads from a different table per line type, so which lookup checks
        /// it follows the type - and it is the same lookup the field suggested from, which
        /// is what keeps a blocked record out of a line even when the code is typed or
        /// posted directly. A type with no table behind it (Comment) is taken as written.
        /// </summary>
        /// <summary>
        /// Which code table a line's No. belongs to, for the types this document offers.
        /// The checking itself - and creating an item the dealer does not stock yet - is
        /// shared with every other document in <see cref="LookupFields"/>.
        /// </summary>
        private Task<LineNoResult> ResolveLineNoAsync(string? type, string? typedNo)
        {
            var entity = type switch
            {
                "Item" => "Item",
                "Vehicle" => "Vehicle",
                "Account" => "Account",
                "Labor" => "Labor",
                _ => null
            };

            return this.ResolveLineEntityAsync(entity, typedNo);
        }

        private async Task<(string? Description, string? ProductGroupCode, string? VatGroupCode, string? UnitOfMeasure)> ResolveLineMasterDataAsync(string? type, string? itemNo)
        {
            if (string.IsNullOrWhiteSpace(itemNo))
            {
                return (null, null, null, null);
            }

            var vatGroupCode = await _postingService.ResolveVatGroupCodeAsync(type, itemNo);

            switch (type)
            {
                case "Item":
                    var item = await _context.Items.FirstOrDefaultAsync(i => i.Code == itemNo);
                    return (item?.Description, item?.Product_Group, vatGroupCode, item?.Base_Unit_of_Measure);

                case "Vehicle":
                    var vehicle = await _context.Vehicles.FirstOrDefaultAsync(v => v.VIN == itemNo);
                    var model = vehicle?.Model_No == null
                        ? null
                        : await _context.VehicleModels.FirstOrDefaultAsync(m => m.Code == vehicle.Model_No);
                    return (vehicle?.Search_Description, model?.Product_Group, vatGroupCode, null);

                case "Account":
                    var account = await _context.ChartOfAccounts.FirstOrDefaultAsync(a => a.Account_No == itemNo);
                    return (account?.Description, null, vatGroupCode, null);

                case "Labor":
                    var labor = await _context.Labors.FirstOrDefaultAsync(l => l.Code == itemNo);
                    return (labor?.Description, labor?.Product_Group_Code, vatGroupCode, null);

                default:
                    return (null, null, vatGroupCode, null);
            }
        }

        private async Task<decimal> ResolveVatPercentAsync(string? taxTerritoryCode, string? vatGroupCode)
        {
            if (string.IsNullOrWhiteSpace(taxTerritoryCode) || string.IsNullOrWhiteSpace(vatGroupCode))
            {
                return 0m;
            }

            var setup = await _context.VATPostingSetups.FirstOrDefaultAsync(v =>
                v.Tax_Territory_Code == taxTerritoryCode && v.Product_VAT_Group_Code == vatGroupCode);

            return setup?.VAT_Percent ?? 0m;
        }

        private async Task RecalculateHeaderTotalsAsync(string documentType, string documentNo)
        {
            var header = await _context.SalesInvoiceHeaders
                .FirstOrDefaultAsync(h => h.Document_Type == documentType && h.Document_No == documentNo);

            if (header == null)
            {
                return;
            }

            var lines = await _context.SalesInvoiceLines
                .Where(l => l.Document_Type == documentType && l.Document_No == documentNo)
                .Select(l => new { l.Line_Amount, l.VAT_Percent, l.Amount_Including_VAT })
                .ToListAsync();

            header.Amount = lines.Sum(l => l.Line_Amount ?? 0m);

            // Lines written before migration 010 have no stored incl.-VAT amount - derive it
            // from the line's VAT % for those, so old documents keep totalling up correctly.
            header.Amount_Including_VAT = lines.Sum(l =>
                l.Amount_Including_VAT ?? (l.Line_Amount ?? 0m) * (1 + (l.VAT_Percent ?? 0m) / 100m));

            await _context.SaveChangesAsync();
        }

        /// <summary>
        /// Only the locations the user may work with: a line cannot be moved to a warehouse
        /// they have no business in. The header's own location is kept in the list even if it
        /// is not theirs, so an existing document still shows where it belongs.
        /// </summary>
        // ==================================================================
        // Sales Order -> Sales Shipment -> Sales Invoice
        //
        // "Účtovat" on an order no longer copies it into an invoice wholesale. It opens the
        // dialog below, which either sends the goods out, bills what already went out, or
        // does both in that order.
        // ==================================================================

        /// <summary>The "Účtovat" dialog of a sales order: ship, invoice, or both.</summary>
        [HttpGet]
        public async Task<IActionResult> PostOrder(string no, string? mode = null)
        {
            var header = await _context.SalesInvoiceHeaders
                .FirstOrDefaultAsync(h => h.Document_Type == "Order" && h.Document_No == no);

            if (header == null)
            {
                return NotFound();
            }

            var canShip = _currentUser.HasPermission(Permissions.SalesShipmentPost);
            var canInvoice = _currentUser.HasPermission(Permissions.SalesInvoicePost);

            // Neither half of the dialog would be usable - that is the 403 page, not an
            // empty form.
            if (!canShip && !canInvoice)
            {
                return Forbid();
            }

            if (SalesOrderStatus.IsLocked(header.Status))
            {
                TempData["PostError"] = $"Objednávka {no} je ve stavu '{header.Status}' a nelze ji dále účtovat.";
                return RedirectToAction("Card", new { documentType = "Order", no });
            }

            var vm = await BuildPostOrderViewModelAsync(header, mode, canShip, canInvoice);

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> PostOrder(string no, string mode, DateOnly postingDate,
            int[] lineNos, decimal?[] quantities)
        {
            var header = await _context.SalesInvoiceHeaders
                .FirstOrDefaultAsync(h => h.Document_Type == "Order" && h.Document_No == no);

            if (header == null)
            {
                return NotFound();
            }

            var shipping = mode is SalesPostOrderViewModel.ModeShip or SalesPostOrderViewModel.ModeShipAndInvoice;
            var invoicing = mode is SalesPostOrderViewModel.ModeInvoice or SalesPostOrderViewModel.ModeShipAndInvoice;

            if (!shipping && !invoicing)
            {
                TempData["PostError"] = "Vyberte, co se má s objednávkou udělat.";
                return RedirectToAction("PostOrder", new { no });
            }

            // The same rights the dialog hides its options by, checked again here - a hidden
            // button is a convenience, not the guard.
            if (shipping && !_currentUser.HasPermission(Permissions.SalesShipmentPost))
            {
                return Forbid();
            }

            if (invoicing && !_currentUser.HasPermission(Permissions.SalesInvoicePost))
            {
                return Forbid();
            }

            string? shipmentNo = null;

            if (shipping)
            {
                if (lineNos.Length != quantities.Length)
                {
                    TempData["PostError"] = "Formulář výdeje přišel poškozený, zkuste to znovu.";
                    return RedirectToAction("PostOrder", new { no, mode });
                }

                var requested = new Dictionary<int, decimal>();

                for (var i = 0; i < lineNos.Length; i++)
                {
                    var quantity = quantities[i] ?? 0m;

                    if (quantity != 0m)
                    {
                        requested[lineNos[i]] = quantity;
                    }
                }

                if (requested.Count == 0)
                {
                    TempData["PostError"] = "Není zadán žádný řádek k výdeji.";
                    return RedirectToAction("PostOrder", new { no, mode });
                }

                var shipResult = await _shipmentPostingService.ShipAsync(no, postingDate, requested);

                if (!shipResult.Success)
                {
                    TempData["PostError"] = shipResult.ErrorMessage;
                    return RedirectToAction("PostOrder", new { no, mode });
                }

                shipmentNo = shipResult.ShipmentNo;
            }

            if (!invoicing)
            {
                TempData["PostSuccess"] = $"Výdej {shipmentNo} byl zaúčtován, zboží je vyskladněno.";
                return RedirectToAction("Card", "SalesShipments", new { no = shipmentNo });
            }

            // The shipment above moved quantities the invoice is about to read, so the order
            // is taken fresh rather than from what was loaded before it ran.
            _context.ChangeTracker.Clear();

            var orderForInvoice = await _context.SalesInvoiceHeaders
                .FirstOrDefaultAsync(h => h.Document_Type == "Order" && h.Document_No == no);

            if (orderForInvoice == null)
            {
                return NotFound();
            }

            var (invoiceNo, invoiceError) = await CreateInvoiceFromShipmentsAsync(orderForInvoice);

            if (invoiceError != null)
            {
                // A shipment that went through stays posted - it is a physical fact. Only the
                // invoicing half failed, and the message says so.
                TempData["PostError"] = shipmentNo == null
                    ? invoiceError
                    : $"Výdej {shipmentNo} byl zaúčtován, ale fakturu se založit nepodařilo: {invoiceError}";

                return RedirectToAction("PostOrder", new { no });
            }

            TempData["PostSuccess"] = shipmentNo == null
                ? $"Faktura {invoiceNo} byla založena z výdejů objednávky {no}."
                : $"Výdej {shipmentNo} byl zaúčtován a faktura {invoiceNo} založena.";

            return RedirectToAction("Card", new { documentType = "Invoice", no = invoiceNo });
        }

        /// <summary>
        /// The "Načíst řádky výdejů" picker for an invoice: this customer's shipped-but-
        /// unbilled shipment lines.
        /// </summary>
        [HttpGet]
        [HasPermission(Permissions.SalesInvoiceEdit)]
        public async Task<IActionResult> ShipmentLines(string no)
        {
            var invoice = await _context.SalesInvoiceHeaders
                .FirstOrDefaultAsync(h => h.Document_Type == "Invoice" && h.Document_No == no);

            if (invoice == null)
            {
                return NotFound();
            }

            return View(await BuildShipmentLinesViewModelAsync(invoice));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.SalesInvoiceEdit)]
        public async Task<IActionResult> ShipmentLines(string no, int[] include, string[] shipmentNos,
            int[] shipmentLineNos, decimal?[] quantities, decimal?[] unitPrices)
        {
            var invoice = await _context.SalesInvoiceHeaders
                .FirstOrDefaultAsync(h => h.Document_Type == "Invoice" && h.Document_No == no);

            if (invoice == null)
            {
                return NotFound();
            }

            if (shipmentNos.Length != shipmentLineNos.Length
                || shipmentNos.Length != quantities.Length
                || shipmentNos.Length != unitPrices.Length)
            {
                TempData["PostError"] = "Formulář výběru výdejů přišel poškozený, zkuste to znovu.";
                return RedirectToAction("ShipmentLines", new { no });
            }

            var chosen = include.ToHashSet();
            var added = 0;

            var lastLineNo = await _context.SalesInvoiceLines
                .Where(l => l.Document_Type == "Invoice" && l.Document_No == no)
                .Select(l => (int?)l.Line_No)
                .MaxAsync() ?? 0;

            for (var i = 0; i < shipmentNos.Length; i++)
            {
                if (!chosen.Contains(i))
                {
                    continue;
                }

                var quantity = quantities[i] ?? 0m;

                if (quantity <= 0m)
                {
                    continue;
                }

                var shipmentLine = await _context.SalesShipmentLines
                    .FirstOrDefaultAsync(l => l.Shipment_No == shipmentNos[i] && l.Line_No == shipmentLineNos[i]);

                if (shipmentLine == null)
                {
                    TempData["PostError"] = $"Výdej {shipmentNos[i]} řádek {shipmentLineNos[i]} nebyl nalezen.";
                    return RedirectToAction("ShipmentLines", new { no });
                }

                var open = (shipmentLine.Quantity ?? 0m) - shipmentLine.Quantity_Invoiced;

                if (quantity > open)
                {
                    TempData["PostError"] =
                        $"Výdej {shipmentLine.Shipment_No}/{shipmentLine.Line_No}: k fakturaci zbývá {open}, " +
                        $"nelze načíst {quantity}.";
                    return RedirectToAction("ShipmentLines", new { no });
                }

                var orderLine = await FindOrderLineAsync(shipmentLine.Order_No, shipmentLine.Order_Line_No);

                var unitPrice = unitPrices[i] ?? orderLine?.Unit_Price;
                var lineAmount = unitPrice.HasValue ? quantity * unitPrice.Value : (decimal?)null;

                var (_, productGroupCode, vatGroupCode, unitOfMeasure) =
                    await ResolveLineMasterDataAsync(shipmentLine.Type, shipmentLine.No_);

                var vatPercent = orderLine?.VAT_Percent
                    ?? await ResolveVatPercentAsync(invoice.General_Group_Code, vatGroupCode);

                lastLineNo += 10000;

                _context.SalesInvoiceLines.Add(new SalesInvoiceLine
                {
                    Document_Type = "Invoice",
                    Document_No = no,
                    Line_No = lastLineNo,
                    Type = shipmentLine.Type,
                    No_ = shipmentLine.No_,
                    Location_Code = shipmentLine.Location_Code,
                    Description = shipmentLine.Description,
                    Unit_of_Measure = shipmentLine.Unit_of_Measure ?? unitOfMeasure,
                    Quantity = quantity,
                    Unit_Price = unitPrice,
                    Product_Group_Code = orderLine?.Product_Group_Code ?? productGroupCode,
                    Line_Amount = lineAmount,
                    VAT_Percent = vatPercent,
                    Amount_Including_VAT = lineAmount.HasValue ? lineAmount * (1 + vatPercent / 100m) : null,
                    Shipment_No = shipmentLine.Shipment_No,
                    Shipment_Line_No = shipmentLine.Line_No,
                    Order_No = shipmentLine.Order_No,
                    Order_Line_No = shipmentLine.Order_Line_No
                });

                added++;
            }

            if (added == 0)
            {
                TempData["PostError"] = "Nebyl vybrán žádný řádek výdeje.";
                return RedirectToAction("ShipmentLines", new { no });
            }

            await _context.SaveChangesAsync();
            await RecalculateHeaderTotalsAsync("Invoice", no);

            TempData["PostSuccess"] = $"Načteno {added} řádků z výdejů.";
            return RedirectToAction("Card", new { documentType = "Invoice", no });
        }

        /// <summary>
        /// Builds a draft invoice out of everything this order has shipped but not billed,
        /// plus the lines that never ship (Account, Labor, Vehicle) and so are invoiced
        /// straight off the order. Replaces the old "Convert to Invoice", which copied the
        /// order wholesale whether the goods had gone out or not.
        /// </summary>
        private async Task<(string? InvoiceNo, string? Error)> CreateInvoiceFromShipmentsAsync(SalesInvoiceHeader order)
        {
            var orderLines = await _context.SalesInvoiceLines
                .Where(l => l.Document_Type == "Order" && l.Document_No == order.Document_No)
                .OrderBy(l => l.Line_No)
                .ToListAsync();

            var openShipmentLines = await _context.SalesShipmentLines
                .Where(l => l.Order_No == order.Document_No && (l.Quantity ?? 0m) - l.Quantity_Invoiced > 0m)
                .OrderBy(l => l.Shipment_No)
                .ThenBy(l => l.Line_No)
                .ToListAsync();

            var directLines = orderLines
                .Where(l => !SalesShipmentPostingService.IsShippableType(l.Type) && l.Type != "Comment")
                .Where(l => (l.Quantity ?? 0m) - (l.Quantity_Invoiced ?? 0m) > 0m)
                .ToList();

            if (openShipmentLines.Count == 0 && directLines.Count == 0)
            {
                return (null, $"Objednávka {order.Document_No} nemá nic k fakturaci - " +
                              "zboží buď ještě nebylo vydáno, nebo už je vyfakturované.");
            }

            var (invoiceNo, invoiceError) = await _numberSeriesService.GetNextNoAsync(
                NoSeriesRegisters.SalesInvoice, order.Branch_ID, order.Location_Code);

            if (string.IsNullOrEmpty(invoiceNo))
            {
                return (null, invoiceError ?? "Nepodařilo se přidělit číslo faktury.");
            }

            await using var transaction = await _context.Database.BeginTransactionAsync();

            try
            {
                _context.SalesInvoiceHeaders.Add(new SalesInvoiceHeader
                {
                    Document_Type = "Invoice",
                    Document_No = invoiceNo,
                    Order_No = order.Document_No,
                    Posting_Date = order.Posting_Date,
                    Document_Date = order.Document_Date,
                    Due_Date = order.Due_Date,
                    Promised_Delivery_Date = order.Promised_Delivery_Date,
                    Customer_No = order.Customer_No,
                    Sell_to_Customer_Name = order.Sell_to_Customer_Name,
                    // Who the invoice is made out to and how to reach them travels with it:
                    // that is the whole point of naming a payer on the order.
                    Bill_to_Customer_No = order.Bill_to_Customer_No,
                    Bill_to_Customer_Name = order.Bill_to_Customer_Name,
                    Bill_to_Address_ID = order.Bill_to_Address_ID,
                    Phone_No = order.Phone_No,
                    E_Mail = order.E_Mail,
                    General_Group_Code = order.General_Group_Code,
                    VAT_Group_Code = order.VAT_Group_Code,
                    Currency_Code = order.Currency_Code,
                    Payment_Terms_Code = order.Payment_Terms_Code,
                    Payment_Method_Code = order.Payment_Method_Code,
                    Branch_ID = order.Branch_ID,
                    Location_Code = order.Location_Code,
                    Item_Sales_Price_Group = order.Item_Sales_Price_Group,
                    Status = "Draft"
                });

                var lineNo = 0;

                foreach (var shipmentLine in openShipmentLines)
                {
                    var orderLine = orderLines.FirstOrDefault(l => l.Line_No == shipmentLine.Order_Line_No);
                    var quantity = (shipmentLine.Quantity ?? 0m) - shipmentLine.Quantity_Invoiced;
                    var unitPrice = orderLine?.Unit_Price;
                    var lineAmount = unitPrice.HasValue ? quantity * unitPrice.Value : (decimal?)null;
                    var vatPercent = orderLine?.VAT_Percent ?? 0m;

                    lineNo += 10000;

                    _context.SalesInvoiceLines.Add(new SalesInvoiceLine
                    {
                        Document_Type = "Invoice",
                        Document_No = invoiceNo,
                        Line_No = lineNo,
                        Type = shipmentLine.Type,
                        No_ = shipmentLine.No_,
                        Location_Code = shipmentLine.Location_Code,
                        Description = shipmentLine.Description,
                        Unit_of_Measure = shipmentLine.Unit_of_Measure,
                        Quantity = quantity,
                        Unit_Price = unitPrice,
                        Product_Group_Code = orderLine?.Product_Group_Code,
                        Line_Amount = lineAmount,
                        VAT_Percent = vatPercent,
                        Amount_Including_VAT = lineAmount.HasValue ? lineAmount * (1 + vatPercent / 100m) : null,
                        Shipment_No = shipmentLine.Shipment_No,
                        Shipment_Line_No = shipmentLine.Line_No,
                        Order_No = shipmentLine.Order_No,
                        Order_Line_No = shipmentLine.Order_Line_No
                    });
                }

                foreach (var orderLine in directLines)
                {
                    var quantity = (orderLine.Quantity ?? 0m) - (orderLine.Quantity_Invoiced ?? 0m);
                    var lineAmount = orderLine.Unit_Price.HasValue ? quantity * orderLine.Unit_Price.Value : (decimal?)null;
                    var vatPercent = orderLine.VAT_Percent ?? 0m;

                    lineNo += 10000;

                    _context.SalesInvoiceLines.Add(new SalesInvoiceLine
                    {
                        Document_Type = "Invoice",
                        Document_No = invoiceNo,
                        Line_No = lineNo,
                        Type = orderLine.Type,
                        No_ = orderLine.No_,
                        Location_Code = orderLine.Location_Code,
                        Description = orderLine.Description,
                        Unit_of_Measure = orderLine.Unit_of_Measure,
                        Quantity = quantity,
                        Unit_Price = orderLine.Unit_Price,
                        Product_Group_Code = orderLine.Product_Group_Code,
                        Line_Amount = lineAmount,
                        VAT_Percent = vatPercent,
                        Amount_Including_VAT = lineAmount.HasValue ? lineAmount * (1 + vatPercent / 100m) : null,
                        Order_No = order.Document_No,
                        Order_Line_No = orderLine.Line_No
                    });
                }

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                return (null, $"Založení faktury selhalo, transakce byla vrácena zpět: {ex.Message}");
            }

            await RecalculateHeaderTotalsAsync("Invoice", invoiceNo);

            return (invoiceNo, null);
        }

        private async Task<SalesPostOrderViewModel> BuildPostOrderViewModelAsync(
            SalesInvoiceHeader header, string? mode, bool canShip, bool canInvoice)
        {
            var lines = await _context.SalesInvoiceLines
                .Where(l => l.Document_Type == "Order" && l.Document_No == header.Document_No)
                .OrderBy(l => l.Line_No)
                .ToListAsync();

            var shippedNotInvoiced = await _context.SalesShipmentLines
                .Where(l => l.Order_No == header.Document_No)
                .SumAsync(l => (decimal?)((l.Quantity ?? 0m) - l.Quantity_Invoiced)) ?? 0m;

            var vm = new SalesPostOrderViewModel
            {
                Order_No = header.Document_No,
                Customer_No = header.Customer_No,
                Sell_to_Customer_Name = header.Sell_to_Customer_Name,
                Location_Code = header.Location_Code,
                Status = header.Status,
                Posting_Date = DateOnly.FromDateTime(DateTime.Today),
                CanShip = canShip,
                CanInvoice = canInvoice,
                ShippedNotInvoiced = shippedNotInvoiced
            };

            foreach (var line in lines)
            {
                if (SalesShipmentPostingService.IsShippableType(line.Type))
                {
                    var location = SalesShipmentPostingService.LocationOf(line, header);
                    var outstanding = SalesShipmentPostingService.OutstandingQuantity(line);
                    // What this line could take: free stock plus its own reservations.
                    var available = await _shipmentPostingService.AvailableStockAsync(
                        line.No_, location, header.Document_No, line.Line_No);

                    vm.Lines.Add(new SalesShipLineViewModel
                    {
                        Line_No = line.Line_No,
                        Type = line.Type,
                        No_ = line.No_,
                        Description = line.Description,
                        Location_Code = location,
                        Unit_of_Measure = line.Unit_of_Measure,
                        Quantity = line.Quantity,
                        Quantity_Shipped = line.Quantity_Shipped,
                        Outstanding = outstanding,
                        Available = available,
                        // Never offer more than the location actually holds - the posting
                        // would only reject it.
                        Qty_to_Ship = Math.Max(Math.Min(outstanding, available), 0m)
                    });
                }
                else if (line.Type != "Comment")
                {
                    var outstanding = (line.Quantity ?? 0m) - (line.Quantity_Invoiced ?? 0m);

                    if (outstanding > 0m)
                    {
                        vm.DirectLines.Add(new SalesDirectLineViewModel
                        {
                            Line_No = line.Line_No,
                            Type = line.Type,
                            No_ = line.No_,
                            Description = line.Description,
                            Quantity = line.Quantity,
                            Quantity_Invoiced = line.Quantity_Invoiced,
                            Outstanding = outstanding
                        });
                    }
                }
            }

            // What the dialog opens on: what was asked for, else the first thing that can
            // actually be done.
            vm.Mode = mode switch
            {
                SalesPostOrderViewModel.ModeShip when canShip => SalesPostOrderViewModel.ModeShip,
                SalesPostOrderViewModel.ModeInvoice when canInvoice => SalesPostOrderViewModel.ModeInvoice,
                SalesPostOrderViewModel.ModeShipAndInvoice when canShip && canInvoice =>
                    SalesPostOrderViewModel.ModeShipAndInvoice,
                _ => canShip && vm.HasAnythingToShip
                    ? SalesPostOrderViewModel.ModeShip
                    : canInvoice
                        ? SalesPostOrderViewModel.ModeInvoice
                        : SalesPostOrderViewModel.ModeShip
            };

            return vm;
        }

        private async Task<SalesInvoiceShipmentLinesViewModel> BuildShipmentLinesViewModelAsync(SalesInvoiceHeader invoice)
        {
            var vm = new SalesInvoiceShipmentLinesViewModel
            {
                Invoice_No = invoice.Document_No,
                Customer_No = invoice.Customer_No,
                Sell_to_Customer_Name = invoice.Sell_to_Customer_Name
            };

            vm.ShipmentLines = await (
                from shipmentLine in _context.SalesShipmentLines
                join shipment in _context.SalesShipmentHeaders
                    on shipmentLine.Shipment_No equals shipment.Shipment_No
                where shipment.Sell_to_Customer_No == invoice.Customer_No
                      && (shipmentLine.Quantity ?? 0m) - shipmentLine.Quantity_Invoiced > 0m
                orderby shipment.Posting_Date, shipmentLine.Shipment_No, shipmentLine.Line_No
                select new SalesOpenShipmentLineViewModel
                {
                    Shipment_No = shipmentLine.Shipment_No,
                    Line_No = shipmentLine.Line_No,
                    Posting_Date = shipment.Posting_Date,
                    Order_No = shipmentLine.Order_No,
                    Order_Line_No = shipmentLine.Order_Line_No,
                    Type = shipmentLine.Type,
                    No_ = shipmentLine.No_,
                    Description = shipmentLine.Description,
                    Unit_of_Measure = shipmentLine.Unit_of_Measure,
                    Location_Code = shipmentLine.Location_Code,
                    Quantity = shipmentLine.Quantity ?? 0m,
                    Quantity_Invoiced = shipmentLine.Quantity_Invoiced,
                    Open_Quantity = (shipmentLine.Quantity ?? 0m) - shipmentLine.Quantity_Invoiced,
                    Unit_Price = (from orderLine in _context.SalesInvoiceLines
                                  where orderLine.Document_Type == "Order"
                                        && orderLine.Document_No == shipmentLine.Order_No
                                        && orderLine.Line_No == shipmentLine.Order_Line_No
                                  select orderLine.Unit_Price).FirstOrDefault()
                })
                .ToListAsync();

            return vm;
        }

        private async Task<SalesInvoiceLine?> FindOrderLineAsync(string? orderNo, int? orderLineNo)
        {
            if (string.IsNullOrWhiteSpace(orderNo) || orderLineNo == null)
            {
                return null;
            }

            return await _context.SalesInvoiceLines
                .FirstOrDefaultAsync(l => l.Document_Type == "Order"
                    && l.Document_No == orderNo
                    && l.Line_No == orderLineNo);
        }


        // ----- Reservations on the order card -------------------------------------------
        //
        // Everything here goes through IReservationService. This controller decides which
        // lines an action applies to and how the outcome reads; what a reservation is and in
        // what order supply is taken is the service's business, and is not repeated.

        /// <summary>
        /// The Rezervovat button. Scope is the ticked lines, or every line when nothing is
        /// ticked - the button says which before it is pressed.
        ///
        /// One line failing does not stop the others: a document with eight lines and one
        /// unknown item should end up with seven reservations and one error, not nothing.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Reserve(string no, string mode, int[]? lineNos)
        {
            var canceling = mode == ReserveMode_Cancel;

            // Checked here rather than with an attribute: one action serves four options and
            // cancelling is a different right from reserving. Hiding the option in the menu
            // is courtesy; this is the decision.
            var required = canceling
                ? Permissions.SalesOrderCancelReservation
                : Permissions.SalesOrderReserve;

            if (!_currentUser.HasPermission(required))
            {
                // The card hides the option, so this is either a direct post or a page that
                // was left open while the right was taken away. A fetch is told in the same
                // shape it expects, because the 403 page is HTML and would read as a crash.
                if (this.IsFetchRequest())
                {
                    Response.StatusCode = StatusCodes.Status403Forbidden;

                    return Json(new { ok = false, error = "K této akci nemáte oprávnění." });
                }

                return RedirectToAction("Denied", "Account");
            }

            if (!ReservationMode.All.Contains(mode) && !canceling)
            {
                TempData["PostError"] = "Neznámý způsob rezervace.";

                return await LineOutcomeAsync("Order", no);
            }

            // PurchaseOnly is a mode the service has and this card does not offer: the brief
            // asks for stock, worksheet and the automatic walk. Letting it through a posted
            // field would be a fifth option nobody can see.
            if (mode == ReservationMode.PurchaseOnly)
            {
                TempData["PostError"] = "Rezervace jen z nákupu se z karty neprovádí.";

                return await LineOutcomeAsync("Order", no);
            }

            var header = await _context.SalesInvoiceHeaders
                .FirstOrDefaultAsync(h => h.Document_Type == "Order" && h.Document_No == no);

            if (header == null)
            {
                return NotFound();
            }

            if (header.Status == "Converted")
            {
                TempData["PostError"] = "Order byl již zkonvertován na Invoice a nelze dále upravovat.";

                return await LineOutcomeAsync("Order", no);
            }

            var lines = await _context.SalesInvoiceLines
                .AsNoTracking()
                .Where(l => l.Document_Type == "Order" && l.Document_No == no)
                .OrderBy(l => l.Line_No)
                .ToListAsync();

            var picked = lineNos is { Length: > 0 }
                ? lines.Where(l => lineNos.Contains(l.Line_No)).ToList()
                : lines;

            var summary = new ReservationActionSummary
            {
                Mode = mode,
                ModeLabel = ModeLabel(mode),

                // What the action actually tries, which is what the confirmation asked
                // about: a comment line and a line with no location are still reported
                // below, but counting them here would contradict the question the user
                // just answered.
                LinesConsidered = picked.Count(CanEverBeReserved)
            };

            foreach (var line in picked)
            {
                var skip = WhyNotReservable(line, canceling);

                if (skip != null)
                {
                    summary.Skipped.Add(new ReservationActionSkip
                    {
                        Line_No = line.Line_No,
                        Item_No = line.No_,
                        Reason = skip
                    });

                    continue;
                }

                if (canceling)
                {
                    var canceled = await _reservations.CancelAsync(
                        ReservationSourceType.SalesLine, no, line.Line_No);

                    if (!canceled.Success)
                    {
                        summary.Errors.Add(new ReservationActionSkip
                        {
                            Line_No = line.Line_No,
                            Item_No = line.No_,
                            Reason = canceled.ErrorMessage ?? "Zrušení se nepodařilo."
                        });

                        continue;
                    }

                    if (canceled.CanceledCount > 0)
                    {
                        summary.Lines.Add(new ReservationActionLine
                        {
                            Line_No = line.Line_No,
                            Item_No = line.No_,
                            CanceledCount = canceled.CanceledCount,
                            CanceledQuantity = canceled.CanceledQuantity
                        });
                    }

                    continue;
                }

                // Quantity is left to the service: outstanding minus what is already
                // reserved is its own default, and working it out here would be a second
                // opinion on the same question.
                var result = await _reservations.ReserveAsync(
                    ReservationSourceType.SalesLine, no, line.Line_No, mode);

                if (!result.Success)
                {
                    summary.Errors.Add(new ReservationActionSkip
                    {
                        Line_No = line.Line_No,
                        Item_No = line.No_,
                        Reason = result.ErrorMessage ?? "Rezervace se nepodařila."
                    });

                    continue;
                }

                summary.Lines.Add(new ReservationActionLine
                {
                    Line_No = line.Line_No,
                    Item_No = line.No_,
                    FromStock = result.ReservedFromStock,
                    FromPurchase = result.ReservedFromPurchase,
                    ToWorksheet = result.ReservedToWorksheet,
                    NotCovered = result.NotCovered,
                    PurchaseOrders = result.Entries
                        .Where(e => e.Reservation_Type == ReservationType.PurchaseLine
                            && !string.IsNullOrWhiteSpace(e.Supply_Document_No))
                        .Select(e => e.Supply_Document_No!)
                        .Distinct()
                        .OrderBy(n => n)
                        .ToList(),
                    Worksheet_Code = result.Worksheet_Code,
                    Worksheet_Line_No = result.Worksheet_Line_No
                });
            }

            // Without fetch the outcome waits in TempData for the card to be redirected to;
            // with fetch the card is not reloading, so it travels back with the answer and
            // lands above the rows it is about.
            if (!this.IsFetchRequest())
            {
                TempData[ReservationSummaryKey] = System.Text.Json.JsonSerializer.Serialize(summary);

                return RedirectToAction("Card", new { documentType = "Order", no });
            }

            var panel = await LinesPanelAsync("Order", no);

            return Json(new
            {
                ok = true,
                html = panel == null
                    ? null
                    : await this.RenderPartialToStringAsync("Documents/_DocumentLines", panel),
                actionsHtml = await ActionBarHtmlAsync("Order", no),
                amount = DocumentMoney.WithCurrency(panel?.Amount, panel?.CurrencyCode),
                amountInclVat = DocumentMoney.WithCurrency(panel?.AmountIncludingVAT, panel?.CurrencyCode),
                summaryHtml = await this.RenderPartialToStringAsync("_ReservationSummary", summary)
            });
        }

        /// <summary>
        /// Why a line is left alone. Said in the user's terms rather than the service's,
        /// because these are all facts about the document that the user can see and fix.
        /// </summary>
        /// <summary>
        /// Whether the line could be reserved at all, whatever its quantities. The same
        /// question the card asks when it decides whether to draw a checkbox, so the two
        /// cannot drift apart.
        /// </summary>
        private static bool CanEverBeReserved(SalesInvoiceLine line) =>
            DocumentLineTypes.IsItem(line.Type)
            && !string.IsNullOrWhiteSpace(line.No_)
            && !string.IsNullOrWhiteSpace(line.Location_Code);

        private static string? WhyNotReservable(SalesInvoiceLine line, bool canceling)
        {
            if (!DocumentLineTypes.IsItem(line.Type))
            {
                return $"Řádek typu {line.Type} - rezervuje se jen zboží.";
            }

            if (string.IsNullOrWhiteSpace(line.No_))
            {
                return "Chybí zboží.";
            }

            if (string.IsNullOrWhiteSpace(line.Location_Code))
            {
                return "Chybí lokace.";
            }

            // A cancel has nothing to say about outstanding quantity: a line shipped in full
            // can still carry an open entry somebody wants rid of.
            if (canceling)
            {
                return line.Reserved_Quantity > 0m ? null : "Řádek nemá otevřenou rezervaci.";
            }

            var outstanding = (line.Quantity ?? 0m) - (line.Quantity_Shipped ?? 0m);

            if (outstanding <= 0m)
            {
                return "Vše vydáno.";
            }

            if (line.Reserved_Quantity >= outstanding)
            {
                return "Vše rezervováno.";
            }

            return null;
        }

        private static string ModeLabel(string mode) => mode switch
        {
            ReservationMode.Auto => "Automaticky",
            ReservationMode.StockOnly => "Jen sklad",
            ReservationMode.WorksheetOnly => "Jen sešit",
            ReservationMode.WorksheetUrgentOnly => "Jen sešit - rychlý",
            ReserveMode_Cancel => "Zrušit rezervaci",
            _ => mode
        };

        // ==================================================================
        // Vydat - what used to be the Ship half of Účtovat, now its own button above the
        // lines. The GL and the stock side of this are entirely SalesShipmentPostingService's
        // (FIFO, reserved layers first, locks, deadlock retry, the Quantity_Shipped bookkeeping
        // and the order's status) - nothing here duplicates any of that. What lives on this
        // side is only the plan a button press needs before it may call ShipAsync at all:
        // which lines, how much of each, and why a line was left out.
        // ==================================================================

        /// <summary>
        /// What Vydat would do, worked out once and used twice: unchanged for the
        /// confirmation PreviewShip answers with, and again by Ship right before it actually
        /// calls ShipAsync - so the plan the user confirmed is the plan that posts, not a
        /// second guess taken under lock a moment later.
        ///
        /// Selected with nothing ticked plans nothing, on purpose: a button that silently
        /// fell back to "all" the moment the selection was empty would ship lines nobody
        /// pointed at.
        ///
        /// Two lines on the same item and location share one pool of free stock - exactly
        /// what SalesShipmentPostingService.CheckStockAsync checks before ShipAsync writes
        /// anything. Asking AvailableStockAsync once per line without remembering what an
        /// earlier line in this same plan already spoke for would let both see the same free
        /// quantity and plan for it twice; ShipAsync would then refuse the whole shipment
        /// where this plan said everything was fine. The running total below is what keeps
        /// the two checks agreeing: each line takes its own reservation first, and only the
        /// rest draws on a pool every line for that item and location is seen reducing.
        /// </summary>
        private async Task<ShipActionSummary> BuildShipPlanAsync(
            SalesInvoiceHeader header, List<SalesInvoiceLine> lines, string mode, int[]? lineNos)
        {
            var summary = new ShipActionSummary { Mode = mode };

            var candidates = (mode == ShipModeSelected
                ? lines.Where(l => lineNos != null && lineNos.Contains(l.Line_No))
                : lines.AsEnumerable()).OrderBy(l => l.Line_No);

            var freeRemaining = new Dictionary<(string ItemNo, string Location), decimal>();

            foreach (var line in candidates)
            {
                // Not a real line at all - never worth reporting as skipped.
                if (line.Type == "Comment")
                {
                    continue;
                }

                if (!SalesShipmentPostingService.IsShippableType(line.Type))
                {
                    summary.Skipped.Add(new ShipActionSkip
                    {
                        Line_No = line.Line_No,
                        Item_No = line.No_,
                        Reason = $"jiný typ ({line.Type})"
                    });

                    continue;
                }

                var outstanding = SalesShipmentPostingService.OutstandingQuantity(line);

                if (outstanding <= 0m)
                {
                    summary.Skipped.Add(new ShipActionSkip
                    {
                        Line_No = line.Line_No,
                        Item_No = line.No_,
                        Reason = "nulové množství k výdeji - už vydáno celé"
                    });

                    continue;
                }

                var location = SalesShipmentPostingService.LocationOf(line, header);

                if (string.IsNullOrWhiteSpace(location) || string.IsNullOrWhiteSpace(line.No_))
                {
                    summary.Skipped.Add(new ShipActionSkip
                    {
                        Line_No = line.Line_No,
                        Item_No = line.No_,
                        Reason = "chybí lokace"
                    });

                    continue;
                }

                var key = (line.No_!, location!);

                var (free, reservedForLine) = await InventoryFifoConsumer.AvailableAsync(
                    _context, line.No_!, location!,
                    ReservationDemand.SalesLine(header.Document_No, line.Line_No));

                if (!freeRemaining.TryGetValue(key, out var remainingFree))
                {
                    remainingFree = Math.Max(free, 0m);
                }

                // The line's own reservation is exclusively its - taken first, and never
                // shared with anybody else's line - with only what is still outstanding
                // after that drawing on the pool the rest of this plan is also spending from.
                var ownShare = Math.Min(outstanding, Math.Max(reservedForLine, 0m));
                var fromPool = Math.Min(outstanding - ownShare, remainingFree);
                var quantity = ownShare + fromPool;

                freeRemaining[key] = remainingFree - fromPool;

                if (quantity <= 0m)
                {
                    summary.Skipped.Add(new ShipActionSkip
                    {
                        Line_No = line.Line_No,
                        Item_No = line.No_,
                        Reason = "nedostupné - na skladě není nic volného"
                    });

                    continue;
                }

                summary.Lines.Add(new ShipActionLine
                {
                    Line_No = line.Line_No,
                    Item_No = line.No_,
                    Description = line.Description,
                    Quantity = quantity
                });
            }

            return summary;
        }

        /// <summary>
        /// The counts behind the button's own label - "Vydat (dostupné: 3 ze 4 řádků)" - kept
        /// apart from <see cref="BuildShipPlanAsync"/> because the label needs no quantities
        /// and no skip reasons, only how many lines still owe something and how many of those
        /// have anything free right now.
        /// </summary>
        private async Task<(int Available, int Outstanding)> ShipCountsAsync(
            SalesInvoiceHeader header, List<SalesInvoiceLine> lines)
        {
            var outstanding = 0;
            var available = 0;

            foreach (var line in lines)
            {
                if (!SalesShipmentPostingService.IsShippableType(line.Type)
                    || SalesShipmentPostingService.OutstandingQuantity(line) <= 0m)
                {
                    continue;
                }

                outstanding++;

                var location = SalesShipmentPostingService.LocationOf(line, header);

                if (string.IsNullOrWhiteSpace(location))
                {
                    continue;
                }

                var free = await _shipmentPostingService.AvailableStockAsync(
                    line.No_, location, header.Document_No, line.Line_No);

                if (free > 0m)
                {
                    available++;
                }
            }

            return (available, outstanding);
        }

        /// <summary>
        /// The plan Vydat is about to carry out, for the confirmation bar - no lock, no
        /// write, so pressing the button costs nothing and a plan nobody confirms changes
        /// nothing on the order.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> PreviewShip(string no, string mode, int[]? lineNos)
        {
            if (!_currentUser.HasPermission(Permissions.SalesShipmentPost))
            {
                Response.StatusCode = StatusCodes.Status403Forbidden;

                return Json(new { ok = false, error = "K této akci nemáte oprávnění." });
            }

            var header = await _context.SalesInvoiceHeaders
                .AsNoTracking()
                .FirstOrDefaultAsync(h => h.Document_Type == "Order" && h.Document_No == no);

            if (header == null)
            {
                return Json(new { ok = false, error = $"Objednávka '{no}' nebyla nalezena." });
            }

            if (SalesOrderStatus.IsLocked(header.Status))
            {
                return Json(new
                {
                    ok = false,
                    error = $"Objednávka {no} je ve stavu '{header.Status}' a nelze z ní vydávat zboží."
                });
            }

            var lines = await _context.SalesInvoiceLines
                .AsNoTracking()
                .Where(l => l.Document_Type == "Order" && l.Document_No == no)
                .OrderBy(l => l.Line_No)
                .ToListAsync();

            var plan = await BuildShipPlanAsync(header, lines, mode, lineNos);

            return Json(new
            {
                ok = true,
                lineCount = plan.Lines.Count,
                totalQty = DocumentMoney.Quantity(plan.TotalQuantity),
                lines = plan.Lines.Select(l => new
                {
                    lineNo = l.Line_No, itemNo = l.Item_No, description = l.Description,
                    qty = DocumentMoney.Quantity(l.Quantity)
                }),
                // Named explicitly rather than left to the default camelCase policy, which
                // only lowercases the first letter: "Line_No" would otherwise reach the
                // browser as "line_No", not "lineNo", and previewAndConfirmShip's s.lineNo
                // would read undefined.
                skipped = plan.Skipped.Select(s => new { lineNo = s.Line_No, itemNo = s.Item_No, reason = s.Reason })
            });
        }

        /// <summary>
        /// The Vydat button: re-plans exactly as PreviewShip just did (stock can move between
        /// the two calls, so the plan is not trusted from the browser) and, if there is
        /// anything left in it, hands the quantities to
        /// <see cref="SalesShipmentPostingService.ShipAsync"/> - the one place that locks,
        /// retries on deadlock and actually moves stock.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Ship(string no, string mode, int[]? lineNos)
        {
            if (!_currentUser.HasPermission(Permissions.SalesShipmentPost))
            {
                if (this.IsFetchRequest())
                {
                    Response.StatusCode = StatusCodes.Status403Forbidden;

                    return Json(new { ok = false, error = "K této akci nemáte oprávnění." });
                }

                return RedirectToAction("Denied", "Account");
            }

            var header = await _context.SalesInvoiceHeaders
                .FirstOrDefaultAsync(h => h.Document_Type == "Order" && h.Document_No == no);

            if (header == null)
            {
                return NotFound();
            }

            if (SalesOrderStatus.IsLocked(header.Status))
            {
                TempData["PostError"] = $"Objednávka {no} je ve stavu '{header.Status}' a nelze z ní vydávat zboží.";

                return await ShipOutcomeAsync(no, null);
            }

            var lines = await _context.SalesInvoiceLines
                .AsNoTracking()
                .Where(l => l.Document_Type == "Order" && l.Document_No == no)
                .OrderBy(l => l.Line_No)
                .ToListAsync();

            var plan = await BuildShipPlanAsync(header, lines, mode, lineNos);

            if (plan.Lines.Count == 0)
            {
                TempData["PostError"] = mode == ShipModeSelected
                    ? "Nic k vydání - z vybraných řádků není dostupný žádný."
                    : "Nic k vydání - žádný řádek není dostupný.";

                return await ShipOutcomeAsync(no, plan);
            }

            var requested = plan.Lines.ToDictionary(l => l.Line_No, l => l.Quantity);

            var result = await _shipmentPostingService.ShipAsync(
                no, DateOnly.FromDateTime(DateTime.Today), requested);

            if (!result.Success)
            {
                TempData["PostError"] = result.ErrorMessage;

                return await ShipOutcomeAsync(no, null);
            }

            plan.ShipmentNo = result.ShipmentNo;

            TempData["LineNotice"] = plan.Skipped.Count == 0
                ? $"Výdejka {result.ShipmentNo} byla vydána."
                : $"Výdejka {result.ShipmentNo} byla vydána. Přeskočeno {plan.Skipped.Count} "
                    + (plan.Skipped.Count == 1 ? "řádek" : plan.Skipped.Count < 5 ? "řádky" : "řádků") + ".";

            // Carried separately from the sentence itself - the notice is plain text (it goes
            // through a browser's textContent on the fetch path), but the card still owes a
            // way to print what just posted, not only a description of it.
            TempData["LineNoticeShipmentNo"] = result.ShipmentNo;

            return await ShipOutcomeAsync(no, plan);
        }

        /// <summary>
        /// The same shape LineOutcomeAsync answers every other line action with, plus what is
        /// particular to Vydat: the summary (confirmed or not, so a 0-line plan still explains
        /// itself) and the status chip, since shipping is the one action that can move it
        /// without a Delete or an Add ever being involved.
        /// </summary>
        private async Task<IActionResult> ShipOutcomeAsync(string no, ShipActionSummary? plan)
        {
            if (!this.IsFetchRequest())
            {
                if (plan != null)
                {
                    TempData[ShipSummaryKey] = System.Text.Json.JsonSerializer.Serialize(plan);
                }

                return RedirectToAction("Card", new { documentType = "Order", no });
            }

            var error = TakeMessage("PostError");
            var notice = TakeMessage("LineNotice");
            var noticeShipmentNo = TakeMessage("LineNoticeShipmentNo");

            if (error != null)
            {
                return Json(new
                {
                    ok = false,
                    error,
                    summaryHtml = plan == null ? null : await this.RenderPartialToStringAsync("_ShipSummary", plan)
                });
            }

            var header = await _context.SalesInvoiceHeaders
                .AsNoTracking()
                .FirstOrDefaultAsync(h => h.Document_Type == "Order" && h.Document_No == no);

            var panel = await LinesPanelAsync("Order", no);

            int shipAvailable = 0, shipOutstanding = 0;

            if (header != null)
            {
                var lines = await _context.SalesInvoiceLines
                    .AsNoTracking()
                    .Where(l => l.Document_Type == "Order" && l.Document_No == no)
                    .ToListAsync();

                (shipAvailable, shipOutstanding) = await ShipCountsAsync(header, lines);
            }

            var status = header == null || panel == null
                ? null
                : OrderStatusChip(header, panel.Rows);

            return Json(new
            {
                ok = true,
                html = panel == null ? null : await this.RenderPartialToStringAsync("Documents/_DocumentLines", panel),
                actionsHtml = await ActionBarHtmlAsync("Order", no),
                amount = DocumentMoney.WithCurrency(panel?.Amount, panel?.CurrencyCode),
                amountInclVat = DocumentMoney.WithCurrency(panel?.AmountIncludingVAT, panel?.CurrencyCode),
                summaryHtml = plan == null ? null : await this.RenderPartialToStringAsync("_ShipSummary", plan),
                statusText = status?.Text,
                statusVariant = status?.Variant,
                shipAvailable,
                shipOutstanding,
                notice,
                noticeShipmentNo
            });
        }

        /// <summary>
        /// The per-line window: every entry the line ever had, with its chain. Reading it
        /// needs no more right than reading the order.
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> LineReservations(string no, int lineNo)
        {
            var line = await _context.SalesInvoiceLines
                .AsNoTracking()
                .FirstOrDefaultAsync(l =>
                    l.Document_Type == "Order" && l.Document_No == no && l.Line_No == lineNo);

            if (line == null)
            {
                return NotFound();
            }

            var entries = await _context.ReservationEntries
                .AsNoTracking()
                .Where(e => e.Source_Type == ReservationSourceType.SalesLine
                    && e.Source_Document_No == no
                    && e.Source_Line_No == lineNo)
                .OrderByDescending(e => e.Entry_No)
                .ToListAsync();

            var vm = new SalesLineReservationsViewModel
            {
                Document_No = no,
                Line_No = lineNo,
                Item_No = line.No_,
                Description = line.Description,
                Location_Code = line.Location_Code,
                Quantity = line.Quantity,
                Quantity_Shipped = line.Quantity_Shipped,
                Reserved_Quantity = line.Reserved_Quantity,
                CanCancelReservation = _currentUser.HasPermission(Permissions.SalesOrderCancelReservation)
            };

            foreach (var entry in entries)
            {
                vm.Entries.Add(new SalesLineReservationRow
                {
                    Entry_No = entry.Entry_No,
                    Parent_Entry_No = entry.Parent_Entry_No,
                    Status = entry.Status,
                    Reservation_Type = entry.Reservation_Type,
                    Quantity = entry.Quantity,
                    Supply = ReservationChainService.DescribeSupply(entry),
                    Created_By = entry.Created_By,
                    Created_Date = entry.Created_Date,
                    Status_Changed_By = entry.Status_Changed_By,
                    Status_Changed_Date = entry.Status_Changed_Date,
                    Chain = await _chains.BuildChainAsync(entry.Entry_No)
                });
            }

            return View(vm);
        }

        /// <summary>
        /// Cancel from the window: the whole line, or one entry of it. The service decides
        /// what cancelling means and recalculates what it touched.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CancelLineReservations(string no, int lineNo, int? entryNo)
        {
            if (!_currentUser.HasPermission(Permissions.SalesOrderCancelReservation))
            {
                return RedirectToAction("Denied", "Account");
            }

            var result = await _reservations.CancelAsync(
                ReservationSourceType.SalesLine, no, lineNo, entryNo);

            if (!result.Success)
            {
                TempData["PostError"] = result.ErrorMessage;
            }
            else if (result.CanceledCount == 0)
            {
                TempData["PostError"] = "Na řádku nebyla žádná otevřená rezervace ke zrušení.";
            }
            else
            {
                TempData["PostResult"] =
                    $"Zrušeno {result.CanceledCount} rezervací řádku {lineNo} "
                    + $"({result.CanceledQuantity:0.##} ks uvolněno).";
            }

            return RedirectToAction("LineReservations", new { no, lineNo });
        }
    }
}
