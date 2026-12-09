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
    public class PurchaseHeadersController : Controller
    {
        // The document types a new Purchase document can be created as - i.e. the ones that
        // have a No. Series behind them. Document_Type itself is never shown on the card
        // (it comes from the route and travels in a hidden field), so this list is what
        // the Index page offers in its "New ..." buttons.
        private static readonly string[] DocumentTypes = { "Quote", "Order", "Invoice", "Credit Memo" };

        private readonly CardisDbContext _context;
        private readonly NumberSeriesService _numberSeriesService;
        private readonly PurchaseInvoicePostingService _postingService;
        private readonly PurchaseReceiptPostingService _receiptPostingService;
        private readonly ICurrentUserService _currentUser;

        public PurchaseHeadersController(
            
            CardisDbContext context,
            NumberSeriesService numberSeriesService,
            PurchaseInvoicePostingService postingService,
            PurchaseReceiptPostingService receiptPostingService,
            ICurrentUserService currentUser)
        {
            _context = context;
            _numberSeriesService = numberSeriesService;
            _postingService = postingService;
            _receiptPostingService = receiptPostingService;
            _currentUser = currentUser;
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

            await PopulateVendorListAsync(header.Buy_from_Vendor_No, "BuyFromVendorList");
            await PopulateVendorListAsync(header.Pay_to_Vendor_No, "PayToVendorList");
            await PopulatePaymentTermListAsync(header.Payment_Terms_Code);
            await PopulatePaymentMethodListAsync(header.Payment_Method_Code);
            await PopulateLocationListAsync(header.Location_Code);
            await PopulateItemListAsync();
            await PopulateModelListAsync();
            await PopulateAccountListAsync();
            await PopulateGeneralGroupListAsync(header.General_Group_Code);
            await PopulateVatGroupListAsync(header.VAT_Group_Code);
            await PopulateProductGroupListAsync();

            return View(vm);
        }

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
                await PopulateVendorListAsync(vm.Buy_from_Vendor_No, "BuyFromVendorList");
                await PopulateVendorListAsync(vm.Pay_to_Vendor_No, "PayToVendorList");
                await PopulatePaymentTermListAsync(vm.Payment_Terms_Code);
                await PopulatePaymentMethodListAsync(vm.Payment_Method_Code);
                await PopulateLocationListAsync(vm.Location_Code);
                await PopulateItemListAsync();
                await PopulateModelListAsync();
                await PopulateAccountListAsync();
                await PopulateGeneralGroupListAsync(vm.General_Group_Code);
                await PopulateVatGroupListAsync(vm.VAT_Group_Code);
                await PopulateProductGroupListAsync();

                return View(vm);
            }

            if (existing.Status == "Converted")
            {
                TempData["PostError"] = "Order byl již zkonvertován na Invoice a nelze dále upravovat.";
                return RedirectToAction("Card", new { documentType = existing.Document_Type, no = existing.No_ });
            }

            var header = existing;

            header.Buy_from_Vendor_No = vm.Buy_from_Vendor_No;
            header.Buy_from_Vendor_Name = vm.Buy_from_Vendor_Name;
            header.Pay_to_Vendor_No = vm.Pay_to_Vendor_No;
            header.Posting_Date = vm.Posting_Date;
            header.Document_Date = vm.Document_Date;
            header.Due_Date = vm.Due_Date;
            header.Expected_Receipt_Date = vm.Expected_Receipt_Date;
            header.Vendor_Invoice_No = vm.Vendor_Invoice_No;
            header.Currency_Code = vm.Currency_Code;
            header.Payment_Terms_Code = vm.Payment_Terms_Code;
            header.Payment_Method_Code = vm.Payment_Method_Code;
            // Location_Code is deliberately not copied: the location is decided when the
            // document is created, because the number it was given came from it.
            header.Status = vm.Status;
            header.General_Group_Code = vm.General_Group_Code;
            header.VAT_Group_Code = vm.VAT_Group_Code;

            await _context.SaveChangesAsync();

            return RedirectToAction("Card", new { documentType = header.Document_Type, no = header.No_ });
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
                    Qty_to_Receive = outstanding > 0m ? outstanding : 0m
                });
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
                TempData["PostError"] = "Není zadán žádný řádek k příjmu.";
                return RedirectToAction("Receive", new { no });
            }

            var result = await _receiptPostingService.ReceiveAsync(no, postingDate, vendorShipmentNo, requested);

            if (!result.Success)
            {
                TempData["PostError"] = result.ErrorMessage;
                return RedirectToAction("Receive", new { no });
            }

            TempData["PostSuccess"] = $"Příjem {result.ReceiptNo} byl zaúčtován, zboží je na skladě.";
            return RedirectToAction("Card", "PurchaseReceipts", new { no = result.ReceiptNo });
        }

        /// <summary>
        /// The "Načíst řádky příjmů" picker for an invoice: this vendor's received-but-unbilled
        /// receipt lines, plus the order lines that are never received (Account) and so are
        /// invoiced straight off the order.
        /// </summary>
        [HasPermission(Permissions.PurchaseReceiptView)]
        public async Task<IActionResult> ReceiptLines(string no)
        {
            var invoice = await _context.PurchaseHeaders
                .FirstOrDefaultAsync(h => h.Document_Type == "Invoice" && h.No_ == no);

            if (invoice == null)
            {
                return NotFound();
            }

            if (string.IsNullOrWhiteSpace(invoice.Buy_from_Vendor_No))
            {
                TempData["PostError"] = "Na faktuře není vyplněný Buy-from Vendor, podle kterého se příjmy vybírají.";
                return RedirectToAction("Card", new { documentType = "Invoice", no });
            }

            var vm = await BuildReceiptLinesViewModelAsync(invoice);

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.PurchaseReceiptPost)]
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

                var open = (receiptLine.Quantity ?? 0m) - receiptLine.Quantity_Invoiced;
                var quantity = quantities.Length > index ? quantities[index] ?? open : open;

                if (quantity <= 0m)
                {
                    continue;
                }

                if (quantity > open)
                {
                    TempData["PostError"] =
                        $"Příjem {receiptNo}/{receiptLineNo}: nevyfakturováno zůstává {open}, nelze načíst {quantity}.";
                    return RedirectToAction("ReceiptLines", new { no });
                }

                var unitCost = (costs.Length > index ? costs[index] : null) ?? receiptLine.Direct_Unit_Cost ?? 0m;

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

        private async Task<PurchaseInvoiceReceiptLinesViewModel> BuildReceiptLinesViewModelAsync(PurchaseHeader invoice)
        {
            var vendorNo = invoice.Buy_from_Vendor_No;

            var vm = new PurchaseInvoiceReceiptLinesViewModel
            {
                Invoice_No = invoice.No_,
                Buy_from_Vendor_No = vendorNo,
                Buy_from_Vendor_Name = invoice.Buy_from_Vendor_Name
            };

            var openReceiptLines = await (
                from receiptLine in _context.PurchaseReceiptLines
                join receiptHeader in _context.PurchaseReceiptHeaders
                    on receiptLine.Receipt_No equals receiptHeader.Receipt_No
                where receiptHeader.Buy_from_Vendor_No == vendorNo
                      && (receiptLine.Quantity ?? 0m) - receiptLine.Quantity_Invoiced > 0m
                orderby receiptLine.Receipt_No, receiptLine.Line_No
                select new OpenReceiptLineViewModel
                {
                    Receipt_No = receiptLine.Receipt_No,
                    Line_No = receiptLine.Line_No,
                    Posting_Date = receiptHeader.Posting_Date,
                    Vendor_Shipment_No = receiptHeader.Vendor_Shipment_No,
                    Order_No = receiptLine.Order_No,
                    Order_Line_No = receiptLine.Order_Line_No,
                    No_ = receiptLine.No_,
                    Description = receiptLine.Description,
                    Unit_of_Measure = receiptLine.Unit_of_Measure,
                    Location_Code = receiptLine.Location_Code,
                    Quantity = receiptLine.Quantity,
                    Quantity_Invoiced = receiptLine.Quantity_Invoiced,
                    Open_Quantity = (receiptLine.Quantity ?? 0m) - receiptLine.Quantity_Invoiced,
                    Direct_Unit_Cost = receiptLine.Direct_Unit_Cost
                }).ToListAsync();

            vm.ReceiptLines = openReceiptLines;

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

            vm.DirectOrderLines = directOrderLines;

            return vm;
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

            var (resolvedDescription, resolvedProductGroupCode, vatGroupCode, resolvedUnitOfMeasure, _) = await ResolvePurchaseLineMasterDataAsync(type, resolvedNo);

            var vatPercent = await ResolveVatPercentAsync(header.General_Group_Code, vatGroupCode);

            var amount = quantity.HasValue && directUnitCost.HasValue ? quantity * directUnitCost : null;

            _context.PurchaseLines.Add(new PurchaseLine
            {
                Document_Type = documentType,
                Document_No = no,
                Line_No = lastLineNo + 10000,
                Type = type,
                No_ = resolvedNo,
                Description = string.IsNullOrWhiteSpace(description) ? resolvedDescription : description,
                Location_Code = locationCode,
                Product_Group_Code = string.IsNullOrWhiteSpace(productGroupCode) ? resolvedProductGroupCode : productGroupCode,
                VAT_Prod_Posting_Group = vatGroupCode,
                Unit_of_Measure = resolvedUnitOfMeasure,
                Quantity = quantity,
                Direct_Unit_Cost = directUnitCost,
                Expected_Receipt_Date = header.Expected_Receipt_Date,
                Amount = amount,
                VAT_Percent = vatPercent,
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
            var header = await _context.PurchaseHeaders
                .FirstOrDefaultAsync(h => h.Document_Type == documentType && h.No_ == no);

            if (header?.Status == "Converted")
            {
                TempData["PostError"] = "Order byl již zkonvertován na Invoice a nelze dále upravovat.";
                return RedirectToAction("Card", new { documentType, no });
            }

            var line = await _context.PurchaseLines.FirstOrDefaultAsync(pl =>
                pl.Document_Type == documentType && pl.Document_No == no && pl.Line_No == lineNo);

            // Deleting a line that has already been received would strand the receipt archive
            // and the stock it created.
            if (line != null && (line.Quantity_Received ?? 0m) > 0m)
            {
                TempData["PostError"] =
                    $"Řádek {lineNo} už byl přijat ({line.Quantity_Received}) a nelze ho smazat.";
                return RedirectToAction("Card", new { documentType, no });
            }

            if (line != null)
            {
                _context.PurchaseLines.Remove(line);
                await _context.SaveChangesAsync();
                await RecalculateHeaderTotalsAsync(documentType, no);
            }

            return RedirectToAction("Card", new { documentType, no });
        }

        // Each of these header fields is a type-ahead over a lookup table, so the posted
        // value is checked and normalised to the code as that table spells it; an unknown one
        // lands in ModelState and the card comes back with the error next to the field.
        private async Task ValidateLookupFieldsAsync(PurchaseHeaderCardViewModel vm)
        {
            vm.Buy_from_Vendor_No = await this.ResolveOrInvalidAsync(vm.Buy_from_Vendor_No, nameof(vm.Buy_from_Vendor_No),
                t => _context.Vendors.Where(v => v.No_ == t).Select(v => v.No_).FirstOrDefaultAsync());

            vm.Pay_to_Vendor_No = await this.ResolveOrInvalidAsync(vm.Pay_to_Vendor_No, nameof(vm.Pay_to_Vendor_No),
                t => _context.Vendors.Where(v => v.No_ == t).Select(v => v.No_).FirstOrDefaultAsync());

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
        // lookup keeps whatever was typed.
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

                case "Model":
                    var modelCode = await _context.VehicleModels
                        .Where(m => m.Code == typedNo)
                        .Select(m => m.Code)
                        .FirstOrDefaultAsync();
                    return (modelCode != null, modelCode);

                case "Account":
                    var accountNo = await _context.ChartOfAccounts
                        .Where(a => a.Account_No == typedNo)
                        .Select(a => a.Account_No)
                        .FirstOrDefaultAsync();
                    return (accountNo != null, accountNo);

                default:
                    return (true, typedNo);
            }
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

        private async Task PopulateVendorListAsync(string? selectedNo, string viewBagKey)
        {
            var vendors = await _context.Vendors
                .OrderBy(v => v.No_)
                .Select(v => new { v.No_, v.Name })
                .ToListAsync();

            ViewData[viewBagKey] = new SelectList(vendors, "No_", "Name", selectedNo);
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

        private async Task PopulateItemListAsync()
        {
            var items = await _context.Items
                .Where(i => i.Blocked != true)
                .OrderBy(i => i.Code)
                .Select(i => new { i.Code, i.Description })
                .ToListAsync();

            ViewBag.ItemList = new SelectList(items, "Code", "Description");
        }

        private async Task PopulateModelListAsync()
        {
            var models = await _context.VehicleModels
                .OrderBy(m => m.Code)
                .Select(m => new { m.Code, m.Description })
                .ToListAsync();

            ViewBag.ModelList = new SelectList(models, "Code", "Description");
        }

        private async Task PopulateAccountListAsync()
        {
            var accounts = await _context.ChartOfAccounts
                .OrderBy(a => a.Account_No)
                .Select(a => new { a.Account_No, a.Description })
                .ToListAsync();

            ViewBag.AccountList = new SelectList(accounts, "Account_No", "Description");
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
    }
}
