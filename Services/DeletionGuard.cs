using CARDIS.Data;
using CARDIS.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using System.Data;
using System.Text;
using System.Text.RegularExpressions;

namespace CARDIS.Services
{
    /// <summary>The record kinds the guard knows - the keys of its registry.</summary>
    public static class DeletionEntities
    {
        public const string Customer = "Customer";
        public const string Vendor = "Vendor";
        public const string Item = "Item";
        public const string Vehicle = "Vehicle";
        public const string Make = "Make";
    }

    /// <summary>Sales, Purchase or Service - which family of documents a card belongs to.</summary>
    public static class DeletionModules
    {
        public const string Sales = "Sales";
        public const string Purchase = "Purchase";
        public const string Service = "Service";
    }

    /// <summary>
    /// One place a record turned out to be used, and a few of the records using it. The count
    /// is the whole truth; the samples are only enough to recognise where to look.
    /// </summary>
    public sealed record DeletionUsage(string Label, int Count, IReadOnlyList<string> Samples)
    {
        public string Describe()
        {
            var shown = string.Join(", ", Samples);
            var more = Count - Samples.Count;

            var tail = more switch
            {
                <= 0 => "",
                1 => " +1 další",
                _ => $" +{more} dalších"
            };

            return $"Použito {Label} ({Count}): {shown}{tail}.";
        }
    }

    /// <summary>
    /// The answer to "may this go?", in the words the user will read. The card asks it before
    /// drawing the button; the delete asks it again inside its own transaction, so a post sent
    /// by hand meets the same rules.
    /// </summary>
    public sealed class DeletionVerdict
    {
        private DeletionVerdict(
            bool canDelete, IReadOnlyList<string> reasons, string? subject, bool offerBlocking,
            bool targetMissing = false)
        {
            CanDelete = canDelete;
            Reasons = reasons;
            Subject = subject;
            OfferBlocking = offerBlocking;
            TargetMissing = targetMissing;
        }

        public bool CanDelete { get; }

        /// <summary>Why not, one sentence each. Empty when it may go.</summary>
        public IReadOnlyList<string> Reasons { get; }

        /// <summary>What the refusal is about, e.g. "Zákazníka C00012". Null for a plain refusal.</summary>
        public string? Subject { get; }

        /// <summary>
        /// A card in use is not a mistake to undo but a record to retire: the message offers
        /// the Blocked flag instead of deletion.
        /// </summary>
        public bool OfferBlocking { get; }

        /// <summary>
        /// The line a reservation stood in the way of, when that is what the refusal is about.
        /// The sales order card uses it to offer the window that cancels the reservation.
        /// </summary>
        public int? ReservationLineNo { get; set; }

        /// <summary>
        /// The record is not there any more - somebody else deleted it first. The caller sends
        /// the user to the list rather than back to a card that would answer 404.
        /// </summary>
        public bool TargetMissing { get; }

        public static DeletionVerdict Allowed() =>
            new(true, Array.Empty<string>(), null, false);

        public static DeletionVerdict Refused(string reason) =>
            new(false, new[] { reason }, null, false);

        /// <summary>Refused because the record is already gone.</summary>
        public static DeletionVerdict Gone(string reason) =>
            new(false, new[] { reason }, null, false, targetMissing: true);

        public static DeletionVerdict Refused(
            string subject, IReadOnlyList<string> reasons, bool offerBlocking = false) =>
            new(false, reasons, subject, offerBlocking);

        /// <summary>The whole refusal as one string, or null when nothing stands in the way.</summary>
        public string? Message
        {
            get
            {
                if (CanDelete)
                {
                    return null;
                }

                var text = new StringBuilder();

                if (!string.IsNullOrEmpty(Subject))
                {
                    text.Append(Subject).Append(" nelze smazat. ");
                }

                text.Append(string.Join(" ", Reasons));

                if (OfferBlocking)
                {
                    text.Append(" Místo smazání záznam zablokujte (pole Blocked na kartě).");
                }

                return text.ToString().Trim();
            }
        }
    }

    /// <summary>What happened when the deletion was actually attempted.</summary>
    public sealed class DeletionOutcome
    {
        private DeletionOutcome(
            bool success, string message, int? reservationLineNo, bool targetMissing)
        {
            Success = success;
            Message = message;
            ReservationLineNo = reservationLineNo;
            TargetMissing = targetMissing;
        }

        public bool Success { get; }

        public string Message { get; }

        /// <summary>See <see cref="DeletionVerdict.ReservationLineNo"/>.</summary>
        public int? ReservationLineNo { get; }

        /// <summary>See <see cref="DeletionVerdict.TargetMissing"/>.</summary>
        public bool TargetMissing { get; }

        public static DeletionOutcome Ok(string message) => new(true, message, null, false);

        public static DeletionOutcome Fail(
            string message, int? reservationLineNo = null, bool targetMissing = false) =>
            new(false, message, reservationLineNo, targetMissing);

        /// <summary>Refused by a verdict, carrying whatever that verdict knows.</summary>
        public static DeletionOutcome Fail(DeletionVerdict verdict) =>
            new(false, verdict.Message!, verdict.ReservationLineNo, verdict.TargetMissing);
    }

    public interface IDeletionGuard
    {
        /// <summary>
        /// May this card go? Asked by the card before it draws the button, so the button and
        /// the refusal say the same thing. Takes no locks.
        /// </summary>
        Task<DeletionVerdict> CheckRecordAsync(string entityType, string key);

