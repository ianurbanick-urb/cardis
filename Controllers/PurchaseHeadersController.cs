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
    [HasDocumentPermission("Purchase", "View")]
    public class PurchaseHeadersController : DocumentCardController
    {
        // The document types a new Purchase document can be created as - i.e. the ones that
        // have a No. Series behind them. Document_Type itself is never shown on the card
        // (it comes from the route and travels in a hidden field), so this list is what
        // the Index page offers in its "New ..." buttons.
        private static readonly string[] DocumentTypes = { "Quote", "Order", "Invoice", "Credit Memo" };

        // What a line on a purchase document can be. A vehicle arrives here as a Model - the
        // manufacturer's model, not a VIN, because the car is not in stock until it is
        // received - which is what the vehicle purchase entry writes onto the order it makes.
        private static readonly string[] LineTypes =
        {
            DocumentLineTypes.Item,
            DocumentLineTypes.Model,
            DocumentLineTypes.Account
        };

        private readonly CardisDbContext _context;
        private readonly NumberSeriesService _numberSeriesService;
        private readonly PurchaseInvoicePostingService _postingService;
        private readonly PurchaseReceiptPostingService _receiptPostingService;
        private readonly ICurrentUserService _currentUser;
        private readonly IDocumentDefaultsService _defaults;
        private readonly IReservationService _reservations;
        private readonly IPurchaseReceiptInvoicingService _receiptInvoicing;
        private readonly IDeletionGuard _deletionGuard;

        public PurchaseHeadersController(
            
            CardisDbContext context,
            NumberSeriesService numberSeriesService,
            PurchaseInvoicePostingService postingService,
            PurchaseReceiptPostingService receiptPostingService,
            ICurrentUserService currentUser,
            IDocumentDefaultsService defaults,
            IReservationService reservations,
            IPurchaseReceiptInvoicingService receiptInvoicing,
            IDeletionGuard deletionGuard)
        {
            _context = context;
            _numberSeriesService = numberSeriesService;
            _postingService = postingService;
            _receiptPostingService = receiptPostingService;
            _currentUser = currentUser;
            _defaults = defaults;
            _reservations = reservations;
            _receiptInvoicing = receiptInvoicing;
            _deletionGuard = deletionGuard;
        }

        private static string? GetNoSeriesRegisterFor(string documentType) => documentType switch
        {
            "Quote" => NoSeriesRegisters.PurchaseQuote,
            "Order" => NoSeriesRegisters.PurchaseOrder,
            "Invoice" => NoSeriesRegisters.PurchaseInvoice,
            "Credit Memo" => NoSeriesRegisters.PurchaseCreditMemo,
            _ => null
        };

        public async Task<IActionResult> Index(string? documentType = null, string? branch = null)
        {
            var query = _context.PurchaseHeaders.AsQueryable();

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
                .ThenBy(h => h.No_)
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
        [HasDocumentPermission("Purchase", "Edit")]
        public async Task<IActionResult> New(string documentType = "Order")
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
                Controller = "PurchaseHeaders",
                DocumentType = documentType,
                Caption = $"Purchase {documentType}",
                BranchCode = _currentUser.BranchCode,
                Locations = locations,
                SelectedLocation = _currentUser.GetDefaultLocationCode()
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasDocumentPermission("Purchase", "Edit")]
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

            var (no, error) = await _numberSeriesService.GetNextNoAsync(
                registerCode, _currentUser.BranchCode, locationCode);

            // Every document card shows its No., so there is no point opening one without a
            // number - send the user back to the list with the reason instead.
            if (string.IsNullOrEmpty(no))
            {
                TempData["PostError"] = error ?? "Nepodařilo se přidělit číslo dokladu.";
                return RedirectToAction("Index", new { documentType });
            }

            var header = new PurchaseHeader
            {
                Document_Type = documentType,
                No_ = no,
                Status = "Draft",
                Branch_ID = _currentUser.BranchCode,
                Location_Code = locationCode
            };

            _context.PurchaseHeaders.Add(header);
            await _context.SaveChangesAsync();

            return RedirectToAction("Card", new { documentType = header.Document_Type, no = header.No_ });
        }

        public async Task<IActionResult> Card(string documentType, string no)
        {
            var header = await _context.PurchaseHeaders
                .FirstOrDefaultAsync(h => h.Document_Type == documentType && h.No_ == no);

            if (header == null)
            {
                return NotFound();
            }

            var vm = new PurchaseHeaderCardViewModel
            {
                OriginalDocumentType = header.Document_Type,
                OriginalNo = header.No_,
                Document_Type = header.Document_Type,
                No_ = header.No_,
                Buy_from_Vendor_No = header.Buy_from_Vendor_No,
                Buy_from_Vendor_Name = header.Buy_from_Vendor_Name,
                Pay_to_Vendor_No = header.Pay_to_Vendor_No,
                Posting_Date = header.Posting_Date,
                Document_Date = header.Document_Date,
                Due_Date = header.Due_Date,
                Expected_Receipt_Date = header.Expected_Receipt_Date,
                Vendor_Invoice_No = header.Vendor_Invoice_No,
                Currency_Code = header.Currency_Code,
                Payment_Terms_Code = header.Payment_Terms_Code,
                Payment_Method_Code = header.Payment_Method_Code,
                Vendor_Posting_Group = header.Vendor_Posting_Group,
                Purch_Order_Type = header.Purch_Order_Type,
                Branch_ID = header.Branch_ID,
                Location_Code = header.Location_Code,
                Amount = header.Amount,
                Amount_Including_VAT = header.Amount_Including_VAT,
                Status = header.Status,
                Order_No = header.Order_No,
                Quote_No = header.Quote_No,
                General_Group_Code = header.General_Group_Code,
                VAT_Group_Code = header.VAT_Group_Code
            };

            if (header.Document_Type == "Order" && header.Status == "Converted")
            {
                var convertedInvoice = await _context.PurchaseHeaders
                    .Where(h => h.Document_Type == "Invoice" && h.Order_No == header.No_)
                    .Select(h => h.No_)
                    .FirstOrDefaultAsync();

                ViewBag.ConvertedToInvoiceNo = convertedInvoice;
            }

            if (header.Document_Type == "Quote" && header.Status == "Converted")
            {
                var convertedOrder = await _context.PurchaseHeaders
                    .Where(h => h.Document_Type == "Order" && h.Quote_No == header.No_)
                    .Select(h => h.No_)
                    .FirstOrDefaultAsync();

                ViewBag.ConvertedToOrderNo = convertedOrder;
            }

            vm.Lines = await _context.PurchaseLines
                .Where(pl => pl.Document_Type == documentType && pl.Document_No == no)
                .OrderBy(pl => pl.Line_No)
                .Select(pl => new PurchaseLineRowViewModel
                {
                    Line_No = pl.Line_No,
                    Type = pl.Type,
                    No_ = pl.No_,
                    Description = pl.Description,
                    Location_Code = pl.Location_Code,
                    Quantity = pl.Quantity,
                    Direct_Unit_Cost = pl.Direct_Unit_Cost,
                    Product_Group_Code = pl.Product_Group_Code,
                    Unit_of_Measure = pl.Unit_of_Measure,
                    VAT_Percent = pl.VAT_Percent,
                    Amount = pl.Amount,
                    Amount_Including_VAT = pl.Amount_Including_VAT,
                    Expected_Receipt_Date = pl.Expected_Receipt_Date,
                    Quantity_Received = pl.Quantity_Received,
                    Quantity_Invoiced = pl.Quantity_Invoiced,
                    Qty_Rcd_Not_Invoiced = pl.Qty_Rcd_Not_Invoiced,
                    Receipt_No = pl.Receipt_No,
                    Receipt_Line_No = pl.Receipt_Line_No
                })
                .ToListAsync();

            FillLineTypeChoices(vm, vm.Lines.Select(l => l.Type));

            // Why Smazat cannot be pressed, straight from the guard that would refuse the
            // post anyway - so the button says it instead of the user finding out by trying.
            ViewBag.DeleteRefusal = (await _deletionGuard.CheckDocumentAsync(
                DeletionModules.Purchase, header.Document_Type, header.No_)).Message;

            return View(vm);
        }

        /// <summary>
        /// What the new-line row offers and what it starts on. Both come from the server, so
        /// a line added without JavaScript starts as the same type as one added from the card.
        /// </summary>
        private static void FillLineTypeChoices(PurchaseHeaderCardViewModel vm, IEnumerable<string?> lineTypes)
        {
            vm.LineTypes = LineTypes;
            vm.DefaultLineType = DocumentLineTypes.DefaultFor(lineTypes, LineTypes);
        }

        /// <summary>The types of the lines this document already has.</summary>
        private async Task<List<string?>> LineTypesOfAsync(string documentType, string no) =>
            await _context.PurchaseLines
                .Where(pl => pl.Document_Type == documentType && pl.Document_No == no)
                .Select(pl => pl.Type)
                .ToListAsync();

        private Task<List<string?>> LineTypesOfAsync(PurchaseHeader header) =>
            LineTypesOfAsync(header.Document_Type, header.No_);

        /// <summary>
        /// The type a new line on this document starts as, read from the document itself -
        /// used when a line is posted without one at all.
        /// </summary>
        private async Task<string> DefaultLineTypeAsync(string documentType, string no) =>
            DocumentLineTypes.DefaultFor(await LineTypesOfAsync(documentType, no), LineTypes);

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasDocumentPermission("Purchase", "Edit")]
        public async Task<IActionResult> Card(PurchaseHeaderCardViewModel vm)
        {
            // A document always exists by the time its card is shown - New creates the draft
            // with a number from the No. Series and redirects here.
            var existing = await _context.PurchaseHeaders
                .FirstOrDefaultAsync(h => h.Document_Type == vm.OriginalDocumentType && h.No_ == vm.OriginalNo);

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
                return RedirectToAction("Card", new { documentType = existing.Document_Type, no = existing.No_ });
            }

            var refusal = await VendorChangeRefusalAsync(existing, vm);

            if (refusal != null)
            {
                ModelState.AddModelError(nameof(vm.Buy_from_Vendor_No), refusal);

                FillLineTypeChoices(vm, await LineTypesOfAsync(existing));

                return View(vm);
            }

            await ApplyHeaderEditsAsync(existing, vm);

            await _context.SaveChangesAsync();

            return RedirectToAction("Card", new { documentType = existing.Document_Type, no = existing.No_ });
        }

        /// <summary>
        /// Writes the card's fields onto the stored document and then lets the vendor fill
        /// what is still blank. The browser normally filled those the moment the vendor was
        /// picked; doing it again here is what makes a document written without JavaScript -
        /// an import, a direct post - come out the same.
        ///
        /// Only the fields this post actually carried are written. A post that says nothing
        /// about the vendor leaves the vendor as the database has it, so no action can blank
        /// a header by posting less than the whole card.
        /// </summary>
        private async Task ApplyHeaderEditsAsync(PurchaseHeader header, PurchaseHeaderCardViewModel vm)
        {
            var posted = PostedHeaderFields();

            var vendorChanged = posted.Has(nameof(vm.Buy_from_Vendor_No))
                && !string.Equals(
                    header.Buy_from_Vendor_No, vm.Buy_from_Vendor_No, StringComparison.OrdinalIgnoreCase);

            if (posted.Has(nameof(vm.Buy_from_Vendor_No))) header.Buy_from_Vendor_No = vm.Buy_from_Vendor_No;
            if (posted.Has(nameof(vm.Buy_from_Vendor_Name))) header.Buy_from_Vendor_Name = vm.Buy_from_Vendor_Name;
            if (posted.Has(nameof(vm.Pay_to_Vendor_No))) header.Pay_to_Vendor_No = vm.Pay_to_Vendor_No;
            if (posted.Has(nameof(vm.Posting_Date))) header.Posting_Date = vm.Posting_Date;
            if (posted.Has(nameof(vm.Document_Date))) header.Document_Date = vm.Document_Date;
            if (posted.Has(nameof(vm.Due_Date))) header.Due_Date = vm.Due_Date;
            if (posted.Has(nameof(vm.Expected_Receipt_Date))) header.Expected_Receipt_Date = vm.Expected_Receipt_Date;
            if (posted.Has(nameof(vm.Vendor_Invoice_No))) header.Vendor_Invoice_No = vm.Vendor_Invoice_No;
            if (posted.Has(nameof(vm.Currency_Code))) header.Currency_Code = vm.Currency_Code;
            if (posted.Has(nameof(vm.Payment_Terms_Code))) header.Payment_Terms_Code = vm.Payment_Terms_Code;
            if (posted.Has(nameof(vm.Payment_Method_Code))) header.Payment_Method_Code = vm.Payment_Method_Code;
            if (posted.Has(nameof(vm.General_Group_Code))) header.General_Group_Code = vm.General_Group_Code;
            if (posted.Has(nameof(vm.VAT_Group_Code))) header.VAT_Group_Code = vm.VAT_Group_Code;
            if (posted.Has(nameof(vm.Vendor_Posting_Group))) header.Vendor_Posting_Group = vm.Vendor_Posting_Group;
            if (posted.Has(nameof(vm.Purch_Order_Type))) header.Purch_Order_Type = vm.Purch_Order_Type;

            // The card locks these, so what the form says about them is ignored: the No. and
            // the branch identify the document, the location picked the number series it was
            // given, and the totals are added up from the lines.
            //   No_, Branch_ID, Location_Code, Amount, Amount_Including_VAT, Order_No, Quote_No

            // A status the form left out keeps the one the document has - a draft does not
            // become statusless because something posted without it.
            if (posted.Has(nameof(vm.Status)) && !string.IsNullOrWhiteSpace(vm.Status))
            {
                header.Status = vm.Status;
            }

            // A new vendor brings their own terms wholesale; otherwise only the gaps are
            // filled, which is what makes a document posted without JavaScript come out
            // the same as one written on the card.
            await _defaults.ApplyToPurchaseHeaderAsync(header, overwrite: vendorChanged);
        }

        /// <summary>
        /// The card sends every change to the header here and gets JSON back (see
        /// wwwroot/js/document-autosave.js), so what the user typed is in the database before
        /// a line action redirects the page. Validation is the same as the full post - a value
        /// the card refuses when posted is refused here too; the answer only names the fields
        /// instead of re-rendering the page.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasDocumentPermission("Purchase", "Edit")]
        public async Task<IActionResult> SaveHeader(PurchaseHeaderCardViewModel vm)
        {
            var existing = await _context.PurchaseHeaders
                .FirstOrDefaultAsync(h => h.Document_Type == vm.OriginalDocumentType && h.No_ == vm.OriginalNo);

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

            var refusal = await VendorChangeRefusalAsync(existing, vm);

            if (refusal != null)
            {
                return HeaderRefused(refusal, nameof(vm.Buy_from_Vendor_No));
            }

            await ApplyHeaderEditsAsync(existing, vm);

            await _context.SaveChangesAsync();

            // What the server owns goes back to the card: the totals computed from the lines,
            // the lookup codes as they were normalized (a code typed in the wrong case or
            // picked by description snaps back to the stored one), and anything the vendor
            // filled in - so a card whose JavaScript did not fire still catches up on save.
            return HeaderSaved(new Dictionary<string, string?>
            {
                ["Amount"] = existing.Amount?.ToString(),
                ["Amount_Including_VAT"] = existing.Amount_Including_VAT?.ToString(),
                ["Buy_from_Vendor_No"] = existing.Buy_from_Vendor_No,
                ["Buy_from_Vendor_Name"] = existing.Buy_from_Vendor_Name,
                ["Pay_to_Vendor_No"] = existing.Pay_to_Vendor_No,
                ["General_Group_Code"] = existing.General_Group_Code,
                ["VAT_Group_Code"] = existing.VAT_Group_Code,
                ["Vendor_Posting_Group"] = existing.Vendor_Posting_Group,
                ["Purch_Order_Type"] = existing.Purch_Order_Type,
                ["Currency_Code"] = existing.Currency_Code,
                ["Payment_Terms_Code"] = existing.Payment_Terms_Code,
                ["Payment_Method_Code"] = existing.Payment_Method_Code,
                ["Due_Date"] = existing.Due_Date?.ToString("yyyy-MM-dd"),
                ["Location_Code"] = existing.Location_Code,
                ["Status"] = existing.Status
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasDocumentPermission("Purchase", "Post")]
        public async Task<IActionResult> Post(string documentType, string no)
        {
            var result = await _postingService.PostAsync(documentType, no);

            if (!result.Success)
            {
                TempData["PostError"] = result.ErrorMessage;
                return RedirectToAction("Card", new { documentType, no });
            }

            TempData["PostSuccess"] = $"Doklad {documentType} {no} byl zaúčtován.";
            return RedirectToAction("Index", new { documentType });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasDocumentPermission("Purchase", "Post")]
        public async Task<IActionResult> ConvertToInvoice(string documentType, string no)
        {
            var order = await _context.PurchaseHeaders
                .FirstOrDefaultAsync(h => h.Document_Type == documentType && h.No_ == no);

            if (order == null)
            {
                return NotFound();
            }

            if (order.Document_Type != "Order")
            {
                TempData["PostError"] = "Na Invoice lze konvertovat jen doklad typu Order.";
                return RedirectToAction("Card", new { documentType, no });
            }

            if (order.Status == "Converted")
            {
                TempData["PostError"] = $"Order {no} byl již zkonvertován na Invoice.";
                return RedirectToAction("Card", new { documentType, no });
            }

            // Convert-to-Invoice copies the order wholesale and the invoice then writes the
            // stock itself - which would double anything already received. Such an order has
            // to be invoiced from its receipts instead.
            if (await _context.PurchaseLines.AnyAsync(l =>
                    l.Document_Type == documentType && l.Document_No == no && (l.Quantity_Received ?? 0m) > 0m))
            {
                TempData["PostError"] =
                    $"Na objednávce {no} je už přijaté zboží - fakturu vytvořte přes „Načíst řádky příjmů“ na nákupní faktuře.";
                return RedirectToAction("Card", new { documentType, no });
            }

            var lines = await _context.PurchaseLines
                .Where(l => l.Document_Type == documentType && l.Document_No == no)
                .OrderBy(l => l.Line_No)
                .ToListAsync();

            if (lines.Count == 0)
            {
                TempData["PostError"] = "Order nemá žádné řádky.";
                return RedirectToAction("Card", new { documentType, no });
            }

            // Converting retires the order without a receipt, so goods a sales order is
            // waiting for here would never arrive on a layer at all.
            foreach (var orderLine in lines)
            {
                var refusal = await _reservations.CheckPurchaseLineChangeAsync(
                    no, orderLine.Line_No, newQuantity: null);

                if (refusal != null)
                {
                    TempData["PostError"] = refusal;
                    return RedirectToAction("Card", new { documentType, no });
                }
            }

            var (invoiceNo, invoiceError) = await _numberSeriesService.GetNextNoAsync(
                NoSeriesRegisters.PurchaseInvoice, order.Branch_ID, order.Location_Code);

            if (string.IsNullOrEmpty(invoiceNo))
            {
                TempData["PostError"] = "Nepodařilo se přidělit číslo dokladu (No. Series pro Purchase Invoice není nastavena).";
                return RedirectToAction("Card", new { documentType, no });
            }

            await using var transaction = await _context.Database.BeginTransactionAsync();

            try
            {
                _context.PurchaseHeaders.Add(new PurchaseHeader
                {
                    Document_Type = "Invoice",
                    No_ = invoiceNo,
                    Order_No = order.No_,
                    Buy_from_Vendor_No = order.Buy_from_Vendor_No,
                    Buy_from_Vendor_Name = order.Buy_from_Vendor_Name,
                    Pay_to_Vendor_No = order.Pay_to_Vendor_No,
                    Posting_Date = order.Posting_Date,
                    Document_Date = order.Document_Date,
                    Due_Date = order.Due_Date,
                    Vendor_Invoice_No = order.Vendor_Invoice_No,
                    Currency_Code = order.Currency_Code,
                    Payment_Terms_Code = order.Payment_Terms_Code,
                    Payment_Method_Code = order.Payment_Method_Code,
                    Location_Code = order.Location_Code,
                    Status = "Draft",
                    General_Group_Code = order.General_Group_Code,
                    VAT_Group_Code = order.VAT_Group_Code,
                    Amount = order.Amount,
                    Amount_Including_VAT = order.Amount_Including_VAT
                });

                foreach (var line in lines)
                {
                    _context.PurchaseLines.Add(new PurchaseLine
                    {
                        Document_Type = "Invoice",
                        Document_No = invoiceNo,
                        Line_No = line.Line_No,
                        Buy_from_Vendor_No = line.Buy_from_Vendor_No,
                        Type = line.Type,
                        No_ = line.No_,
                        VIN = line.VIN,
                        Vehicle_Status = line.Vehicle_Status,
                        Location_Code = line.Location_Code,
                        Description = line.Description,
                        Description_2 = line.Description_2,
                        Unit_of_Measure = line.Unit_of_Measure,
                        Quantity = line.Quantity,
                        Direct_Unit_Cost = line.Direct_Unit_Cost,
                        VAT_Percent = line.VAT_Percent,
                        Amount = line.Amount,
                        Amount_Including_VAT = line.Amount_Including_VAT,
                        Product_Group_Code = line.Product_Group_Code,
                        VAT_Prod_Posting_Group = line.VAT_Prod_Posting_Group
                    });
                }

                order.Status = "Converted";

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                TempData["PostError"] = $"Konverze na Invoice selhala, transakce byla vrácena zpět: {ex.Message}";
                return RedirectToAction("Card", new { documentType, no });
            }

            TempData["PostSuccess"] = $"Order {no} byl zkonvertován na Invoice {invoiceNo}.";
            return RedirectToAction("Card", new { documentType = "Invoice", no = invoiceNo });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasDocumentPermission("Purchase", "Edit")]
        public async Task<IActionResult> ConvertToOrder(string documentType, string no)
        {
            var quote = await _context.PurchaseHeaders
                .FirstOrDefaultAsync(h => h.Document_Type == documentType && h.No_ == no);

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

            var lines = await _context.PurchaseLines
                .Where(l => l.Document_Type == documentType && l.Document_No == no)
                .OrderBy(l => l.Line_No)
                .ToListAsync();

            if (lines.Count == 0)
            {
                TempData["PostError"] = "Quote nemá žádné řádky.";
                return RedirectToAction("Card", new { documentType, no });
            }

            var (orderNo, orderError) = await _numberSeriesService.GetNextNoAsync(
                NoSeriesRegisters.PurchaseOrder, quote.Branch_ID, quote.Location_Code);

            if (string.IsNullOrEmpty(orderNo))
            {
                TempData["PostError"] = "Nepodařilo se přidělit číslo dokladu (No. Series pro Purchase Order není nastavena).";
                return RedirectToAction("Card", new { documentType, no });
            }

            await using var transaction = await _context.Database.BeginTransactionAsync();

            try
            {
                _context.PurchaseHeaders.Add(new PurchaseHeader
                {
                    Document_Type = "Order",
                    No_ = orderNo,
                    Quote_No = quote.No_,
                    Buy_from_Vendor_No = quote.Buy_from_Vendor_No,
                    Buy_from_Vendor_Name = quote.Buy_from_Vendor_Name,
                    Pay_to_Vendor_No = quote.Pay_to_Vendor_No,
                    Posting_Date = quote.Posting_Date,
                    Document_Date = quote.Document_Date,
                    Due_Date = quote.Due_Date,
                    Vendor_Invoice_No = quote.Vendor_Invoice_No,
                    Currency_Code = quote.Currency_Code,
                    Payment_Terms_Code = quote.Payment_Terms_Code,
                    Payment_Method_Code = quote.Payment_Method_Code,
                    Location_Code = quote.Location_Code,
                    Status = "Draft",
                    General_Group_Code = quote.General_Group_Code,
                    VAT_Group_Code = quote.VAT_Group_Code,
                    Amount = quote.Amount,
                    Amount_Including_VAT = quote.Amount_Including_VAT
                });

                foreach (var line in lines)
                {
                    _context.PurchaseLines.Add(new PurchaseLine
                    {
                        Document_Type = "Order",
                        Document_No = orderNo,
                        Line_No = line.Line_No,
                        Buy_from_Vendor_No = line.Buy_from_Vendor_No,
                        Type = line.Type,
                        No_ = line.No_,
                        VIN = line.VIN,
                        Vehicle_Status = line.Vehicle_Status,
                        Location_Code = line.Location_Code,
                        Description = line.Description,
                        Description_2 = line.Description_2,
                        Unit_of_Measure = line.Unit_of_Measure,
                        Quantity = line.Quantity,
                        Direct_Unit_Cost = line.Direct_Unit_Cost,
                        VAT_Percent = line.VAT_Percent,
                        Amount = line.Amount,
                        Amount_Including_VAT = line.Amount_Including_VAT,
                        Product_Group_Code = line.Product_Group_Code,
                        VAT_Prod_Posting_Group = line.VAT_Prod_Posting_Group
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

        /// <summary>The "Přijmout zboží" form for an order: what is still outstanding, per line.</summary>
        [HasPermission(Permissions.PurchaseReceiptView)]
        public async Task<IActionResult> Receive(string no)
        {
            var header = await _context.PurchaseHeaders
                .FirstOrDefaultAsync(h => h.Document_Type == "Order" && h.No_ == no);

            if (header == null)
            {
                return NotFound();
            }

            if (PurchaseOrderStatus.IsLocked(header.Status))
            {
                TempData["PostError"] = $"Objednávka {no} je ve stavu '{header.Status}' a nelze na ni přijímat zboží.";
                return RedirectToAction("Card", new { documentType = "Order", no });
            }

            var lines = await _context.PurchaseLines
                .Where(l => l.Document_Type == "Order" && l.Document_No == no)
                .OrderBy(l => l.Line_No)
                .ToListAsync();

            // What the item is decides whether the line can be received at all. Read once
            // for the whole page so each line can say so itself, rather than letting the
            // user find out by posting.
            var itemNos = lines
                .Where(l => PurchaseReceiptPostingService.IsReceivableType(l.Type)
                    && !string.IsNullOrWhiteSpace(l.No_))
                .Select(l => l.No_!)
                .Distinct()
                .ToList();

            var itemTypes = await _context.Items
                .AsNoTracking()
                .Where(i => itemNos.Contains(i.Code))
                .ToDictionaryAsync(i => i.Code, i => i.Item_Type);

            // What the user typed into the form whose post was refused. It comes back so a
            // rejected receipt does not cost them their figures - and a line they left at
            // the full outstanding quantity is still at the full outstanding quantity.
            var entered = ReadEnteredQuantities();

            var vm = new PurchaseReceiveViewModel
            {
                Order_No = header.No_,
                Buy_from_Vendor_No = header.Buy_from_Vendor_No,
                Buy_from_Vendor_Name = header.Buy_from_Vendor_Name,
                Location_Code = header.Location_Code,
                Status = header.Status,
                Posting_Date = DateOnly.FromDateTime(DateTime.Today)
            };

            foreach (var line in lines.Where(l => PurchaseReceiptPostingService.IsReceivableType(l.Type)))
            {
                var outstanding = PurchaseReceiptPostingService.OutstandingQuantity(line);

                vm.Lines.Add(new PurchaseReceiveLineViewModel
                {
                    Line_No = line.Line_No,
                    Type = line.Type,
                    No_ = line.No_,
                    Description = line.Description,
                    Location_Code = line.Location_Code,
                    Unit_of_Measure = line.Unit_of_Measure,
                    Quantity = line.Quantity,
                    Quantity_Received = line.Quantity_Received,
                    Outstanding = outstanding,
                    Direct_Unit_Cost = line.Direct_Unit_Cost,
                    Expected_Receipt_Date = line.Expected_Receipt_Date,

                    // The default is always what the order still owes, worked out fresh
                    // from the line. Only a figure the user typed themselves replaces it.
                    Qty_to_Receive = entered != null && entered.TryGetValue(line.Line_No, out var typed)
                        ? typed
                        : Math.Max(0m, outstanding)
                });

                var row = vm.Lines[^1];
                var itemType = line.No_ != null && itemTypes.TryGetValue(line.No_, out var t) ? t : null;

                if (string.IsNullOrWhiteSpace(line.No_))
                {
                    row.Can_Receive = false;
                    row.Notice = "Řádek nemá zboží, přijmout ho nelze.";
                }
                else if (itemType == null)
                {
                    row.Can_Receive = false;
                    row.Notice = $"Zboží '{line.No_}' není v číselníku zboží, přijmout ho nelze.";
                }
                else if (!ItemTypes.IsInventory(itemType))
                {
                    row.Can_Receive = false;
                    row.Notice = $"Zboží '{line.No_}' je typu {itemType}, ne Inventory - "
                        + "příjmem se nezpracovává.";
                }
                else if (outstanding <= 0m)
                {
                    row.Can_Receive = false;
                    row.Notice = (line.Quantity ?? 0m) <= 0m
                        ? "Řádek nemá objednané množství, není co přijmout."
                        : "Řádek je už celý přijatý.";
                }

                // A line the goods themselves rule out is offered at zero, so the rest of
                // the order posts without anyone clearing a box first. It overrides even a
                // figure carried back from a refused post: on this line every figure but
                // zero is one the receipt would refuse again.
                if (!row.Can_Receive && outstanding > 0m)
                {
                    row.Qty_to_Receive = 0m;
                }
            }

            if (vm.Lines.Count == 0)
            {
                TempData["PostError"] = $"Objednávka {no} nemá žádný řádek typu Item k příjmu.";
                return RedirectToAction("Card", new { documentType = "Order", no });
            }

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.PurchaseReceiptPost)]
        public async Task<IActionResult> Receive(string no, DateOnly postingDate, string? vendorShipmentNo,
            int[] lineNos, decimal?[] quantities)
        {
            if (lineNos.Length != quantities.Length)
            {
                TempData["PostError"] = "Formulář příjmu přišel poškozený, zkuste to znovu.";
                return RedirectToAction("Receive", new { no });
            }

            var requested = new Dictionary<int, decimal>();
            var typed = new Dictionary<int, decimal>();

            for (var i = 0; i < lineNos.Length; i++)
            {
                var quantity = quantities[i] ?? 0m;

                typed[lineNos[i]] = quantity;

                if (quantity != 0m)
                {
                    requested[lineNos[i]] = quantity;
                }
            }

            if (requested.Count == 0)
            {
                TempData["PostError"] = await NothingToReceiveMessageAsync(no);
                return RedirectToAction("Receive", new { no });
            }

            var result = await _receiptPostingService.ReceiveAsync(no, postingDate, vendorShipmentNo, requested);

            if (!result.Success)
            {
                TempData["PostError"] = result.ErrorMessage;

                // The figures go back with the error. Without this the page re-filled from
                // the order and quietly replaced a deliberate part-receipt with the whole
                // outstanding quantity - a second click would then receive more than the
                // user ever asked for.
                KeepEnteredQuantities(typed);

                return RedirectToAction("Receive", new { no });
            }

            TempData["PostSuccess"] = $"Příjem {result.ReceiptNo} byl zaúčtován, zboží je na skladě.";
            return RedirectToAction("Card", "PurchaseReceipts", new { no = result.ReceiptNo });
        }

        private const string ReceiveEnteredKey = "ReceiveEntered";

        /// <summary>
        /// Carries the quantities of a refused post back to the form. Dropped when every one
        /// of them is zero: there is nothing worth keeping then, and restoring a page of
        /// zeros would hide what the order still owes behind the last mistake.
        /// </summary>
        private void KeepEnteredQuantities(IDictionary<int, decimal> typed)
        {
            if (typed.Count == 0 || typed.Values.All(q => q == 0m))
            {
                return;
            }

            TempData[ReceiveEnteredKey] = System.Text.Json.JsonSerializer.Serialize(typed);
        }

        private Dictionary<int, decimal>? ReadEnteredQuantities()
        {
            if (TempData[ReceiveEnteredKey] is not string json)
            {
                return null;
            }

            try
            {
                return System.Text.Json.JsonSerializer.Deserialize<Dictionary<int, decimal>>(json);
            }
            catch (System.Text.Json.JsonException)
            {
                return null;
            }
        }

        /// <summary>
        /// Why there was nothing to receive. "Nothing entered" is the user's doing; an order
        /// that is already fully received is the order's, and saying so is the difference
        /// between a hint and a riddle.
        /// </summary>
        private async Task<string> NothingToReceiveMessageAsync(string no)
        {
            var lines = await _context.PurchaseLines
                .AsNoTracking()
                .Where(l => l.Document_Type == "Order" && l.Document_No == no && l.Type == "Item")
                .OrderBy(l => l.Line_No)
                .ToListAsync();

            var settled = lines
                .Where(l => PurchaseReceiptPostingService.OutstandingQuantity(l) <= 0m
                    && (l.Quantity ?? 0m) > 0m)
                .Select(l => l.Line_No.ToString())
                .ToList();

            if (lines.Count > 0 && settled.Count == lines.Count)
            {
                return $"Objednávka {no} je celá přijatá, není co přijmout "
                    + $"(řádky {string.Join(", ", settled)}).";
            }

            var message = "Není zadáno žádné množství k příjmu.";

            if (settled.Count > 0)
            {
                message += $" Plně přijaté řádky: {string.Join(", ", settled)}.";
            }

            return message;
        }

        /// <summary>
        /// "Vytvořit fakturu" on an order: makes a draft invoice out of what has been received
        /// against it and not yet billed. It does not post it - the vendor's own invoice number
        /// and their price still have to be put in, and that is the user's to do.
        ///
        /// This is the counterpart of ConvertToInvoice, which copies an order that has not been
        /// received at all. Once goods are in, the invoice must come from the receipts, or the
        /// posting would write the stock a second time.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.PurchaseInvoiceEdit)]
        public async Task<IActionResult> InvoiceFromReceipts(string no)
        {
            var order = await _context.PurchaseHeaders
                .FirstOrDefaultAsync(h => h.Document_Type == "Order" && h.No_ == no);

            if (order == null)
            {
                return NotFound();
            }

            var open = await _receiptInvoicing.OpenForOrderAsync(no, exceptInvoiceNo: null);

            if (open.Count == 0)
            {
                var received = await _context.PurchaseLines.AnyAsync(l =>
                    l.Document_Type == "Order" && l.Document_No == no && (l.Quantity_Received ?? 0m) > 0m);

                TempData["PostError"] = received
                    ? $"Na objednávce {no} je všechno přijaté zboží už vyfakturované."
                    : $"Na objednávce {no} zatím není nic přijato - fakturu lze vytvořit až z příjmu.";

                return RedirectToAction("Card", new { documentType = "Order", no });
            }

            var (invoiceNo, invoiceError) = await _numberSeriesService.GetNextNoAsync(
                NoSeriesRegisters.PurchaseInvoice, order.Branch_ID, order.Location_Code);

            if (string.IsNullOrEmpty(invoiceNo))
            {
                TempData["PostError"] = invoiceError
                    ?? "Nepodařilo se přidělit číslo dokladu (No. Series pro Purchase Invoice není nastavena).";

                return RedirectToAction("Card", new { documentType = "Order", no });
            }

            await using var transaction = await _context.Database.BeginTransactionAsync();

            try
            {
                var invoice = new PurchaseHeader
                {
                    Document_Type = "Invoice",
                    No_ = invoiceNo,
                    Order_No = order.No_,
                    Buy_from_Vendor_No = order.Buy_from_Vendor_No,
                    Buy_from_Vendor_Name = order.Buy_from_Vendor_Name,
                    Pay_to_Vendor_No = order.Pay_to_Vendor_No,
                    Posting_Date = DateOnly.FromDateTime(DateTime.Today),
                    Document_Date = DateOnly.FromDateTime(DateTime.Today),
                    Due_Date = order.Due_Date,
                    Currency_Code = order.Currency_Code,
                    Payment_Terms_Code = order.Payment_Terms_Code,
                    Payment_Method_Code = order.Payment_Method_Code,
                    Location_Code = order.Location_Code,
                    Status = "Draft",
                    General_Group_Code = order.General_Group_Code,
                    VAT_Group_Code = order.VAT_Group_Code,
                    Vendor_Posting_Group = order.Vendor_Posting_Group,
                    Purch_Order_Type = order.Purch_Order_Type,
                    Branch_ID = order.Branch_ID
                };

                // Fills in whatever the order left blank - terms, due date, posting groups -
                // without touching what it carried.
                await _defaults.ApplyToPurchaseHeaderAsync(invoice, overwrite: false);

                _context.PurchaseHeaders.Add(invoice);

                var lineNo = 0;

                foreach (var row in open)
                {
                    var receiptLine = await _context.PurchaseReceiptLines
                        .FirstOrDefaultAsync(r => r.Receipt_No == row.Receipt_No && r.Line_No == row.Line_No);

                    if (receiptLine == null)
                    {
                        continue;
                    }

                    lineNo += 10000;

                    await AddInvoiceLineFromReceiptAsync(
                        invoice, lineNo, receiptLine, row.Available, row.Unit_Cost);
                }

                await _context.SaveChangesAsync();
                await RecalculateHeaderTotalsAsync("Invoice", invoiceNo);

                await transaction.CommitAsync();

                TempData["LineNotice"] =
                    $"Faktura {invoiceNo} vytvořena z příjmů objednávky {no}. "
                    + "Doplňte číslo faktury dodavatele a zkontrolujte ceny, pak ji zaúčtujte.";

                return RedirectToAction("Card", new { documentType = "Invoice", no = invoiceNo });
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();

                TempData["PostError"] = $"Fakturu se nepodařilo vytvořit: {ex.Message}";

                return RedirectToAction("Card", new { documentType = "Order", no });
            }
        }

        /// <summary>
        /// The "Načíst řádky příjmů" picker for an invoice: this vendor's received-but-unbilled
        /// receipt lines, plus the order lines that are never received (Account) and so are
        /// invoiced straight off the order.
        /// </summary>
        [HasPermission(Permissions.PurchaseInvoiceEdit)]
        public async Task<IActionResult> ReceiptLines(string no, string? vendorNo, string? orderNo,
            string? receiptNo, string? itemNo, DateOnly? fromDate, DateOnly? toDate)
        {
            var invoice = await _context.PurchaseHeaders
                .FirstOrDefaultAsync(h => h.Document_Type == "Invoice" && h.No_ == no);

            if (invoice == null)
            {
                return NotFound();
            }

            // An invoice with no vendor yet is not an error - it is the ordinary way of
            // starting from the goods rather than from the supplier. Every vendor's open
            // receipts are offered, and whichever is picked decides whose invoice this is.
            var filter = new ReceiptLineFilter
            {
                Vendor_No = vendorNo,
                Order_No = orderNo,
                Receipt_No = receiptNo,
                Item_No = itemNo,
                From_Date = fromDate,
                To_Date = toDate
            };

            var vm = await BuildReceiptLinesViewModelAsync(invoice, filter);

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.PurchaseInvoiceEdit)]
        public async Task<IActionResult> ReceiptLines(string no, int[] include, string[] receiptNos,
            int[] receiptLineNos, decimal?[] quantities, decimal?[] costs,
            int[] includeOrder, string[] orderNos, int[] orderLineNos, decimal?[] orderQuantities, decimal?[] orderCosts)
        {
            var invoice = await _context.PurchaseHeaders
                .FirstOrDefaultAsync(h => h.Document_Type == "Invoice" && h.No_ == no);

            if (invoice == null)
            {
                return NotFound();
            }

            var added = 0;

            var lastLineNo = await _context.PurchaseLines
                .Where(l => l.Document_Type == "Invoice" && l.Document_No == no)
                .Select(l => (int?)l.Line_No)
                .MaxAsync() ?? 0;

            foreach (var index in include.Distinct().OrderBy(i => i))
            {
                if (index < 0 || index >= receiptNos.Length)
                {
                    continue;
                }

                var receiptNo = receiptNos[index];
                var receiptLineNo = receiptLineNos[index];

                var receiptLine = await _context.PurchaseReceiptLines
                    .FirstOrDefaultAsync(r => r.Receipt_No == receiptNo && r.Line_No == receiptLineNo);

                if (receiptLine == null)
                {
                    continue;
                }

                // What is really left: received, less invoiced, less what other drafts have
                // already spoken for. Counting only the posted figure would let two drafts
                // each claim the whole receipt and leave the second to fail at posting.
                var availability = await _receiptInvoicing.AvailabilityAsync(receiptNo, receiptLineNo, no);
                var open = availability?.Available ?? 0m;
                var quantity = quantities.Length > index ? quantities[index] ?? open : open;

                if (quantity <= 0m)
                {
                    continue;
                }

                if (quantity > open)
                {
                    var claimed = availability?.Quantity_On_Drafts ?? 0m;

                    TempData["PostError"] =
                        $"Příjem {receiptNo}/{receiptLineNo}: k fakturaci zbývá {open}, nelze načíst {quantity}."
                        + (claimed > 0m ? $" Na jiných rozpracovaných fakturách je z tohoto příjmu {claimed}." : "");

                    return RedirectToAction("ReceiptLines", new { no });
                }

                // The invoice may still be waiting for a vendor: the first receipt pulled in
                // decides whose it is, and the vendor's own defaults follow.
                var adopted = await AdoptVendorFromReceiptAsync(invoice, receiptNo);

                if (adopted != null)
                {
                    TempData["PostError"] = adopted;
                    return RedirectToAction("ReceiptLines", new { no });
                }

                var unitCost = (costs.Length > index ? costs[index] : null)
                    ?? availability?.Unit_Cost
                    ?? receiptLine.Direct_Unit_Cost
                    ?? 0m;

                lastLineNo += 10000;
                added++;

                await AddInvoiceLineFromReceiptAsync(invoice, lastLineNo, receiptLine, quantity, unitCost);
            }

            foreach (var index in includeOrder.Distinct().OrderBy(i => i))
            {
                if (index < 0 || index >= orderNos.Length)
                {
                    continue;
                }

                var orderNo = orderNos[index];
                var orderLineNo = orderLineNos[index];

                var orderLine = await _context.PurchaseLines
                    .FirstOrDefaultAsync(l => l.Document_Type == "Order" && l.Document_No == orderNo && l.Line_No == orderLineNo);

                if (orderLine == null)
                {
                    continue;
                }

                var open = (orderLine.Quantity ?? 0m) - (orderLine.Quantity_Invoiced ?? 0m);
                var quantity = orderQuantities.Length > index ? orderQuantities[index] ?? open : open;

                if (quantity <= 0m)
                {
                    continue;
                }

                if (quantity > open)
                {
                    TempData["PostError"] =
                        $"Objednávka {orderNo} řádek {orderLineNo}: nevyfakturováno zůstává {open}, nelze načíst {quantity}.";
                    return RedirectToAction("ReceiptLines", new { no });
                }

                var unitCost = (orderCosts.Length > index ? orderCosts[index] : null) ?? orderLine.Direct_Unit_Cost ?? 0m;

                lastLineNo += 10000;
                added++;

                await AddInvoiceLineFromOrderAsync(invoice, lastLineNo, orderLine, quantity, unitCost);
            }

            if (added == 0)
            {
                TempData["PostError"] = "Nebyl vybrán žádný řádek.";
                return RedirectToAction("ReceiptLines", new { no });
            }

            await _context.SaveChangesAsync();
            await RecalculateHeaderTotalsAsync("Invoice", no);

            TempData["PostSuccess"] = $"Na fakturu bylo načteno {added} řádků.";
            return RedirectToAction("Card", new { documentType = "Invoice", no });
        }

        private async Task<PurchaseInvoiceReceiptLinesViewModel> BuildReceiptLinesViewModelAsync(
            PurchaseHeader invoice, ReceiptLineFilter? filter = null)
        {
            var vendorNo = invoice.Buy_from_Vendor_No;
            var vendorOpen = string.IsNullOrWhiteSpace(vendorNo);

            var vm = new PurchaseInvoiceReceiptLinesViewModel
            {
                Invoice_No = invoice.No_,
                Buy_from_Vendor_No = vendorNo,
                Buy_from_Vendor_Name = invoice.Buy_from_Vendor_Name,
                Vendor_Open = vendorOpen,
                Filter_Vendor_No = filter?.Vendor_No,
                Filter_Order_No = filter?.Order_No,
                Filter_Receipt_No = filter?.Receipt_No,
                Filter_Item_No = filter?.Item_No,
                Filter_From_Date = filter?.From_Date,
                Filter_To_Date = filter?.To_Date
            };

            // The invoice's own vendor decides the list; only while it is still blank may the
            // filter choose one, and then only to narrow what is offered.
            var forVendor = vendorOpen ? filter?.Vendor_No : vendorNo;

            List<ReceiptLineAvailability> open;

            if (vendorOpen && string.IsNullOrWhiteSpace(forVendor))
            {
                // Nobody named: offer everybody's, so the goods can lead to the vendor.
                open = await OpenForEveryVendorAsync(invoice.No_, filter);
            }
            else
            {
                open = await _receiptInvoicing.OpenForVendorAsync(forVendor, invoice.No_, filter);
            }

            vm.ReceiptLines = open.Select(r => new OpenReceiptLineViewModel
            {
                Receipt_No = r.Receipt_No,
                Line_No = r.Line_No,
                Posting_Date = r.Posting_Date,
                Vendor_Shipment_No = r.Vendor_Shipment_No,
                Buy_from_Vendor_No = r.Buy_from_Vendor_No,
                Order_No = r.Order_No,
                Order_Line_No = r.Order_Line_No,
                No_ = r.No_,
                Description = r.Description,
                Unit_of_Measure = r.Unit_of_Measure,
                Location_Code = r.Location_Code,
                Quantity = r.Quantity,
                Quantity_Invoiced = r.Quantity_Invoiced,
                Quantity_On_Drafts = r.Quantity_On_Drafts,
                Open_Quantity = r.Available,
                Direct_Unit_Cost = r.Unit_Cost
            }).ToList();

            // Lines that never go through a receipt: billed straight off the order.
            var directOrderLines = await (
                from orderLine in _context.PurchaseLines
                join orderHeader in _context.PurchaseHeaders
                    on new { Type = orderLine.Document_Type, No = orderLine.Document_No }
                    equals new { Type = orderHeader.Document_Type, No = orderHeader.No_ }
                where orderLine.Document_Type == "Order"
                      && orderHeader.Buy_from_Vendor_No == vendorNo
                      && orderHeader.Status != "Converted"
                      && orderLine.Type != "Item"
                      && orderLine.Type != "Model"
                      && (orderLine.Quantity ?? 0m) - (orderLine.Quantity_Invoiced ?? 0m) > 0m
                orderby orderLine.Document_No, orderLine.Line_No
                select new OpenOrderLineViewModel
                {
                    Order_No = orderLine.Document_No,
                    Line_No = orderLine.Line_No,
                    Type = orderLine.Type,
                    No_ = orderLine.No_,
                    Description = orderLine.Description,
                    Unit_of_Measure = orderLine.Unit_of_Measure,
                    Quantity = orderLine.Quantity,
                    Quantity_Invoiced = orderLine.Quantity_Invoiced ?? 0m,
                    Open_Quantity = (orderLine.Quantity ?? 0m) - (orderLine.Quantity_Invoiced ?? 0m),
                    Direct_Unit_Cost = orderLine.Direct_Unit_Cost
                }).ToListAsync();

            vm.DirectOrderLines = vendorOpen ? new List<OpenOrderLineViewModel>() : directOrderLines;

            return vm;
        }

        /// <summary>
        /// Every vendor's open receipt lines, for an invoice that has not been given a vendor
        /// yet. Used only then: once the invoice belongs to somebody, offering another
        /// vendor's goods would invite an invoice that cannot be posted.
        /// </summary>
        private async Task<List<ReceiptLineAvailability>> OpenForEveryVendorAsync(
            string invoiceNo, ReceiptLineFilter? filter)
        {
            var vendorNos = await _context.PurchaseReceiptHeaders
                .Where(h => h.Buy_from_Vendor_No != null)
                .Select(h => h.Buy_from_Vendor_No!)
                .Distinct()
                .ToListAsync();

            var all = new List<ReceiptLineAvailability>();

            foreach (var vendor in vendorNos.OrderBy(v => v))
            {
                all.AddRange(await _receiptInvoicing.OpenForVendorAsync(vendor, invoiceNo, filter));
            }

            return all;
        }

        /// <summary>
        /// Gives a vendorless invoice the vendor of the receipt being pulled in, with that
        /// vendor's usual terms. A receipt from somebody else once the invoice has a vendor is
        /// refused: one invoice, one supplier - the posting could not settle it otherwise.
        /// </summary>
        /// <returns>A refusal, or null when the header is fine to go on with.</returns>
        private async Task<string?> AdoptVendorFromReceiptAsync(PurchaseHeader invoice, string receiptNo)
        {
            var receiptVendor = await _context.PurchaseReceiptHeaders
                .Where(h => h.Receipt_No == receiptNo)
                .Select(h => h.Buy_from_Vendor_No)
                .FirstOrDefaultAsync();

            if (string.IsNullOrWhiteSpace(receiptVendor))
            {
                return $"Příjem {receiptNo} nemá dodavatele.";
            }

            if (!string.IsNullOrWhiteSpace(invoice.Buy_from_Vendor_No))
            {
                return invoice.Buy_from_Vendor_No == receiptVendor
                    ? null
                    : $"Příjem {receiptNo} je od dodavatele {receiptVendor}, "
                      + $"faktura je dodavatele {invoice.Buy_from_Vendor_No}.";
            }

            invoice.Buy_from_Vendor_No = receiptVendor;

            // overwrite: false - anything the user has already filled in on the header is
            // theirs; this only completes what is still blank.
            await _defaults.ApplyToPurchaseHeaderAsync(invoice, overwrite: false);

            return null;
        }

        private async Task AddInvoiceLineFromReceiptAsync(
            PurchaseHeader invoice, int lineNo, PurchaseReceiptLine receiptLine, decimal quantity, decimal unitCost)
        {
            var (resolvedDescription, resolvedProductGroupCode, vatGroupCode, resolvedUnitOfMeasure, _) =
                await ResolvePurchaseLineMasterDataAsync(receiptLine.Type, receiptLine.No_);

            var vatPercent = await ResolveVatPercentAsync(invoice.General_Group_Code, vatGroupCode);
            var amount = quantity * unitCost;

            _context.PurchaseLines.Add(new PurchaseLine
            {
                Document_Type = "Invoice",
                Document_No = invoice.No_,
                Line_No = lineNo,
                Buy_from_Vendor_No = invoice.Buy_from_Vendor_No,
                Type = receiptLine.Type,
                No_ = receiptLine.No_,
                Description = string.IsNullOrWhiteSpace(receiptLine.Description) ? resolvedDescription : receiptLine.Description,
                Location_Code = receiptLine.Location_Code,
                Unit_of_Measure = receiptLine.Unit_of_Measure ?? resolvedUnitOfMeasure,
                Product_Group_Code = resolvedProductGroupCode,
                VAT_Prod_Posting_Group = vatGroupCode,
                Quantity = quantity,
                Direct_Unit_Cost = unitCost,
                Amount = amount,
                VAT_Percent = vatPercent,
                Amount_Including_VAT = amount * (1 + vatPercent / 100m),
                Receipt_No = receiptLine.Receipt_No,
                Receipt_Line_No = receiptLine.Line_No,
                Purch_Order_No = receiptLine.Order_No,
                Order_Line_No = receiptLine.Order_Line_No
            });
        }

        private async Task AddInvoiceLineFromOrderAsync(
            PurchaseHeader invoice, int lineNo, PurchaseLine orderLine, decimal quantity, decimal unitCost)
        {
            var vatGroupCode = orderLine.VAT_Prod_Posting_Group
                ?? await _postingService.ResolveVatGroupCodeAsync(orderLine.Type, orderLine.No_);

            var vatPercent = orderLine.VAT_Percent ?? await ResolveVatPercentAsync(invoice.General_Group_Code, vatGroupCode);
            var amount = quantity * unitCost;

            _context.PurchaseLines.Add(new PurchaseLine
            {
                Document_Type = "Invoice",
                Document_No = invoice.No_,
                Line_No = lineNo,
                Buy_from_Vendor_No = invoice.Buy_from_Vendor_No,
                Type = orderLine.Type,
                No_ = orderLine.No_,
                Description = orderLine.Description,
                Location_Code = orderLine.Location_Code,
                Unit_of_Measure = orderLine.Unit_of_Measure,
                Product_Group_Code = orderLine.Product_Group_Code,
                VAT_Prod_Posting_Group = vatGroupCode,
                Quantity = quantity,
                Direct_Unit_Cost = unitCost,
                Amount = amount,
                VAT_Percent = vatPercent,
                Amount_Including_VAT = amount * (1 + vatPercent / 100m),
                Purch_Order_No = orderLine.Document_No,
                Order_Line_No = orderLine.Line_No
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasDocumentPermission("Purchase", "Edit")]
        public async Task<IActionResult> AddLine(string documentType, string no, string? type, string? itemNo, string? description, string? locationCode, string? productGroupCode, decimal? quantity, decimal? directUnitCost)
        {
            var header = await _context.PurchaseHeaders
                .FirstOrDefaultAsync(h => h.Document_Type == documentType && h.No_ == no);

            if (header == null)
            {
                return NotFound();
            }

            if (header.Status == "Converted")
            {
                TempData["PostError"] = "Order byl již zkonvertován na Invoice a nelze dále upravovat.";
                return RedirectToAction("Card", new { documentType, no });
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
                return RedirectToAction("Card", new { documentType, no });
            }

            if (!lineNo.IsKnown)
            {
                TempData["PostError"] = $"'{itemNo}' není v číselníku {type} - vyberte hodnotu z nabídky.";
                return RedirectToAction("Card", new { documentType, no });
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
                return RedirectToAction("Card", new { documentType, no });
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
                return RedirectToAction("Card", new { documentType, no });
            }

            var (isKnownProductGroup, resolvedPostedProductGroupCode) = await this.ResolveAsync("ProductGroup", productGroupCode);

            if (!isKnownProductGroup)
            {
                TempData["PostError"] = $"'{productGroupCode}' není v číselníku Product Group - vyberte hodnotu z nabídky.";
                return RedirectToAction("Card", new { documentType, no });
            }

            productGroupCode = resolvedPostedProductGroupCode;

            if (type == "Item" && !string.IsNullOrWhiteSpace(resolvedNo))
            {
                var selectedItem = await _context.Items.FirstOrDefaultAsync(i => i.Code == resolvedNo);

                if (selectedItem?.Blocked == true)
                {
                    TempData["PostError"] = $"Položka '{resolvedNo}' je blokovaná a nelze ji použít.";
                    return RedirectToAction("Card", new { documentType, no });
                }

                if (selectedItem?.Item_Type == "Inventory" && string.IsNullOrWhiteSpace(locationCode))
                {
                    TempData["PostError"] = $"Položka '{resolvedNo}' je typu Inventory - je nutné zadat Location.";
                    return RedirectToAction("Card", new { documentType, no });
                }
            }

            var lastLineNo = await _context.PurchaseLines
                .Where(pl => pl.Document_Type == documentType && pl.Document_No == no)
                .Select(pl => (int?)pl.Line_No)
                .MaxAsync() ?? 0;

            // The same values the card filled in when the item was picked, applied again so
            // a line added without JavaScript comes out identical.
            var defaults = await _defaults.ForLineAsync(
                type, resolvedNo, header.General_Group_Code,
                string.IsNullOrWhiteSpace(locationCode) ? header.Location_Code : locationCode,
                new LinePriceContext
                {
                    Target = "Unit Cost",
                    Purch_Order_Type = header.Purch_Order_Type,
                    Document_Date = header.Document_Date
                });

            // A blocked part may not be sold or bought, and the refusal belongs here too:
            // the lookup hides it, but a direct post does not go through the lookup.
            if (defaults.Rejected)
            {
                TempData["PostError"] = defaults.Warning;

                return RedirectToAction("Card", new { documentType, no });
            }

            if (defaults.Warning != null)
            {
                TempData["LineWarning"] = defaults.Warning;
            }

            // A cost typed into the form is the user's; only an empty one is filled in.
            directUnitCost ??= defaults.Price;

            var vatPercent = defaults.VAT_Percent ?? 0m;

            var amount = quantity.HasValue && directUnitCost.HasValue ? quantity * directUnitCost : null;

            _context.PurchaseLines.Add(new PurchaseLine
            {
                Document_Type = documentType,
                Document_No = no,
                Line_No = lastLineNo + 10000,
                Type = type,
                No_ = resolvedNo,
                Description = string.IsNullOrWhiteSpace(description) ? defaults.Description : description,
                Description_2 = defaults.Description_2,
                Location_Code = string.IsNullOrWhiteSpace(locationCode) ? defaults.Location_Code : locationCode,
                Product_Group_Code = string.IsNullOrWhiteSpace(productGroupCode) ? defaults.Product_Group_Code : productGroupCode,
                VAT_Prod_Posting_Group = defaults.VAT_Prod_Posting_Group,
                Unit_of_Measure = defaults.Unit_of_Measure,
                Quantity = quantity,
                Direct_Unit_Cost = directUnitCost,
                Expected_Receipt_Date = header.Expected_Receipt_Date,
                Amount = amount,
                VAT_Percent = defaults.VAT_Percent,
                Amount_Including_VAT = amount.HasValue ? amount * (1 + vatPercent / 100m) : null
            });

            await _context.SaveChangesAsync();
            await RecalculateHeaderTotalsAsync(documentType, no);

            return RedirectToAction("Card", new { documentType, no });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasDocumentPermission("Purchase", "Delete")]
        public async Task<IActionResult> DeleteLine(string documentType, string no, int lineNo)
        {
            // Every rule about what may go - a converted document, a line already received or
            // invoiced, a line a sales order is waiting for - is the guard's, and it checks
            // them again inside the transaction that deletes.
            var outcome = await _deletionGuard.DeleteLineAsync(
                DeletionModules.Purchase, documentType, no, lineNo);

            if (!outcome.Success)
            {
                TempData["PostError"] = outcome.Message;

                // The document itself is gone - somebody deleted the whole thing while this
                // line was being looked at. The card would answer 404; the list can speak.
                if (outcome.TargetMissing)
                {
                    return RedirectToAction("Index", new { documentType });
                }

                return RedirectToAction("Card", new { documentType, no });
            }

            await RecalculateHeaderTotalsAsync(documentType, no);

            return RedirectToAction("Card", new { documentType, no });
        }

        /// <summary>
        /// Throws the whole document away, lines and all. Only a draft nothing has happened to
        /// yet: the guard refuses one that has been received, invoiced, or whose goods some
        /// sales order is waiting for.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasDocumentPermission("Purchase", "Delete")]
        public async Task<IActionResult> Delete(string documentType, string no)
        {
            var outcome = await _deletionGuard.DeleteDocumentAsync(
                DeletionModules.Purchase, documentType, no);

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
        /// <summary>
        /// Whether the vendor on this document may still be changed. Lines were priced and
        /// taxed under the vendor's groups, so once there are any, swapping the vendor
        /// underneath them would leave the lines disagreeing with the header.
        /// </summary>
        private async Task<string?> VendorChangeRefusalAsync(PurchaseHeader existing, PurchaseHeaderCardViewModel vm)
        {
            // A post that says nothing about the vendor is not changing the vendor - the
            // field simply did not travel with it, and the stored one stays.
            if (!PostedHeaderFields().Has(nameof(vm.Buy_from_Vendor_No)))
            {
                return null;
            }

            if (string.Equals(existing.Buy_from_Vendor_No, vm.Buy_from_Vendor_No, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            if (!string.IsNullOrWhiteSpace(vm.Buy_from_Vendor_No)
                && await _defaults.ForVendorAsync(vm.Buy_from_Vendor_No) == null)
            {
                return $"Dodavatel '{vm.Buy_from_Vendor_No}' neexistuje nebo je blokovaný.";
            }

            var hasLines = await _context.PurchaseLines
                .AnyAsync(l => l.Document_Type == existing.Document_Type && l.Document_No == existing.No_);

            return hasLines
                ? "Doklad už má řádky - dodavatele nelze změnit. Smažte řádky, nebo založte nový doklad."
                : null;
        }

        private async Task ValidateLookupFieldsAsync(PurchaseHeaderCardViewModel vm)
        {
            vm.Buy_from_Vendor_No = await this.ResolveOrInvalidAsync(vm.Buy_from_Vendor_No, nameof(vm.Buy_from_Vendor_No), "Vendor");

            vm.Pay_to_Vendor_No = await this.ResolveOrInvalidAsync(vm.Pay_to_Vendor_No, nameof(vm.Pay_to_Vendor_No), "Vendor");

            vm.Payment_Terms_Code = await this.ResolveOrInvalidAsync(vm.Payment_Terms_Code, nameof(vm.Payment_Terms_Code), "PaymentTerm");

            vm.Payment_Method_Code = await this.ResolveOrInvalidAsync(vm.Payment_Method_Code, nameof(vm.Payment_Method_Code), "PaymentMethod");

            vm.Location_Code = await this.ResolveOrInvalidAsync(vm.Location_Code, nameof(vm.Location_Code), "Location");

            vm.General_Group_Code = await this.ResolveOrInvalidAsync(vm.General_Group_Code, nameof(vm.General_Group_Code), "GeneralGroup");

            vm.VAT_Group_Code = await this.ResolveOrInvalidAsync(vm.VAT_Group_Code, nameof(vm.VAT_Group_Code), "VatGroup");

            vm.Vendor_Posting_Group = await this.ResolveOrInvalidAsync(
                vm.Vendor_Posting_Group, nameof(vm.Vendor_Posting_Group), "VendorPostingGroup");

            vm.Purch_Order_Type = await this.ResolveOrInvalidAsync(
                vm.Purch_Order_Type, nameof(vm.Purch_Order_Type), "PurchOrderType");
        }

        // Looks the typed No. up in the lookup table that belongs to the line's Type and
        // gives back the code as that table spells it, so a lowercase or differently cased
        // entry still ends up stored canonically. IsKnown is false only when something was
        // typed and no such record exists; an empty No. stays empty, and a Type without a
        // lookup keeps whatever was typed.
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
                "Model" => "Model",
                "Account" => "Account",
                _ => null
            };

            return this.ResolveLineEntityAsync(entity, typedNo);
        }

        private async Task<(string? Description, string? ProductGroupCode, string? VatGroupCode, string? UnitOfMeasure, string? ItemType)> ResolvePurchaseLineMasterDataAsync(string? type, string? itemNo)
        {
            if (string.IsNullOrWhiteSpace(itemNo))
            {
                return (null, null, null, null, null);
            }

            switch (type)
            {
                case "Item":
                    var item = await _context.Items.FirstOrDefaultAsync(i => i.Code == itemNo);
                    return (item?.Description, item?.Product_Group, item?.VAT_Group, item?.Base_Unit_of_Measure, item?.Item_Type);

                case "Model":
                    var model = await _context.VehicleModels.FirstOrDefaultAsync(m => m.Code == itemNo);
                    return (model?.Description, model?.Product_Group, model?.VAT_Group, null, null);

                case "Account":
                    var account = await _context.ChartOfAccounts.FirstOrDefaultAsync(a => a.Account_No == itemNo);
                    return (account?.Description, null, account?.VAT_Group_Code, null, null);

                default:
                    return (null, null, null, null, null);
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

        private async Task RecalculateHeaderTotalsAsync(string documentType, string no)
        {
            var header = await _context.PurchaseHeaders
                .FirstOrDefaultAsync(h => h.Document_Type == documentType && h.No_ == no);

            if (header == null)
            {
                return;
            }

            var lines = await _context.PurchaseLines
                .Where(pl => pl.Document_Type == documentType && pl.Document_No == no)
                .Select(pl => new { pl.Amount, pl.Amount_Including_VAT })
                .ToListAsync();

            header.Amount = lines.Sum(l => l.Amount ?? 0m);
            header.Amount_Including_VAT = lines.Sum(l => l.Amount_Including_VAT ?? (l.Amount ?? 0m));

            await _context.SaveChangesAsync();
        }

        /// <summary>
        /// Only the locations the user may work with: a line cannot be moved to a warehouse
        /// they have no business in. The header's own location is kept in the list even if it
        /// is not theirs, so an existing document still shows where it belongs.
        /// </summary>
    }
}
