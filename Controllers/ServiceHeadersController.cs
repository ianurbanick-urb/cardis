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
    /// <summary>
    /// Service documents, built from the same template as
    /// <see cref="SalesInvoiceHeadersController"/>: Quote converts to Order, Order to Invoice,
    /// and an Invoice or Credit Memo is posted. The one field a service document has beyond a
    /// sales one is VIN - the vehicle being serviced, looked up from Vehicle.
    /// </summary>
    [HasDocumentPermission("Service", "View")]
    public class ServiceHeadersController : DocumentCardController
    {
        // The document types a new Service document can be created as - i.e. the ones that
        // have a No. Series behind them. Document_Type itself is never shown on the card
        // (it comes from the route and travels in a hidden field), so this list is what
        // the Index page offers in its "New ..." buttons.
        private static readonly string[] DocumentTypes = { "Quote", "Order", "Invoice", "Credit Memo" };

        // What a line on a service document can be. The serviced vehicle belongs to the
        // document (VIN in the header), not to a line, so there is no vehicle type here.
        private static readonly string[] LineTypes =
        {
            DocumentLineTypes.Item,
            DocumentLineTypes.Labor,
            DocumentLineTypes.Account,
            DocumentLineTypes.Comment
        };

        private readonly CardisDbContext _context;
        private readonly NumberSeriesService _numberSeriesService;
        private readonly ServiceInvoicePostingService _postingService;
        private readonly ICurrentUserService _currentUser;
        private readonly IDeletionGuard _deletionGuard;

        public ServiceHeadersController(
            CardisDbContext context, NumberSeriesService numberSeriesService, ServiceInvoicePostingService postingService,
            ICurrentUserService currentUser, IDeletionGuard deletionGuard)
        {
            _context = context;
            _numberSeriesService = numberSeriesService;
            _postingService = postingService;
            _currentUser = currentUser;
            _deletionGuard = deletionGuard;
        }

        private static string? GetNoSeriesRegisterFor(string documentType) => documentType switch
        {
            "Quote" => NoSeriesRegisters.ServiceQuote,
            "Order" => NoSeriesRegisters.ServiceOrder,
            "Invoice" => NoSeriesRegisters.ServiceInvoice,
            "Credit Memo" => NoSeriesRegisters.ServiceCreditMemo,
            _ => null
        };

        public async Task<IActionResult> Index(string? documentType = null, string? branch = null)
        {
            var query = _context.ServiceHeaders.AsQueryable();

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
        [HasDocumentPermission("Service", "Edit")]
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
                Controller = "ServiceHeaders",
                DocumentType = documentType,
                Caption = $"Service {documentType}",
                BranchCode = _currentUser.BranchCode,
                Locations = locations,
                SelectedLocation = _currentUser.GetDefaultLocationCode()
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasDocumentPermission("Service", "Edit")]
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

            var header = new ServiceHeader
            {
                Document_Type = documentType,
                Document_No = documentNo,
                Status = "Draft",
                Branch_ID = _currentUser.BranchCode,
                Location_Code = locationCode
            };

            _context.ServiceHeaders.Add(header);
            await _context.SaveChangesAsync();

            return RedirectToAction("Card", new { documentType = header.Document_Type, no = header.Document_No });
        }

        public async Task<IActionResult> Card(string documentType, string no)
        {
            var header = await _context.ServiceHeaders
                .FirstOrDefaultAsync(h => h.Document_Type == documentType && h.Document_No == no);

            if (header == null)
            {
                return NotFound();
            }

            var vm = new ServiceHeaderCardViewModel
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
                Customer_No = header.Customer_No,
                Sell_to_Customer_Name = header.Sell_to_Customer_Name,
                VIN = header.VIN,
                VehicleDescription = await DescribeVehicleAsync(header.VIN),
                General_Group_Code = header.General_Group_Code,
                VAT_Group_Code = header.VAT_Group_Code,
                Currency_Code = header.Currency_Code,
                Payment_Terms_Code = header.Payment_Terms_Code,
                Payment_Method_Code = header.Payment_Method_Code,
                Branch_ID = header.Branch_ID,
                Location_Code = header.Location_Code,
                Amount = header.Amount,
                Amount_Including_VAT = header.Amount_Including_VAT,
                Status = header.Status
            };

            if (header.Document_Type == "Order" && header.Status == "Converted")
            {
                var convertedInvoice = await _context.ServiceHeaders
                    .Where(h => h.Document_Type == "Invoice" && h.Order_No == header.Document_No)
                    .Select(h => h.Document_No)
                    .FirstOrDefaultAsync();

                ViewBag.ConvertedToInvoiceNo = convertedInvoice;
            }

            if (header.Document_Type == "Quote" && header.Status == "Converted")
            {
                var convertedOrder = await _context.ServiceHeaders
                    .Where(h => h.Document_Type == "Order" && h.Quote_No == header.Document_No)
                    .Select(h => h.Document_No)
                    .FirstOrDefaultAsync();

                ViewBag.ConvertedToOrderNo = convertedOrder;
            }

            vm.Lines = await _context.ServiceLines
                .Where(l => l.Document_Type == documentType && l.Document_No == no)
                .OrderBy(l => l.Line_No)
                .Select(l => new ServiceLineRowViewModel
                {
                    Line_No = l.Line_No,
                    Type = l.Type,
                    No_ = l.No_,
                    Description = l.Description,
                    Location_Code = l.Location_Code,
                    Product_Group_Code = l.Product_Group_Code,
                    Unit_of_Measure = l.Unit_of_Measure,
                    Quantity = l.Quantity,
                    Unit_Price = l.Unit_Price,
                    VAT_Percent = l.VAT_Percent,
                    Line_Amount = l.Line_Amount,
                    Amount_Including_VAT = l.Amount_Including_VAT
                })
                .ToListAsync();

            FillLineTypeChoices(vm, vm.Lines.Select(l => l.Type));

            // Why Smazat cannot be pressed, straight from the guard that would refuse the
            // post anyway - so the button says it instead of the user finding out by trying.
            ViewBag.DeleteRefusal = (await _deletionGuard.CheckDocumentAsync(
                DeletionModules.Service, header.Document_Type, header.Document_No)).Message;

            return View(vm);
        }

        /// <summary>
        /// What the new-line row offers and what it starts on. Both come from the server, so
        /// a line added without JavaScript starts as the same type as one added from the card.
        /// </summary>
        private static void FillLineTypeChoices(ServiceHeaderCardViewModel vm, IEnumerable<string?> lineTypes)
        {
            vm.LineTypes = LineTypes;
            vm.DefaultLineType = DocumentLineTypes.DefaultFor(lineTypes, LineTypes);
        }

        /// <summary>The types of the lines this document already has.</summary>
        private async Task<List<string?>> LineTypesOfAsync(string documentType, string no) =>
            await _context.ServiceLines
                .Where(l => l.Document_Type == documentType && l.Document_No == no)
                .Select(l => l.Type)
                .ToListAsync();

        private Task<List<string?>> LineTypesOfAsync(ServiceHeader header) =>
            LineTypesOfAsync(header.Document_Type, header.Document_No);

        /// <summary>
        /// The type a new line on this document starts as, read from the document itself -
        /// used when a line is posted without one at all.
        /// </summary>
        private async Task<string> DefaultLineTypeAsync(string documentType, string no) =>
            DocumentLineTypes.DefaultFor(await LineTypesOfAsync(documentType, no), LineTypes);

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasDocumentPermission("Service", "Edit")]
        public async Task<IActionResult> Card(ServiceHeaderCardViewModel vm)
        {
            var existing = await _context.ServiceHeaders
                .FirstOrDefaultAsync(h => h.Document_Type == vm.OriginalDocumentType && h.Document_No == vm.OriginalNo);

            if (existing == null)
            {
                return NotFound();
            }

            await ValidateLookupFieldsAsync(vm);

            if (!ModelState.IsValid)
            {
                vm.VehicleDescription = await DescribeVehicleAsync(vm.VIN);
                FillLineTypeChoices(vm, await LineTypesOfAsync(existing));

                return View(vm);
            }

            if (existing.Status == "Converted")
            {
                TempData["PostError"] = "Doklad byl již zkonvertován a nelze dále upravovat.";
                return RedirectToAction("Card", new { documentType = existing.Document_Type, no = existing.Document_No });
            }

            ApplyHeaderEdits(existing, vm);

            await _context.SaveChangesAsync();

            return RedirectToAction("Card", new { documentType = existing.Document_Type, no = existing.Document_No });
        }

        /// <summary>
        /// Writes the card's fields onto the stored document. Only the fields this post
        /// actually carried are written: a post that says nothing about the customer leaves
        /// the customer as the database has it, so no action can blank a header by posting
        /// less than the whole card.
        /// </summary>
        private void ApplyHeaderEdits(ServiceHeader existing, ServiceHeaderCardViewModel vm)
        {
            var posted = PostedHeaderFields();

            if (posted.Has(nameof(vm.Posting_Date))) existing.Posting_Date = vm.Posting_Date;
            if (posted.Has(nameof(vm.Document_Date))) existing.Document_Date = vm.Document_Date;
            if (posted.Has(nameof(vm.Due_Date))) existing.Due_Date = vm.Due_Date;
            if (posted.Has(nameof(vm.Customer_No))) existing.Customer_No = vm.Customer_No;
            if (posted.Has(nameof(vm.Sell_to_Customer_Name))) existing.Sell_to_Customer_Name = vm.Sell_to_Customer_Name;
            if (posted.Has(nameof(vm.VIN))) existing.VIN = vm.VIN;
            if (posted.Has(nameof(vm.General_Group_Code))) existing.General_Group_Code = vm.General_Group_Code;
            if (posted.Has(nameof(vm.VAT_Group_Code))) existing.VAT_Group_Code = vm.VAT_Group_Code;
            if (posted.Has(nameof(vm.Currency_Code))) existing.Currency_Code = vm.Currency_Code;
            if (posted.Has(nameof(vm.Payment_Terms_Code))) existing.Payment_Terms_Code = vm.Payment_Terms_Code;
            if (posted.Has(nameof(vm.Payment_Method_Code))) existing.Payment_Method_Code = vm.Payment_Method_Code;

            // The card locks these, so what the form says about them is ignored: the No. and
            // the branch identify the document, the location picked the number series it was
            // given, and the totals are added up from the lines.
            //   Document_No, Branch_ID, Location_Code, Amount, Amount_Including_VAT, Order_No, Quote_No

            // A status the form left out keeps the one the document has.
            if (posted.Has(nameof(vm.Status)) && !string.IsNullOrWhiteSpace(vm.Status))
            {
                existing.Status = vm.Status;
            }
        }

        /// <summary>
        /// The card sends every change to the header here and gets JSON back (see
        /// wwwroot/js/document-autosave.js), so what the user typed is in the database before
        /// a line action redirects the page. Validation is the same as the full post; the
        /// answer only names the fields instead of re-rendering the page.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasDocumentPermission("Service", "Edit")]
        public async Task<IActionResult> SaveHeader(ServiceHeaderCardViewModel vm)
        {
            var existing = await _context.ServiceHeaders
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

            ApplyHeaderEdits(existing, vm);

            await _context.SaveChangesAsync();

            // What the server owns goes back to the card: the totals computed from the lines
            // and the lookup codes as they were normalized.
            return HeaderSaved(new Dictionary<string, string?>
            {
                ["Amount"] = existing.Amount?.ToString(),
                ["Amount_Including_VAT"] = existing.Amount_Including_VAT?.ToString(),
                ["Customer_No"] = existing.Customer_No,
                ["Sell_to_Customer_Name"] = existing.Sell_to_Customer_Name,
                ["VIN"] = existing.VIN,
                ["General_Group_Code"] = existing.General_Group_Code,
                ["VAT_Group_Code"] = existing.VAT_Group_Code,
                ["Currency_Code"] = existing.Currency_Code,
                ["Payment_Terms_Code"] = existing.Payment_Terms_Code,
                ["Payment_Method_Code"] = existing.Payment_Method_Code,
                ["Location_Code"] = existing.Location_Code,
                ["Status"] = existing.Status
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasDocumentPermission("Service", "Post")]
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
        [HasDocumentPermission("Service", "Post")]
        public async Task<IActionResult> ConvertToInvoice(string documentType, string no)
        {
            var order = await _context.ServiceHeaders
                .FirstOrDefaultAsync(h => h.Document_Type == documentType && h.Document_No == no);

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

            var lines = await _context.ServiceLines
                .Where(l => l.Document_Type == documentType && l.Document_No == no)
                .OrderBy(l => l.Line_No)
                .ToListAsync();

            if (lines.Count == 0)
            {
                TempData["PostError"] = "Order nemá žádné řádky.";
                return RedirectToAction("Card", new { documentType, no });
            }

            var (invoiceNo, invoiceError) = await _numberSeriesService.GetNextNoAsync(
                NoSeriesRegisters.ServiceInvoice, order.Branch_ID, order.Location_Code);

            if (string.IsNullOrEmpty(invoiceNo))
            {
                TempData["PostError"] = "Nepodařilo se přidělit číslo dokladu (No. Series pro Service Invoice není nastavena).";
                return RedirectToAction("Card", new { documentType, no });
            }

            await using var transaction = await _context.Database.BeginTransactionAsync();

            try
            {
                _context.ServiceHeaders.Add(new ServiceHeader
                {
                    Document_Type = "Invoice",
                    Document_No = invoiceNo,
                    Order_No = order.Document_No,
                    Posting_Date = order.Posting_Date,
                    Document_Date = order.Document_Date,
                    Due_Date = order.Due_Date,
                    Customer_No = order.Customer_No,
                    Sell_to_Customer_Name = order.Sell_to_Customer_Name,
                    VIN = order.VIN,
                    General_Group_Code = order.General_Group_Code,
                    VAT_Group_Code = order.VAT_Group_Code,
                    Currency_Code = order.Currency_Code,
                    Payment_Terms_Code = order.Payment_Terms_Code,
                    Payment_Method_Code = order.Payment_Method_Code,
                    Location_Code = order.Location_Code,
                    Status = "Draft",
                    Amount = order.Amount,
                    Amount_Including_VAT = order.Amount_Including_VAT
                });

                foreach (var line in lines)
                {
                    _context.ServiceLines.Add(CopyLine(line, "Invoice", invoiceNo));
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
        [HasDocumentPermission("Service", "Edit")]
        public async Task<IActionResult> ConvertToOrder(string documentType, string no)
        {
            var quote = await _context.ServiceHeaders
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

            var lines = await _context.ServiceLines
                .Where(l => l.Document_Type == documentType && l.Document_No == no)
                .OrderBy(l => l.Line_No)
                .ToListAsync();

            if (lines.Count == 0)
            {
                TempData["PostError"] = "Quote nemá žádné řádky.";
                return RedirectToAction("Card", new { documentType, no });
            }

            var (orderNo, orderError) = await _numberSeriesService.GetNextNoAsync(
                NoSeriesRegisters.ServiceOrder, quote.Branch_ID, quote.Location_Code);

            if (string.IsNullOrEmpty(orderNo))
            {
                TempData["PostError"] = "Nepodařilo se přidělit číslo dokladu (No. Series pro Service Order není nastavena).";
                return RedirectToAction("Card", new { documentType, no });
            }

            await using var transaction = await _context.Database.BeginTransactionAsync();

            try
            {
                _context.ServiceHeaders.Add(new ServiceHeader
                {
                    Document_Type = "Order",
                    Document_No = orderNo,
                    Quote_No = quote.Document_No,
                    Posting_Date = quote.Posting_Date,
                    Document_Date = quote.Document_Date,
                    Due_Date = quote.Due_Date,
                    Customer_No = quote.Customer_No,
                    Sell_to_Customer_Name = quote.Sell_to_Customer_Name,
                    VIN = quote.VIN,
                    General_Group_Code = quote.General_Group_Code,
                    VAT_Group_Code = quote.VAT_Group_Code,
                    Currency_Code = quote.Currency_Code,
                    Payment_Terms_Code = quote.Payment_Terms_Code,
                    Payment_Method_Code = quote.Payment_Method_Code,
                    Location_Code = quote.Location_Code,
                    Status = "Draft",
                    Amount = quote.Amount,
                    Amount_Including_VAT = quote.Amount_Including_VAT
                });

                foreach (var line in lines)
                {
                    _context.ServiceLines.Add(CopyLine(line, "Order", orderNo));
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
        [HasDocumentPermission("Service", "Edit")]
        public async Task<IActionResult> AddLine(string documentType, string no, string? type, string? itemNo, string? description, string? locationCode, string? productGroupCode, decimal? quantity, decimal? unitPrice)
        {
            var header = await _context.ServiceHeaders
                .FirstOrDefaultAsync(h => h.Document_Type == documentType && h.Document_No == no);

            if (header == null)
            {
                return NotFound();
            }

            if (header.Status == "Converted")
            {
                TempData["PostError"] = "Doklad byl již zkonvertován a nelze dále upravovat.";
                return RedirectToAction("Card", new { documentType, no });
            }

            // The card shows the default picked already, but the server is what decides it:
            // a line posted without a type - straight to this action, no JavaScript - starts
            // as the same type as one added from the card.
            if (string.IsNullOrWhiteSpace(type))
            {
                type = await DefaultLineTypeAsync(documentType, no);
            }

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

            var (isKnownProductGroup, resolvedProductGroup) = await this.ResolveAsync("ProductGroup", productGroupCode);

            if (!isKnownProductGroup)
            {
                TempData["PostError"] = $"'{productGroupCode}' není v číselníku Product Group - vyberte hodnotu z nabídky.";
                return RedirectToAction("Card", new { documentType, no });
            }

            productGroupCode = resolvedProductGroup;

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

            var lastLineNo = await _context.ServiceLines
                .Where(l => l.Document_Type == documentType && l.Document_No == no)
                .Select(l => (int?)l.Line_No)
                .MaxAsync() ?? 0;

            var (resolvedDescription, resolvedProductGroupCode, vatGroupCode, resolvedUnitOfMeasure) =
                await ResolveLineMasterDataAsync(type, resolvedNo);

            var vatPercent = await ResolveVatPercentAsync(header.General_Group_Code, vatGroupCode);

            var lineAmount = quantity.HasValue && unitPrice.HasValue ? quantity * unitPrice : null;

            _context.ServiceLines.Add(new ServiceLine
            {
                Document_Type = documentType,
                Document_No = no,
                Line_No = lastLineNo + 10000,
                Type = type,
                No_ = resolvedNo,
                Description = string.IsNullOrWhiteSpace(description) ? resolvedDescription : description,
                Location_Code = locationCode,
                Product_Group_Code = string.IsNullOrWhiteSpace(productGroupCode) ? resolvedProductGroupCode : productGroupCode,
                Unit_of_Measure = resolvedUnitOfMeasure,
                Quantity = quantity,
                Unit_Price = unitPrice,
                Line_Amount = lineAmount,
                VAT_Percent = vatPercent,
                Amount_Including_VAT = lineAmount.HasValue ? lineAmount * (1 + vatPercent / 100m) : null
            });

            await _context.SaveChangesAsync();
            await RecalculateHeaderTotalsAsync(documentType, no);

            return RedirectToAction("Card", new { documentType, no });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasDocumentPermission("Service", "Delete")]
        public async Task<IActionResult> DeleteLine(string documentType, string no, int lineNo)
        {
            // The same guard the sales and purchase cards use, so a rule written for one
            // document type cannot be missing here.
            var outcome = await _deletionGuard.DeleteLineAsync(
                DeletionModules.Service, documentType, no, lineNo);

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

        /// <summary>Throws the whole document away, lines and all - a draft only.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasDocumentPermission("Service", "Delete")]
        public async Task<IActionResult> Delete(string documentType, string no)
        {
            var outcome = await _deletionGuard.DeleteDocumentAsync(
                DeletionModules.Service, documentType, no);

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

        private static ServiceLine CopyLine(ServiceLine line, string documentType, string documentNo) => new()
        {
            Document_Type = documentType,
            Document_No = documentNo,
            Line_No = line.Line_No,
            Type = line.Type,
            No_ = line.No_,
            Description = line.Description,
            Location_Code = line.Location_Code,
            Product_Group_Code = line.Product_Group_Code,
            Unit_of_Measure = line.Unit_of_Measure,
            Quantity = line.Quantity,
            Unit_Price = line.Unit_Price,
            Line_Amount = line.Line_Amount,
            VAT_Percent = line.VAT_Percent,
            Amount_Including_VAT = line.Amount_Including_VAT
        };

        private async Task<string?> DescribeVehicleAsync(string? vin)
        {
            if (string.IsNullOrWhiteSpace(vin))
            {
                return null;
            }

            return await _context.Vehicles
                .Where(v => v.VIN == vin)
                .Select(v => v.Search_Description)
                .FirstOrDefaultAsync();
        }

        // Each of these header fields is a type-ahead over a lookup table, so the posted
        // value is checked and normalised to the code as that table spells it; an unknown one
        // lands in ModelState and the card comes back with the error next to the field.
        private async Task ValidateLookupFieldsAsync(ServiceHeaderCardViewModel vm)
        {
            vm.Customer_No = await this.ResolveOrInvalidAsync(vm.Customer_No, nameof(vm.Customer_No), "Customer");

            vm.VIN = await this.ResolveOrInvalidAsync(vm.VIN, nameof(vm.VIN), "Vehicle");

            vm.Payment_Terms_Code = await this.ResolveOrInvalidAsync(vm.Payment_Terms_Code, nameof(vm.Payment_Terms_Code), "PaymentTerm");

            vm.Payment_Method_Code = await this.ResolveOrInvalidAsync(vm.Payment_Method_Code, nameof(vm.Payment_Method_Code), "PaymentMethod");

            vm.Location_Code = await this.ResolveOrInvalidAsync(vm.Location_Code, nameof(vm.Location_Code), "Location");

            vm.General_Group_Code = await this.ResolveOrInvalidAsync(vm.General_Group_Code, nameof(vm.General_Group_Code), "GeneralGroup");

            vm.VAT_Group_Code = await this.ResolveOrInvalidAsync(vm.VAT_Group_Code, nameof(vm.VAT_Group_Code), "VatGroup");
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
            var header = await _context.ServiceHeaders
                .FirstOrDefaultAsync(h => h.Document_Type == documentType && h.Document_No == documentNo);

            if (header == null)
            {
                return;
            }

            var lines = await _context.ServiceLines
                .Where(l => l.Document_Type == documentType && l.Document_No == documentNo)
                .Select(l => new { l.Line_Amount, l.VAT_Percent, l.Amount_Including_VAT })
                .ToListAsync();

            header.Amount = lines.Sum(l => l.Line_Amount ?? 0m);
            header.Amount_Including_VAT = lines.Sum(l =>
                l.Amount_Including_VAT ?? (l.Line_Amount ?? 0m) * (1 + (l.VAT_Percent ?? 0m) / 100m));

            await _context.SaveChangesAsync();
        }

        /// <summary>
        /// Only the locations the user may work with: a line cannot be moved to a warehouse
        /// they have no business in. The header's own location is kept in the list even if it
        /// is not theirs, so an existing document still shows where it belongs.
        /// </summary>
    }
}