        /// <summary>
        /// Checks again under lock, deletes the card with whatever belongs to it alone, and
        /// writes the deletion log - all in one transaction.
        /// </summary>
        Task<DeletionOutcome> DeleteRecordAsync(string entityType, string key);

        Task<DeletionVerdict> CheckDocumentAsync(string module, string documentType, string no);

        Task<DeletionOutcome> DeleteDocumentAsync(string module, string documentType, string no);

        Task<DeletionVerdict> CheckLineAsync(string module, string documentType, string no, int lineNo);

        Task<DeletionOutcome> DeleteLineAsync(string module, string documentType, string no, int lineNo);
    }

    /// <summary>
    /// The one place that answers "may this be deleted, and why not".
    ///
    /// There are no foreign keys in this database by project convention, so nothing stops a
    /// delete from leaving a document pointing at a customer who is gone. This service is what
    /// stops it, and it is deliberately the only thing that does: a card or a document card
    /// asks it before drawing the button and the action asks it again inside the transaction
    /// that deletes, so a post written by hand cannot get past the rules the button obeys.
    ///
    /// For a card the rules are a registry: per record kind, the places it can be used
    /// (a table and a column), what to show from each (SO00012, a VIN, an entry number), and
    /// whether the card carries a Blocked flag that could retire it instead.
    ///
    /// For a document and its lines the rules are the quantities already shipped, received or
    /// invoiced, and the promises - open reservations - made from or to its lines.
    ///
    /// Locks are taken in the order the rest of the application takes them
    /// (<see cref="ReservationPosting"/>): stock layers, purchase lines, sales lines,
    /// worksheet lines, and the record or header being deleted last, since nothing else waits
    /// behind it.
    /// </summary>
    public sealed class DeletionGuard : IDeletionGuard
    {
        /// <summary>How many of the using records a message names before it starts counting.</summary>
        private const int SamplesShown = 3;

        /// <summary>
        /// How many places a refusal names before it stops. Item TEST-FIFO is used in nine of
        /// them; nine sentences is a wall nobody reads, and the first few already say "this one
        /// is not going anywhere".
        /// </summary>
        private const int PlacesShown = 4;

