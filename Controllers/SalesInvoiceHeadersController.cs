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
    public class SalesInvoiceHeadersController : Controller
    {
        // The document types a new Sales document can be created as - i.e. the ones that
        // have a No. Series behind them. Document_Type itself is never shown on the card
        // (it comes from the route and travels in a hidden field), so this list is what
        // the Index page offers in its "New ..." buttons.
        private static readonly string[] DocumentTypes = { "Quote", "Order", "Invoice", "Credit Memo" };

        private readonly CardisDbContext _context;
        private readonly NumberSeriesService _numberSeriesService;
        private readonly SalesInvoicePostingService _postingService;
        private readonly ICurrentUserService _currentUser;

        public SalesInvoiceHeadersController(
            CardisDbContext context, NumberSeriesService numberSeriesService, SalesInvoicePostingService postingService,
            ICurrentUserService currentUser)
        {
            _context = context;
            _numberSeriesService = numberSeriesService;
            _postingService = postingService;
            _currentUser = currentUser;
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
                Location_Code = locationCode
            };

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

            vm.Lines = await _context.SalesInvoiceLines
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
                    Line_Amount = l.Line_Amount,
                    VAT_Percent = l.VAT_Percent,
                    Amount_Including_VAT = l.Amount_Including_VAT
                })
                .ToListAsync();

            await PopulateCustomerListAsync(header.Customer_No);
            await PopulateGeneralGroupListAsync(header.General_Group_Code);
            await PopulateVatGroupListAsync(header.VAT_Group_Code);
            await PopulateProductGroupListAsync();
            await PopulateItemListAsync();
            await PopulateVehicleListAsync();
            await PopulateLaborListAsync();
            await PopulateAccountListAsync();
            await PopulateLocationListAsync(header.Location_Code);
            await PopulatePaymentTermListAsync(header.Payment_Terms_Code);
            await PopulatePaymentMethodListAsync(header.Payment_Method_Code);

            return View(vm);
        }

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
                await PopulateCustomerListAsync(vm.Customer_No);
                await PopulateGeneralGroupListAsync(vm.General_Group_Code);
                await PopulateVatGroupListAsync(vm.VAT_Group_Code);
                await PopulateProductGroupListAsync();
                await PopulateItemListAsync();
                await PopulateVehicleListAsync();
                await PopulateLaborListAsync();
                await PopulateAccountListAsync();
                await PopulateLocationListAsync(vm.Location_Code);
                await PopulatePaymentTermListAsync(vm.Payment_Terms_Code);
                await PopulatePaymentMethodListAsync(vm.Payment_Method_Code);

                return View(vm);
            }

            if (existing.Status == "Converted")
            {
                TempData["PostError"] = "Order byl již zkonvertován na Invoice a nelze dále upravovat.";
                return RedirectToAction("Card", new { documentType = existing.Document_Type, no = existing.Document_No });
            }

            ApplyHeaderEdits(existing, vm);

            await _context.SaveChangesAsync();

            return RedirectToAction("Card", new { documentType = existing.Document_Type, no = existing.Document_No });
        }

        private static void ApplyHeaderEdits(SalesInvoiceHeader existing, SalesInvoiceHeaderCardViewModel vm)
        {
            existing.Posting_Date = vm.Posting_Date;
            existing.Document_Date = vm.Document_Date;
            existing.Due_Date = vm.Due_Date;
            existing.Promised_Delivery_Date = vm.Promised_Delivery_Date;
            existing.Customer_No = vm.Customer_No;
            existing.Sell_to_Customer_Name = vm.Sell_to_Customer_Name;
            existing.General_Group_Code = vm.General_Group_Code;
            existing.VAT_Group_Code = vm.VAT_Group_Code;
            existing.Currency_Code = vm.Currency_Code;
            existing.Payment_Terms_Code = vm.Payment_Terms_Code;
            existing.Payment_Method_Code = vm.Payment_Method_Code;
            // Location_Code is deliberately not copied: the location is decided when the
            // document is created, because the number it was given came from it.
            existing.Status = vm.Status ?? existing.Status;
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
                return NotFound(new { saved = false, message = "Doklad nebyl nalezen." });
            }

            if (existing.Status == "Converted")
            {
                return Conflict(new
                {
                    saved = false,
                    message = "Doklad byl zkonvertován a nelze ho dále upravovat."
                });
            }

            await ValidateLookupFieldsAsync(vm);

            if (!ModelState.IsValid)
            {
                var errors = ModelState
                    .Where(entry => entry.Value != null && entry.Value.Errors.Count > 0)
                    .ToDictionary(
                        entry => entry.Key,
                        entry => string.Join(" ", entry.Value!.Errors.Select(error => error.ErrorMessage)));

                return BadRequest(new { saved = false, message = "Chyba při ukládání", errors });
            }

            ApplyHeaderEdits(existing, vm);

            await _context.SaveChangesAsync();

            // What the server owns goes back to the card: the totals computed from the lines,
            // and the lookup codes as they were normalized (a code typed in the wrong case or
            // picked by description snaps back to the stored one).
            return Json(new
            {
                saved = true,
                fields = new Dictionary<string, string?>
                {
                    ["Amount"] = existing.Amount?.ToString(),
                    ["Amount_Including_VAT"] = existing.Amount_Including_VAT?.ToString(),
                    ["Customer_No"] = existing.Customer_No,
                    ["General_Group_Code"] = existing.General_Group_Code,
                    ["VAT_Group_Code"] = existing.VAT_Group_Code,
                    ["Payment_Terms_Code"] = existing.Payment_Terms_Code,
                    ["Payment_Method_Code"] = existing.Payment_Method_Code,
                    ["Location_Code"] = existing.Location_Code,
                    ["Status"] = existing.Status
                }
            });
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
        [HasDocumentPermission("Sales", "Post")]
        public async Task<IActionResult> ConvertToInvoice(string documentType, string no)
        {
            var order = await _context.SalesInvoiceHeaders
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

            var lines = await _context.SalesInvoiceLines
                .Where(l => l.Document_Type == documentType && l.Document_No == no)
                .OrderBy(l => l.Line_No)
                .ToListAsync();

            if (lines.Count == 0)
            {
                TempData["PostError"] = "Order nemá žádné řádky.";
                return RedirectToAction("Card", new { documentType, no });
            }

            // The invoice is made where the order was, so it draws from that location's series.
            var (invoiceNo, invoiceError) = await _numberSeriesService.GetNextNoAsync(
                NoSeriesRegisters.SalesInvoice, order.Branch_ID, order.Location_Code);

            if (string.IsNullOrEmpty(invoiceNo))
            {
                TempData["PostError"] = "Nepodařilo se přidělit číslo dokladu (No. Series pro Sales Invoice není nastavena).";
                return RedirectToAction("Card", new { documentType, no });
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
                    _context.SalesInvoiceLines.Add(new SalesInvoiceLine
                    {
                        Document_Type = "Invoice",
                        Document_No = invoiceNo,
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
        public async Task<IActionResult> AddLine(string documentType, string no, string? type, string? itemNo, string? description, string? locationCode, string? productGroupCode, decimal? quantity, decimal? unitPrice)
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
                return RedirectToAction("Card", new { documentType, no });
            }

            // No. is typed into a type-ahead field, so what arrives here is whatever the user
            // wrote - it has to be checked against the lookup table and normalised to the
            // code as that table spells it.
            var (isKnownNo, resolvedNo) = await ResolveLineNoAsync(type, itemNo);

            if (!isKnownNo)
            {
                TempData["PostError"] = $"'{itemNo}' není v číselníku {type} - vyberte hodnotu z nabídky.";
                return RedirectToAction("Card", new { documentType, no });
            }

            var (isKnownLocation, resolvedLocationCode) = await LookupFields.ResolveAsync(locationCode,
                t => _context.Locations.Where(l => l.Code == t).Select(l => l.Code).FirstOrDefaultAsync());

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

            var (isKnownProductGroup, resolvedPostedProductGroupCode) = await LookupFields.ResolveAsync(productGroupCode,
                t => _context.ProductGroups.Where(g => g.Code == t).Select(g => g.Code).FirstOrDefaultAsync());

            if (!isKnownProductGroup)
            {
                TempData["PostError"] = $"'{productGroupCode}' není v číselníku Product Group - vyberte hodnotu z nabídky.";
                return RedirectToAction("Card", new { documentType, no });
            }

            productGroupCode = resolvedPostedProductGroupCode;

            var lastLineNo = await _context.SalesInvoiceLines
                .Where(l => l.Document_Type == documentType && l.Document_No == no)
                .Select(l => (int?)l.Line_No)
                .MaxAsync() ?? 0;

            var (resolvedDescription, resolvedProductGroupCode, vatGroupCode, resolvedUnitOfMeasure) = await ResolveLineMasterDataAsync(type, resolvedNo);

            var vatPercent = await ResolveVatPercentAsync(header.General_Group_Code, vatGroupCode);

            var lineAmount = quantity.HasValue && unitPrice.HasValue ? quantity * unitPrice : null;

            _context.SalesInvoiceLines.Add(new SalesInvoiceLine
            {
                Document_Type = documentType,
                Document_No = no,
                Line_No = lastLineNo + 10000,
                Type = type,
                No_ = resolvedNo,
                Location_Code = locationCode,
                Description = string.IsNullOrWhiteSpace(description) ? resolvedDescription : description,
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
        [HasDocumentPermission("Sales", "Delete")]
        public async Task<IActionResult> DeleteLine(string documentType, string no, int lineNo)
        {
            var header = await _context.SalesInvoiceHeaders
                .FirstOrDefaultAsync(h => h.Document_Type == documentType && h.Document_No == no);

            if (header?.Status == "Converted")
            {
                TempData["PostError"] = "Order byl již zkonvertován na Invoice a nelze dále upravovat.";
                return RedirectToAction("Card", new { documentType, no });
            }

            var line = await _context.SalesInvoiceLines.FirstOrDefaultAsync(l =>
                l.Document_Type == documentType && l.Document_No == no && l.Line_No == lineNo);

            if (line != null)
            {
                _context.SalesInvoiceLines.Remove(line);
                await _context.SaveChangesAsync();
                await RecalculateHeaderTotalsAsync(documentType, no);
            }

            return RedirectToAction("Card", new { documentType, no });
        }

        // Each of these header fields is a type-ahead over a lookup table, so the posted
        // value is checked and normalised to the code as that table spells it; an unknown one
        // lands in ModelState and the card comes back with the error next to the field.
        private async Task ValidateLookupFieldsAsync(SalesInvoiceHeaderCardViewModel vm)
        {
            vm.Customer_No = await this.ResolveOrInvalidAsync(vm.Customer_No, nameof(vm.Customer_No),
                t => _context.Customers.Where(c => c.CustomerNo == t).Select(c => c.CustomerNo).FirstOrDefaultAsync());

            vm.Payment_Terms_Code = await this.ResolveOrInvalidAsync(vm.Payment_Terms_Code, nameof(vm.Payment_Terms_Code),
                t => _context.PaymentTerms.Where(p => p.Code == t).Select(p => p.Code).FirstOrDefaultAsync());

            vm.Payment_Method_Code = await this.ResolveOrInvalidAsync(vm.Payment_Method_Code, nameof(vm.Payment_Method_Code),
                t => _context.PaymentMethods.Where(p => p.Code == t).Select(p => p.Code).FirstOrDefaultAsync());

            vm.Location_Code = await this.ResolveOrInvalidAsync(vm.Location_Code, nameof(vm.Location_Code),
                t => _context.Locations.Where(l => l.Code == t).Select(l => l.Code).FirstOrDefaultAsync());

            vm.General_Group_Code = await this.ResolveOrInvalidAsync(vm.General_Group_Code, nameof(vm.General_Group_Code),
                t => _context.GeneralGroups.Where(g => g.Code == t).Select(g => g.Code).FirstOrDefaultAsync());

            vm.VAT_Group_Code = await this.ResolveOrInvalidAsync(vm.VAT_Group_Code, nameof(vm.VAT_Group_Code),
                t => _context.VatGroups.Where(g => g.Code == t).Select(g => g.Code).FirstOrDefaultAsync());
        }

        // Looks the typed No. up in the lookup table that belongs to the line's Type and
        // gives back the code as that table spells it, so a lowercase or differently cased
        // entry still ends up stored canonically. IsKnown is false only when something was
        // typed and no such record exists; an empty No. stays empty, and a Type without a
        // lookup (Comment) keeps whatever was typed.
        private async Task<(bool IsKnown, string? Code)> ResolveLineNoAsync(string? type, string? typedNo)
        {
            if (string.IsNullOrWhiteSpace(typedNo))
            {
                return (true, null);
            }

            switch (type)
            {
                case "Item":
                    var itemCode = await _context.Items
                        .Where(i => i.Code == typedNo)
                        .Select(i => i.Code)
                        .FirstOrDefaultAsync();
                    return (itemCode != null, itemCode);

                case "Vehicle":
                    var vin = await _context.Vehicles
                        .Where(v => v.VIN == typedNo)
                        .Select(v => v.VIN)
                        .FirstOrDefaultAsync();
                    return (vin != null, vin);

                case "Account":
                    var accountNo = await _context.ChartOfAccounts
                        .Where(a => a.Account_No == typedNo)
                        .Select(a => a.Account_No)
                        .FirstOrDefaultAsync();
                    return (accountNo != null, accountNo);

                case "Labor":
                    var laborCode = await _context.Labors
                        .Where(l => l.Code == typedNo)
                        .Select(l => l.Code)
                        .FirstOrDefaultAsync();
                    return (laborCode != null, laborCode);

                default:
                    return (true, typedNo);
            }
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

        private async Task PopulatePaymentTermListAsync(string? selectedCode)
        {
            var terms = await _context.PaymentTerms
                .OrderBy(t => t.Code)
                .Select(t => new { t.Code, t.Description })
                .ToListAsync();

            ViewBag.PaymentTermList = new SelectList(terms, "Code", "Description", selectedCode);
        }

        private async Task PopulatePaymentMethodListAsync(string? selectedCode)
        {
            var methods = await _context.PaymentMethods
                .OrderBy(m => m.Code)
                .Select(m => new { m.Code, m.Description })
                .ToListAsync();

            ViewBag.PaymentMethodList = new SelectList(methods, "Code", "Description", selectedCode);
        }

        private async Task PopulateCustomerListAsync(string? selectedNo)
        {
            var customers = await _context.Customers
                .OrderBy(c => c.CustomerNo)
                .Select(c => new { c.CustomerNo, c.Name })
                .ToListAsync();

            ViewBag.CustomerList = new SelectList(customers, "CustomerNo", "Name", selectedNo);
        }

        private async Task PopulateGeneralGroupListAsync(string? selectedCode)
        {
            var groups = await _context.GeneralGroups
                .OrderBy(g => g.Code)
                .Select(g => new { g.Code, g.Description })
                .ToListAsync();

            ViewBag.GeneralGroupList = new SelectList(groups, "Code", "Description", selectedCode);
        }

        private async Task PopulateVatGroupListAsync(string? selectedCode)
        {
            var groups = await _context.VatGroups
                .OrderBy(g => g.Code)
                .Select(g => new { g.Code, g.Description })
                .ToListAsync();

            ViewBag.VatGroupList = new SelectList(groups, "Code", "Description", selectedCode);
        }

        private async Task PopulateProductGroupListAsync()
        {
            var groups = await _context.ProductGroups
                .OrderBy(g => g.Code)
                .Select(g => new { g.Code, g.Description })
                .ToListAsync();

            ViewBag.ProductGroupList = new SelectList(groups, "Code", "Description");
        }

        private async Task PopulateItemListAsync()
        {
            var items = await _context.Items
                .Where(i => i.Blocked != true)
                .OrderBy(i => i.Code)
                .Select(i => new { i.Code, i.Description })
                .ToListAsync();

            ViewBag.ItemList = new SelectList(items, "Code", "Description");
        }

        private async Task PopulateVehicleListAsync()
        {
            var vehicles = await _context.Vehicles
                .OrderBy(v => v.VIN)
                .Select(v => new { v.VIN, v.Search_Description })
                .ToListAsync();

            ViewBag.VehicleList = new SelectList(vehicles, "VIN", "Search_Description");
        }

        private async Task PopulateLaborListAsync()
        {
            var labor = await _context.Labors
                .OrderBy(l => l.Code)
                .Select(l => new { l.Code, l.Description })
                .ToListAsync();

            ViewBag.LaborList = new SelectList(labor, "Code", "Description");
        }

        private async Task PopulateAccountListAsync()
        {
            var accounts = await _context.ChartOfAccounts
                .OrderBy(a => a.Account_No)
                .Select(a => new { a.Account_No, a.Description })
                .ToListAsync();

            ViewBag.AccountList = new SelectList(accounts, "Account_No", "Description");
        }

        /// <summary>
        /// Only the locations the user may work with: a line cannot be moved to a warehouse
        /// they have no business in. The header's own location is kept in the list even if it
        /// is not theirs, so an existing document still shows where it belongs.
        /// </summary>
        private async Task PopulateLocationListAsync(string? selectedCode)
        {
            var allowed = _currentUser.GetLocationCodes().ToList();

            var locations = await _context.Locations
                .Where(l => allowed.Contains(l.Code) || l.Code == selectedCode)
                .OrderBy(l => l.Code)
                .Select(l => new { l.Code, l.Description })
                .ToListAsync();

            ViewBag.LocationList = new SelectList(locations, "Code", "Description", selectedCode);
        }
    }
}