        private static readonly Regex SafeIdentifier = new("^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.Compiled);

        private readonly CardisDbContext _context;
        private readonly ICurrentUserService _currentUser;
        private readonly IReservationService _reservations;

        public DeletionGuard(
            CardisDbContext context, ICurrentUserService currentUser, IReservationService reservations)
        {
            _context = context;
            _currentUser = currentUser;
            _reservations = reservations;
        }

        // ====================================================================
        // The registry: where a record of each kind can be used
        // ====================================================================

        /// <summary>
        /// One place to look: a table, the column that would name the record, and the column
        /// whose value identifies the using record to the user. <paramref name="Filter"/> is a
        /// fixed SQL fragment for tables whose column holds more than one kind of record - a
        /// document line's No_ is an item, an account or a VIN depending on its Type.
        /// </summary>
        private sealed record UsageProbe(
            string Label, string Table, string Column, string DisplayColumn, string? Filter = null);

        private sealed record RecordKind(
            string Table,
            string KeyColumn,
            string NameColumn,
            string Caption,
            string Deleted,
            bool HasBlocked,
            IReadOnlyList<UsageProbe> Probes);

        private static readonly Dictionary<string, RecordKind> Registry = new(StringComparer.OrdinalIgnoreCase)
        {
            [DeletionEntities.Customer] = new RecordKind(
                "Customer", "CustomerNo", "Name", "Zákazníka", "Zákazník {0} byl smazán.", true,
                new[]
                {
                    new UsageProbe("na prodejních dokladech", "Sales_Invoice_Header", "Customer_No", "Document_No"),
                    new UsageProbe("jako plátce na prodejních dokladech", "Sales_Invoice_Header", "Bill_to_Customer_No", "Document_No"),
                    new UsageProbe("na zaúčtovaných prodejních fakturách", "Posted_Sales_Invoice_Header", "Customer_No", "Document_No"),
                    new UsageProbe("na výdejkách", "Sales_Shipment_Header", "Sell_to_Customer_No", "Shipment_No"),
                    new UsageProbe("na servisních dokladech", "Service_Header", "Customer_No", "Document_No"),
                    new UsageProbe("na zaúčtovaných servisních dokladech", "Posted_Service_Header", "Customer_No", "Document_No"),
                    new UsageProbe("u vozidel", "Vehicle", "Customer_No", "VIN")
                }),

            [DeletionEntities.Vendor] = new RecordKind(
                "Vendor", "No_", "Name", "Dodavatele", "Dodavatel {0} byl smazán.", true,
                new[]
                {
                    new UsageProbe("na nákupních dokladech", "Purchase_Header", "Buy_from_Vendor_No", "No_"),
                    new UsageProbe("jako příjemce platby na nákupních dokladech", "Purchase_Header", "Pay_to_Vendor_No", "No_"),
                    new UsageProbe("na nákupních řádcích", "Purchase_Line", "Buy_from_Vendor_No", "Document_No"),
                    new UsageProbe("na zaúčtovaných nákupních fakturách", "Posted_Purchase_Invoice_Header", "Buy_from_Vendor_No", "Document_No"),
                    new UsageProbe("na příjemkách", "Purchase_Receipt_Header", "Buy_from_Vendor_No", "Receipt_No"),
                    new UsageProbe("u zboží", "Item", "Vendor_No", "Code"),
                    new UsageProbe("v katalogu výrobce", "Item_Master", "Vendor_No", "No_"),
                    new UsageProbe("v sešitu požadavků", "Requirement_Worksheet_Line", "Vendor_No", "Worksheet_Code"),
                    new UsageProbe("u vozidel", "Vehicle", "Vendor_No", "VIN")
                }),

            [DeletionEntities.Item] = new RecordKind(
                "Item", "Code", "Description", "Zboží", "Zboží {0} bylo smazáno.", true,
                new[]
                {
                    new UsageProbe("na prodejních dokladech", "Sales_Invoice_Line", "No_", "Document_No", "[Type] = N'Item'"),
                    new UsageProbe("na nákupních dokladech", "Purchase_Line", "No_", "Document_No", "[Type] = N'Item'"),
                    new UsageProbe("na servisních dokladech", "Service_Line", "No_", "Document_No", "[Type] = N'Item'"),
                    new UsageProbe("na zaúčtovaných prodejních fakturách", "Posted_Sales_Invoice_Line", "No_", "Document_No", "[Type] = N'Item'"),
                    new UsageProbe("na zaúčtovaných nákupních fakturách", "Posted_Purchase_Invoice_Line", "No_", "Document_No", "[Type] = N'Item'"),
                    new UsageProbe("na zaúčtovaných servisních dokladech", "Posted_Service_Line", "No_", "Document_No", "[Type] = N'Item'"),
                    new UsageProbe("na výdejkách", "Sales_Shipment_Line", "No_", "Shipment_No", "[Type] = N'Item'"),
                    new UsageProbe("na příjemkách", "Purchase_Receipt_Line", "No_", "Receipt_No", "[Type] = N'Item'"),
                    new UsageProbe("ve skladových pohybech", "Item_Ledger_Entry", "Item_No", "Entry_No"),
                    new UsageProbe("v rezervacích", "Reservation_Entry", "Item_No", "Entry_No"),
                    new UsageProbe("v sešitu požadavků", "Requirement_Worksheet_Line", "Item_No", "Worksheet_Code")
                }),

            [DeletionEntities.Vehicle] = new RecordKind(
                "Vehicle", "VIN", "Search_Description", "Vozidlo", "Vozidlo {0} bylo smazáno.", true,
                new[]
                {
                    new UsageProbe("na servisních dokladech", "Service_Header", "VIN", "Document_No"),
                    new UsageProbe("na zaúčtovaných servisních dokladech", "Posted_Service_Header", "VIN", "Document_No"),
                    new UsageProbe("na nákupních řádcích", "Purchase_Line", "VIN", "Document_No"),
                    new UsageProbe("jako protiúčet na nákupních řádcích", "Purchase_Line", "Supply_VIN", "Document_No"),
                    new UsageProbe("na prodejních dokladech", "Sales_Invoice_Line", "No_", "Document_No", "[Type] = N'Vehicle'"),
                    new UsageProbe("na zaúčtovaných prodejních fakturách", "Posted_Sales_Invoice_Line", "No_", "Document_No", "[Type] = N'Vehicle'")
                }),

            [DeletionEntities.Make] = new RecordKind(
                "Make", "Code", "Description", "Značku", "Značka {0} byla smazána.", false,
                new[]
                {
                    new UsageProbe("u zboží", "Item", "Make_Code", "Code"),
                    new UsageProbe("v katalogu výrobce", "Item_Master", "Make_Code", "No_"),
                    new UsageProbe("u modelů", "Model", "Make", "Code"),
                    new UsageProbe("u vozidel", "Vehicle", "Make_Code", "VIN"),
                    new UsageProbe("ve skupinách zboží", "Item_Group", "Make_Code", "Code"),
                    new UsageProbe("ve výchozích hodnotách z master", "Master_Default", "Make_Code", "Field_Name"),
                    new UsageProbe("v převodníku hodnot", "Master_Value_Convert", "Make_Code", "Field_Name"),
                    new UsageProbe("v cenových pravidlech", "Item_Sales_Price_Calc", "Make_Code", "Item_Group"),
                    new UsageProbe("v pravidlech ceníku", "Item_File_Price_Calc", "Make_Code", "Item_Group"),
                    new UsageProbe("v ceníku výrobce", "Item_Master_Price", "Make_Code", "Item_No"),
                    new UsageProbe("ve WMI kódech", "World_manufacturer_code", "Make", "Code"),
                    new UsageProbe("v sešitu požadavků", "Requirement_Worksheet_Line", "Make_Code", "Worksheet_Code")
                })
        };

        // ====================================================================
        // Cards
        // ====================================================================

        public async Task<DeletionVerdict> CheckRecordAsync(string entityType, string key)
        {
            if (!Registry.TryGetValue(entityType, out var kind))
            {
                return DeletionVerdict.Refused("Tento typ záznamu se mazat nedá.");
            }

            if (string.IsNullOrWhiteSpace(key))
            {
                return DeletionVerdict.Gone("Záznam už byl smazán.");
            }

            return await CheckRecordCoreAsync(kind, key, underLock: false);
        }

        private async Task<DeletionVerdict> CheckRecordCoreAsync(RecordKind kind, string key, bool underLock)
        {
            var usages = new List<DeletionUsage>();

            foreach (var probe in kind.Probes)
            {
                var usage = await ProbeAsync(probe, key, underLock);

                if (usage != null)
                {
                    usages.Add(usage);
                }
            }

            if (usages.Count == 0)
            {
                return DeletionVerdict.Allowed();
            }

            var reasons = usages.Take(PlacesShown).Select(u => u.Describe()).ToList();
            var restOfPlaces = usages.Count - reasons.Count;

            if (restOfPlaces > 0)
            {
                reasons.Add(restOfPlaces == 1
                    ? "Použito i na jednom dalším místě."
                    : $"Použito i na dalších {restOfPlaces} místech.");
            }

            return DeletionVerdict.Refused(
                $"{kind.Caption} {key}", reasons, offerBlocking: kind.HasBlocked);
        }

        /// <summary>
        /// Looks one place up: how many records name this one, and the first few of them.
        /// Both answers come from one statement, so the count and the samples cannot disagree.
        ///
        /// Under lock the probe is a range lock (HOLDLOCK), which is what makes the check part
        /// of the deleting transaction rather than a guess taken just before it: a record that
        /// would start using this one has to wait for the delete to finish, and finds it gone.
        /// The card's own render asks without any hint, so looking at a card locks nothing.
        /// </summary>
        private async Task<DeletionUsage?> ProbeAsync(UsageProbe probe, string key, bool underLock)
        {
            // The identifiers come from the registry above, never from a request; checked all
            // the same, because a typo here would be a statement nobody meant to write.
            if (!SafeIdentifier.IsMatch(probe.Table)
                || !SafeIdentifier.IsMatch(probe.Column)
                || !SafeIdentifier.IsMatch(probe.DisplayColumn))
            {
                throw new InvalidOperationException($"Neplatný název v registru mazání: {probe.Table}.{probe.Column}");
            }

            var hint = underLock ? " WITH (HOLDLOCK)" : "";
            var filter = probe.Filter == null ? "" : $" AND {probe.Filter}";

            // DISTINCT, because the same document can name the record on several of its lines
            // and "SO00013, SO00013, SO00013" tells the user nothing. The count is of places to
            // look, not of rows, which is what the sentence claims it is.
            var sql = $@"
                SELECT TOP ({SamplesShown}) Shown, COUNT(*) OVER () AS Total
                FROM (
                    SELECT DISTINCT CAST([{probe.DisplayColumn}] AS nvarchar(60)) AS Shown
                    FROM [dbo].[{probe.Table}]{hint}
                    WHERE [{probe.Column}] = @key{filter}
                ) AS found
                ORDER BY Shown";

            var connection = _context.Database.GetDbConnection();

            if (connection.State != ConnectionState.Open)
            {
                await connection.OpenAsync();
            }

            await using var command = connection.CreateCommand();

            command.CommandText = sql;
            command.Transaction = _context.Database.CurrentTransaction?.GetDbTransaction();

            var parameter = command.CreateParameter();
            parameter.ParameterName = "@key";
            parameter.Value = key;
            command.Parameters.Add(parameter);

            var samples = new List<string>();
            var total = 0;

            await using (var reader = await command.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                {
                    samples.Add(reader.IsDBNull(0) ? "?" : reader.GetString(0));
                    total = reader.GetInt32(1);
                }
            }

            return total == 0 ? null : new DeletionUsage(probe.Label, total, samples);
        }

        public async Task<DeletionOutcome> DeleteRecordAsync(string entityType, string key)
        {
            if (!Registry.TryGetValue(entityType, out var kind))
            {
                return DeletionOutcome.Fail("Tento typ záznamu se mazat nedá.");
            }

            return await ReservationPosting.RetryOnDeadlockAsync(_context, async () =>
            {
                await using var transaction = await _context.Database.BeginTransactionAsync();

                // The record itself first: two users deleting the same card serialise here,
                // and the second one reads it as already gone.
                var exists = await LockRecordAsync(kind, key);

                if (exists == null)
                {
                    return DeletionOutcome.Fail("Záznam už byl smazán.", targetMissing: true);
                }

                var verdict = await CheckRecordCoreAsync(kind, key, underLock: true);

                if (!verdict.CanDelete)
                {
                    return DeletionOutcome.Fail(verdict);
                }

                var removed = await RemoveRecordAsync(entityType, key);

                Log(
                    entityType, key,
                    removed.AddressKept ? removed.Name + " (adresa ponechána)" : removed.Name);

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return DeletionOutcome.Ok(string.Format(kind.Deleted, key)
                    + (removed.AddressKept
                        ? " Adresa zůstala, používá ji i jiný záznam."
                        : ""));
            });
        }

        /// <summary>The row being deleted, locked for the rest of the transaction.</summary>
        private async Task<string?> LockRecordAsync(RecordKind kind, string key)
        {
            var sql = $@"
                SELECT TOP (1) CAST(ISNULL([{kind.NameColumn}], '') AS nvarchar(200)) AS Shown
                FROM [dbo].[{kind.Table}] WITH (UPDLOCK, ROWLOCK)
                WHERE [{kind.KeyColumn}] = @key";

            var connection = _context.Database.GetDbConnection();

            if (connection.State != ConnectionState.Open)
            {
                await connection.OpenAsync();
            }

            await using var command = connection.CreateCommand();

            command.CommandText = sql;
            command.Transaction = _context.Database.CurrentTransaction?.GetDbTransaction();

            var parameter = command.CreateParameter();
            parameter.ParameterName = "@key";
            parameter.Value = key;
            command.Parameters.Add(parameter);

            var name = await command.ExecuteScalarAsync();

            return name as string;
        }

        /// <summary>
        /// What came out: the name for the log, and whether a shared address was left where
        /// it is - which both the log and the user are told, each in their own words.
        /// </summary>
        private sealed record Removed(string Name, bool AddressKept = false);

        /// <summary>
        /// Takes the card out, with whatever belongs to it alone. An address is a card's own
        /// record only while nobody else points at it: shared, it stays where it is, and both
        /// the log and the user are told so.
        /// </summary>
        private async Task<Removed> RemoveRecordAsync(string entityType, string key)
        {
            switch (entityType)
            {
                case DeletionEntities.Customer:
                {
                    var customer = await _context.Customers.FirstAsync(c => c.CustomerNo == key);
                    var addressKept =
                        await RemoveOwnAddressAsync(customer.CustomerID, customer.AddressID);

                    _context.Customers.Remove(customer);

                    return new Removed(customer.Name ?? "", addressKept);
                }

                case DeletionEntities.Vendor:
                {
                    var vendor = await _context.Vendors.FirstAsync(v => v.No_ == key);
                    var addressKept =
                        await RemoveOwnAddressAsync(vendor.VendorID, vendor.AddressID);

                    _context.Vendors.Remove(vendor);

                    return new Removed(vendor.Name ?? "", addressKept);
                }

                case DeletionEntities.Item:
                {
                    var item = await _context.Items.FirstAsync(i => i.Code == key);

                    // Only the stock card goes. The catalogue row it was created from, and the
                    // manufacturer's prices under it, are not the dealer's to throw away.
                    _context.Items.Remove(item);

                    return new Removed(item.Description ?? "");
                }

                case DeletionEntities.Vehicle:
                {
                    var vehicle = await _context.Vehicles.FirstAsync(v => v.VIN == key);

                    _context.Vehicles.Remove(vehicle);

                    return new Removed(vehicle.Search_Description ?? "");
                }

                case DeletionEntities.Make:
                {
                    var make = await _context.Makes.FirstAsync(m => m.Code == key);

                    _context.Makes.Remove(make);

                    return new Removed(make.Description ?? "");
                }

                default:
                    throw new InvalidOperationException($"Neznámý typ záznamu: {entityType}");
            }
        }

        /// <summary>
        /// The card's address links go with the card. The address itself only when nothing
        /// else holds it - another card, a remaining link, a document that was addressed to it.
        /// </summary>
        private async Task<bool> RemoveOwnAddressAsync(Guid entityId, int? addressId)
        {
            var links = await _context.AddressLinks
                .Where(l => l.EntityID == entityId)
                .ToListAsync();

            _context.AddressLinks.RemoveRange(links);

            if (addressId is not int id || id == 0)
            {
                return false;
            }

            var sharedWithCards =
                await _context.Customers.AnyAsync(c => c.AddressID == id && c.CustomerID != entityId)
                || await _context.Vendors.AnyAsync(v => v.AddressID == id && v.VendorID != entityId);

            var otherLinks = await _context.AddressLinks
                .AnyAsync(l => l.AddressID == id && l.EntityID != entityId);

            var onDocuments = await _context.SalesInvoiceHeaders
                .AnyAsync(h => h.Sell_to_Address_ID == id || h.Bill_to_Address_ID == id);

            if (sharedWithCards || otherLinks || onDocuments)
            {
                return true;
            }

            var address = await _context.Addresses.FirstOrDefaultAsync(a => a.ID == id);

            if (address != null)
            {
                _context.Addresses.Remove(address);
            }

            return false;
        }

        // ====================================================================
        // Documents and their lines
        // ====================================================================

        /// <summary>What one line has already been through. Zero for what its table cannot hold.</summary>
        private sealed record LineFacts(
            int LineNo, string? Type, string? No, decimal Quantity,
            decimal Shipped, decimal Received, decimal Invoiced,
            string? ReceiptNo, string? ShipmentNo);

        private sealed record DocumentFacts(
            bool Found, string? Status, string Partner, List<LineFacts> Lines);

        public async Task<DeletionVerdict> CheckDocumentAsync(string module, string documentType, string no)
        {
            var facts = await LoadDocumentAsync(module, documentType, no, underLock: false);

            return await CheckDocumentCoreAsync(module, no, facts);
        }

        public async Task<DeletionVerdict> CheckLineAsync(
            string module, string documentType, string no, int lineNo)
        {
            var facts = await LoadDocumentAsync(module, documentType, no, underLock: false);

            return await CheckLineCoreAsync(module, no, lineNo, facts);
        }

        /// <summary>
        /// The rules a whole document has to pass. They are the line rules over every line,
        /// plus the promises made from the document as a whole.
        /// </summary>
        private async Task<DeletionVerdict> CheckDocumentCoreAsync(
            string module, string no, DocumentFacts facts)
        {
            if (!facts.Found)
            {
                return DeletionVerdict.Gone("Doklad už byl smazán.");
            }

            if (string.Equals(facts.Status, "Converted", StringComparison.OrdinalIgnoreCase))
            {
                return DeletionVerdict.Refused(
                    $"Doklad {no} byl zkonvertován na jiný doklad a nelze ho smazat.");
            }

            var reasons = new List<string>();

            var movedLines = facts.Lines
                .Where(l => l.Shipped > 0m || l.Received > 0m || l.Invoiced > 0m)
                .ToList();

            if (movedLines.Count > 0)
            {
                reasons.Add(DescribeMovedLines(movedLines));
            }

            // What the document promised: the goods are held for its own lines.
            if (string.Equals(module, DeletionModules.Sales, StringComparison.OrdinalIgnoreCase)
                && await _reservations.CheckDocumentChangeAsync(ReservationSourceType.SalesLine, no) != null)
            {
                reasons.Add(ReservationRefusal);
            }

            // What was promised from it: somebody's sales order is waiting for these goods,
            // and the refusal names them, because that is who has to be talked to.
            if (string.Equals(module, DeletionModules.Purchase, StringComparison.OrdinalIgnoreCase))
            {
                foreach (var line in facts.Lines)
                {
                    var refusal = await _reservations.CheckPurchaseLineChangeAsync(no, line.LineNo, null);

                    if (refusal != null)
                    {
                        reasons.Add($"Řádek {line.LineNo}: {refusal}");
                    }
                }
            }

            return reasons.Count == 0
                ? DeletionVerdict.Allowed()
                : DeletionVerdict.Refused($"Doklad {no}", reasons);
        }

        private async Task<DeletionVerdict> CheckLineCoreAsync(
            string module, string no, int lineNo, DocumentFacts facts)
        {
            if (!facts.Found)
            {
                return DeletionVerdict.Gone("Doklad už byl smazán.");
            }

            if (string.Equals(facts.Status, "Converted", StringComparison.OrdinalIgnoreCase))
            {
                return DeletionVerdict.Refused(
                    $"Doklad {no} byl zkonvertován na jiný doklad a nelze ho upravovat.");
            }

            var line = facts.Lines.FirstOrDefault(l => l.LineNo == lineNo);

            if (line == null)
            {
                return DeletionVerdict.Refused("Řádek už byl smazán.");
            }

            var reasons = new List<string>();

            if (line.Shipped > 0m || line.Received > 0m || line.Invoiced > 0m)
            {
                reasons.Add(DescribeMovedLines(new[] { line }));
            }

            int? reservationLine = null;

            if (string.Equals(module, DeletionModules.Sales, StringComparison.OrdinalIgnoreCase))
            {
                var refusal = await _reservations.CheckLineChangeAsync(
                    ReservationSourceType.SalesLine, no, lineNo, newQuantity: null);

                if (refusal != null)
                {
                    reasons.Add(ReservationRefusal);
                    reservationLine = lineNo;
                }
            }

            if (string.Equals(module, DeletionModules.Purchase, StringComparison.OrdinalIgnoreCase))
            {
                var refusal = await _reservations.CheckPurchaseLineChangeAsync(no, lineNo, null);

                if (refusal != null)
                {
                    reasons.Add(refusal);
                }
            }

            if (reasons.Count == 0)
            {
                return DeletionVerdict.Allowed();
            }

            var verdict = DeletionVerdict.Refused($"Řádek {lineNo}", reasons);
            verdict.ReservationLineNo = reservationLine;

            return verdict;
        }

        /// <summary>
        /// The reservation refusal as the card says it. The sentence the service gives is the
        /// fact; on its own it leaves the user looking for a button, so it says where.
        /// </summary>
        private const string ReservationRefusal =
            "Doklad má otevřené rezervace, nejdřív je zrušte (na kartě prodejní objednávky "
            + "přes Rezervovat → Zrušit rezervaci, nebo v okně Rezervace řádku).";

        /// <summary>Which lines have already moved goods or money, and how much.</summary>
        private static string DescribeMovedLines(IReadOnlyList<LineFacts> lines)
        {
            var shown = lines.Take(SamplesShown).Select(line =>
            {
                var what = new List<string>();

                if (line.Shipped > 0m) { what.Add($"vydáno {Amount(line.Shipped)}"); }
                if (line.Received > 0m) { what.Add($"přijato {Amount(line.Received)}"); }
                if (line.Invoiced > 0m) { what.Add($"vyfakturováno {Amount(line.Invoiced)}"); }

                return $"řádek {line.LineNo} ({string.Join(", ", what)})";
            });

            var more = lines.Count - Math.Min(lines.Count, SamplesShown);

            var tail = more switch
            {
                <= 0 => "",
                1 => " +1 další",
                _ => $" +{more} dalších"
            };

            return $"Už se podle něj účtovalo: {string.Join(", ", shown)}{tail}.";
        }

        private static string Amount(decimal value) =>
            value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

        // --------------------------------------------------------------------
        // Reading a document: three tables, one set of facts
        //
        // Only the loading differs per module. Every judgement is made by
        // CheckDocumentCoreAsync / CheckLineCoreAsync over the facts below, so a rule added
        // for one document type cannot be missing from another.
        // --------------------------------------------------------------------

        private async Task<DocumentFacts> LoadDocumentAsync(
            string module, string documentType, string no, bool underLock)
        {
            switch (module)
            {
                case DeletionModules.Sales:
                {
                    var lines = await LoadSalesLinesAsync(documentType, no, underLock);
                    var header = await LoadSalesHeaderAsync(documentType, no, underLock);

                    return FactsFromSales(header, lines);
                }

                case DeletionModules.Purchase:
                {
                    var lines = await LoadPurchaseLinesAsync(documentType, no, underLock);
                    var header = await LoadPurchaseHeaderAsync(documentType, no, underLock);

                    return FactsFromPurchase(header, lines);
                }

                case DeletionModules.Service:
                {
                    var lines = await LoadServiceLinesAsync(documentType, no, underLock);
                    var header = await LoadServiceHeaderAsync(documentType, no, underLock);

                    return FactsFromService(header, lines);
                }

                default:
                    throw new InvalidOperationException($"Neznámý modul: {module}");
            }
        }

        private Task<List<SalesInvoiceLine>> LoadSalesLinesAsync(string documentType, string no, bool underLock) =>
            underLock
                ? _context.SalesInvoiceLines
                    .FromSqlInterpolated($@"
                        SELECT * FROM dbo.Sales_Invoice_Line WITH (UPDLOCK, ROWLOCK)
                        WHERE Document_Type = {documentType} AND Document_No = {no}
                        ORDER BY Line_No")
                    .ToListAsync()
                : _context.SalesInvoiceLines.AsNoTracking()
                    .Where(l => l.Document_Type == documentType && l.Document_No == no)
                    .OrderBy(l => l.Line_No)
                    .ToListAsync();

        private async Task<SalesInvoiceHeader?> LoadSalesHeaderAsync(string documentType, string no, bool underLock) =>
            underLock
                ? (await _context.SalesInvoiceHeaders
                    .FromSqlInterpolated($@"
                        SELECT * FROM dbo.Sales_Invoice_Header WITH (UPDLOCK, ROWLOCK)
                        WHERE Document_Type = {documentType} AND Document_No = {no}")
                    .ToListAsync()).FirstOrDefault()
                : await _context.SalesInvoiceHeaders.AsNoTracking()
                    .FirstOrDefaultAsync(h => h.Document_Type == documentType && h.Document_No == no);

        private static DocumentFacts FactsFromSales(SalesInvoiceHeader? header, List<SalesInvoiceLine> lines) =>
            new(
                header != null,
                header?.Status,
                $"{header?.Customer_No} {header?.Sell_to_Customer_Name}".Trim(),
                lines.Select(l => new LineFacts(
                    l.Line_No, l.Type, l.No_, l.Quantity ?? 0m,
                    l.Quantity_Shipped ?? 0m, 0m, l.Quantity_Invoiced ?? 0m,
                    null, l.Shipment_No)).ToList());

        private Task<List<PurchaseLine>> LoadPurchaseLinesAsync(string documentType, string no, bool underLock) =>
            underLock
                ? _context.PurchaseLines
                    .FromSqlInterpolated($@"
                        SELECT * FROM dbo.Purchase_Line WITH (UPDLOCK, ROWLOCK)
                        WHERE Document_Type = {documentType} AND Document_No = {no}
                        ORDER BY Line_No")
                    .ToListAsync()
                : _context.PurchaseLines.AsNoTracking()
                    .Where(l => l.Document_Type == documentType && l.Document_No == no)
                    .OrderBy(l => l.Line_No)
                    .ToListAsync();

        private async Task<PurchaseHeader?> LoadPurchaseHeaderAsync(string documentType, string no, bool underLock) =>
            underLock
                ? (await _context.PurchaseHeaders
                    .FromSqlInterpolated($@"
                        SELECT * FROM dbo.Purchase_Header WITH (UPDLOCK, ROWLOCK)
                        WHERE Document_Type = {documentType} AND No_ = {no}")
                    .ToListAsync()).FirstOrDefault()
                : await _context.PurchaseHeaders.AsNoTracking()
                    .FirstOrDefaultAsync(h => h.Document_Type == documentType && h.No_ == no);

        private static DocumentFacts FactsFromPurchase(PurchaseHeader? header, List<PurchaseLine> lines) =>
            new(
                header != null,
                header?.Status,
                $"{header?.Buy_from_Vendor_No} {header?.Buy_from_Vendor_Name}".Trim(),
                lines.Select(l => new LineFacts(
                    l.Line_No, l.Type, l.No_, l.Quantity ?? 0m,
                    0m, l.Quantity_Received ?? 0m, l.Quantity_Invoiced ?? 0m,
                    l.Receipt_No, null)).ToList());

        private Task<List<ServiceLine>> LoadServiceLinesAsync(string documentType, string no, bool underLock) =>
            underLock
                ? _context.ServiceLines
                    .FromSqlInterpolated($@"
                        SELECT * FROM dbo.Service_Line WITH (UPDLOCK, ROWLOCK)
                        WHERE Document_Type = {documentType} AND Document_No = {no}
                        ORDER BY Line_No")
                    .ToListAsync()
                : _context.ServiceLines.AsNoTracking()
                    .Where(l => l.Document_Type == documentType && l.Document_No == no)
                    .OrderBy(l => l.Line_No)
                    .ToListAsync();

        private async Task<ServiceHeader?> LoadServiceHeaderAsync(string documentType, string no, bool underLock) =>
            underLock
                ? (await _context.ServiceHeaders
                    .FromSqlInterpolated($@"
                        SELECT * FROM dbo.Service_Header WITH (UPDLOCK, ROWLOCK)
                        WHERE Document_Type = {documentType} AND Document_No = {no}")
                    .ToListAsync()).FirstOrDefault()
                : await _context.ServiceHeaders.AsNoTracking()
                    .FirstOrDefaultAsync(h => h.Document_Type == documentType && h.Document_No == no);

        /// <summary>
        /// A service document ships and invoices in one step - its lines carry no shipped or
        /// invoiced quantity at all, so there is nothing to read and nothing can be half done.
        /// </summary>
        private static DocumentFacts FactsFromService(ServiceHeader? header, List<ServiceLine> lines) =>
            new(
                header != null,
                header?.Status,
                $"{header?.Customer_No} {header?.Sell_to_Customer_Name}".Trim(),
                lines.Select(l => new LineFacts(
                    l.Line_No, l.Type, l.No_, l.Quantity ?? 0m,
                    0m, 0m, 0m, null, null)).ToList());

        // --------------------------------------------------------------------
        // Deleting
        //
        // The rows are read with UPDLOCK and then deleted through the very instances that
        // were locked: re-reading them afterwards would both lose the lock's point and put a
        // second copy of each row in front of the change tracker.
        // --------------------------------------------------------------------

        /// <summary>
        /// A document held for deletion: what it is, and how to take it out. The two actions
        /// close over the locked rows, so the caller decides what goes without reading
        /// anything again.
        /// </summary>
        private sealed record LockedDocument(
            DocumentFacts Facts, int LineCount, Action RemoveDocument, Action<int> RemoveLine);

        private async Task<LockedDocument> LockDocumentAsync(string module, string documentType, string no)
        {
            switch (module)
            {
                case DeletionModules.Sales:
                {
                    var lines = await LoadSalesLinesAsync(documentType, no, underLock: true);
                    var header = await LoadSalesHeaderAsync(documentType, no, underLock: true);

                    return new LockedDocument(
                        FactsFromSales(header, lines),
                        lines.Count,
                        () =>
                        {
                            _context.SalesInvoiceLines.RemoveRange(lines);

                            if (header != null) { _context.SalesInvoiceHeaders.Remove(header); }
                        },
                        lineNo =>
                        {
                            var line = lines.FirstOrDefault(l => l.Line_No == lineNo);

                            if (line != null) { _context.SalesInvoiceLines.Remove(line); }
                        });
                }

                case DeletionModules.Purchase:
                {
                    var lines = await LoadPurchaseLinesAsync(documentType, no, underLock: true);
                    var header = await LoadPurchaseHeaderAsync(documentType, no, underLock: true);

                    return new LockedDocument(
                        FactsFromPurchase(header, lines),
                        lines.Count,
                        () =>
                        {
                            _context.PurchaseLines.RemoveRange(lines);

                            if (header != null) { _context.PurchaseHeaders.Remove(header); }
                        },
                        lineNo =>
                        {
                            var line = lines.FirstOrDefault(l => l.Line_No == lineNo);

                            if (line != null) { _context.PurchaseLines.Remove(line); }
                        });
                }

                case DeletionModules.Service:
                {
                    var lines = await LoadServiceLinesAsync(documentType, no, underLock: true);
                    var header = await LoadServiceHeaderAsync(documentType, no, underLock: true);

                    return new LockedDocument(
                        FactsFromService(header, lines),
                        lines.Count,
                        () =>
                        {
                            _context.ServiceLines.RemoveRange(lines);

                            if (header != null) { _context.ServiceHeaders.Remove(header); }
                        },
                        lineNo =>
                        {
                            var line = lines.FirstOrDefault(l => l.Line_No == lineNo);

                            if (line != null) { _context.ServiceLines.Remove(line); }
                        });
                }

                default:
                    throw new InvalidOperationException($"Neznámý modul: {module}");
            }
        }

        public Task<DeletionOutcome> DeleteDocumentAsync(string module, string documentType, string no) =>
            ReservationPosting.RetryOnDeadlockAsync(_context, async () =>
            {
                await using var transaction = await _context.Database.BeginTransactionAsync();

                var locked = await LockDocumentAsync(module, documentType, no);
                var verdict = await CheckDocumentCoreAsync(module, no, locked.Facts);

                if (!verdict.CanDelete)
                {
                    return DeletionOutcome.Fail(verdict);
                }

                locked.RemoveDocument();

                Log($"{module} {documentType}", no,
                    $"{locked.Facts.Partner} ({LineCountText(locked.LineCount)})");

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return DeletionOutcome.Ok(locked.LineCount == 0
                    ? $"Doklad {no} byl smazán."
                    : $"Doklad {no} byl smazán včetně {LineCountText(locked.LineCount)}.");
            });

        public Task<DeletionOutcome> DeleteLineAsync(
            string module, string documentType, string no, int lineNo) =>
            ReservationPosting.RetryOnDeadlockAsync(_context, async () =>
            {
                await using var transaction = await _context.Database.BeginTransactionAsync();

                var locked = await LockDocumentAsync(module, documentType, no);
                var verdict = await CheckLineCoreAsync(module, no, lineNo, locked.Facts);

                if (!verdict.CanDelete)
                {
                    return DeletionOutcome.Fail(verdict);
                }

                var line = locked.Facts.Lines.First(l => l.LineNo == lineNo);

                locked.RemoveLine(lineNo);

                Log($"{module} {documentType} Line", $"{no}/{lineNo}",
                    $"{line.Type} {line.No} {Amount(line.Quantity)}".Trim());

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return DeletionOutcome.Ok($"Řádek {lineNo} byl smazán.");
            });

        /// <summary>"1 řádku", "3 řádků" - the count as the success message needs it.</summary>
        private static string LineCountText(int count) =>
            count == 1 ? "1 řádku" : $"{count} řádků";

        /// <summary>
        /// The deletion log row, added to the same transaction as the deletion itself - the
        /// record and the note about it either both survive or neither does.
        /// </summary>
        private void Log(string entityType, string key, string? description) =>
            _context.DeletionLog.Add(new DeletionLogEntry
            {
                Entity_Type = Shorten(entityType, 30)!,
                Entity_Key = Shorten(key, 60)!,
                Description = Shorten(description, 200),
                Deleted_By = Shorten(_currentUser.UserName, 50),
                Deleted_Date = DateTime.Now
            });

        private static string? Shorten(string? value, int length) =>
            value != null && value.Length > length ? value[..length] : value;
    }
}
