using CARDIS.Data;
using CARDIS.Models;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Services
{
    /// <summary>
    /// What a document copies from a customer when one is picked. These are values, not a
    /// reference: the document keeps them, so a customer who moves to another posting group
    /// or payment term next year does not rewrite what last year's invoice said.
    /// </summary>
    public class CustomerDefaults
    {
        public string Customer_No { get; set; } = "";
        public string? Sell_to_Customer_Name { get; set; }
        public int? Sell_to_Address_ID { get; set; }
        public string? Bill_to_Customer_No { get; set; }
        public string? Bill_to_Customer_Name { get; set; }
        public int? Bill_to_Address_ID { get; set; }
        public string? Phone_No { get; set; }
        public string? E_Mail { get; set; }
        public string? General_Group_Code { get; set; }
        public string? VAT_Group_Code { get; set; }
        public string? Customer_Posting_Group { get; set; }
        public string? Payment_Terms_Code { get; set; }
        public string? Payment_Method_Code { get; set; }
        public string? Currency_Code { get; set; }
        public string? Salesperson_Code { get; set; }

        /// <summary>
        /// IČ and DIČ. Not written onto the document - it has no column for either - but
        /// handed to the card, which shows them beside the customer as a reminder of who
        /// was picked. Read-only there: they belong to the customer's own record.
        /// </summary>
        public string? Registration_No { get; set; }
        public string? VAT_Registration_No { get; set; }

        /// <summary>
        /// The customer's price band. Not written onto the header - the document has no
        /// column for it - but handed to the card so the line pricing can quote it.
        /// </summary>
        public string? Item_Sales_Price_Group { get; set; }

        /// <summary>Days the payment term adds to the document date; null when it says nothing.</summary>
        public int? Due_Date_Days { get; set; }
    }

    /// <summary>The purchase counterpart: what a document copies from a vendor.</summary>
    public class VendorDefaults
    {
        public string Buy_from_Vendor_No { get; set; } = "";
        public string? Buy_from_Vendor_Name { get; set; }
        public string? Pay_to_Vendor_No { get; set; }
        public string? General_Group_Code { get; set; }
        public string? VAT_Group_Code { get; set; }
        public string? Vendor_Posting_Group { get; set; }
        public string? Payment_Terms_Code { get; set; }
        public string? Payment_Method_Code { get; set; }
        public string? Currency_Code { get; set; }
        public int? Due_Date_Days { get; set; }
    }

    /// <summary>What a line copies from whatever it points at.</summary>
    /// <summary>
    /// What the pricing rules need to know about the document a line is going on to. The
    /// caller passes it only when the line is new or its item changed - that is what keeps
    /// a typed-in price from being overwritten by a later edit.
    /// </summary>
    public class LinePriceContext
    {
        /// <summary>"Unit Price" on a sales line, "Unit Cost" on a purchase one.</summary>
        public string Target { get; set; } = "Unit Price";

        public string? Sales_Price_Group { get; set; }

        public string? Purch_Order_Type { get; set; }

        public DateOnly? Document_Date { get; set; }
    }

    public class LineDefaults
    {
        public string? Description { get; set; }
        public string? Description_2 { get; set; }
        public string? Product_Group_Code { get; set; }
        public string? VAT_Prod_Posting_Group { get; set; }
        public string? Unit_of_Measure { get; set; }
        public string? Location_Code { get; set; }
        public decimal? VAT_Percent { get; set; }

        /// <summary>
        /// Whether the thing bought is a part or a vehicle - purchase receiving needs to
        /// know, because only a part moves through the stock ledger.
        /// </summary>
        public string? Item_Type { get; set; }

        /// <summary>
        /// Set when the number names something that is blocked, or nothing at all. The
        /// caller refuses the line rather than writing an empty one and letting it look
        /// like the master data simply had no description.
        /// </summary>
        public bool Rejected { get; set; }

        /// <summary>
        /// What the line should cost, worked out by the pricing rules. Only filled when the
        /// caller asked for a price: a line being re-read for its groups must not have the
        /// price moved under a figure somebody typed.
        /// </summary>
        public decimal? Price { get; set; }

        /// <summary>
        /// Set when the VAT percent could not be found. The line is still usable - someone
        /// has to say what the rate is - but the card says why it is empty.
        /// </summary>
        public string? Warning { get; set; }
    }

    /// <summary>
    /// One place that says what a document inherits from the partner and the item it points
    /// at. Two callers use it: the /Defaults endpoints, so the card can fill the form the
    /// moment something is picked, and the controllers, which apply the same values when a
    /// document is created or saved. The server is the authority - the endpoint only saves
    /// the user a round trip - so a document written by import or by a direct post, with no
    /// JavaScript involved, ends up with the same fields filled.
    /// </summary>
    public interface IDocumentDefaultsService
    {
        /// <summary>Null when the customer is unknown or blocked.</summary>
        Task<CustomerDefaults?> ForCustomerAsync(string? customerNo);

        /// <summary>Null when the vendor is unknown or blocked.</summary>
        Task<VendorDefaults?> ForVendorAsync(string? vendorNo);

        Task<LineDefaults> ForLineAsync(
            string? type, string? no, string? headerGeneralGroup, string? headerLocation,
            LinePriceContext? price = null);

        /// <summary>
        /// Fills a sales header from its own Customer_No. <paramref name="overwrite"/> is
        /// true when the customer has just changed and the document should take their
        /// values wholesale; false fills only what is still empty, which is what a save or
        /// an import wants.
        /// </summary>
        Task ApplyToSalesHeaderAsync(SalesInvoiceHeader header, bool overwrite);

        Task ApplyToPurchaseHeaderAsync(PurchaseHeader header, bool overwrite);

        Task<decimal?> ResolveVatPercentAsync(string? generalGroupCode, string? vatGroupCode);
    }

    public class DocumentDefaultsService : IDocumentDefaultsService
    {
        private readonly CardisDbContext _context;
        private readonly ICurrentUserService _currentUser;
        private readonly ILinePriceService _linePrices;

        public DocumentDefaultsService(
            CardisDbContext context, ICurrentUserService currentUser, ILinePriceService linePrices)
        {
            _context = context;
            _currentUser = currentUser;
            _linePrices = linePrices;
        }

        public async Task<CustomerDefaults?> ForCustomerAsync(string? customerNo)
        {
            if (string.IsNullOrWhiteSpace(customerNo))
            {
                return null;
            }

            var code = customerNo.Trim();

            var customer = await _context.Customers
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.CustomerNo == code);

            // A blocked customer has no defaults because they cannot be put on a document
            // at all - the lookup never offers them and the controllers refuse them.
            if (customer == null || customer.Blocked == 1)
            {
                return null;
            }

            // The phone and the e-mail live on the address, not on the customer card.
            var address = customer.AddressID == null
                ? null
                : await _context.Addresses
                    .AsNoTracking()
                    .Where(a => a.ID == customer.AddressID)
                    .Select(a => new { a.PhoneNo, a.MobilePhoneNo, a.Email, a.InvoicingEmail })
                    .FirstOrDefaultAsync();

            return new CustomerDefaults
            {
                Customer_No = customer.CustomerNo,
                Sell_to_Customer_Name = customer.Name,
                Sell_to_Address_ID = customer.AddressID,
                // Bill-to equals sell-to until someone says otherwise - the card offers
                // the payer as its own field, and changing it there replaces these three.
                Bill_to_Customer_No = customer.CustomerNo,
                Bill_to_Customer_Name = customer.Name,
                Bill_to_Address_ID = customer.AddressID,
                Phone_No = address?.PhoneNo ?? address?.MobilePhoneNo,
                E_Mail = address?.InvoicingEmail ?? address?.Email,
                General_Group_Code = customer.GeneralGroupCode,
                VAT_Group_Code = customer.VATGroupCode,
                Customer_Posting_Group = customer.CustomerPostingGroup,
                Payment_Terms_Code = customer.PaymentTermsCode,
                Payment_Method_Code = customer.PaymentMethodCode,
                Currency_Code = customer.CurrencyCode,
                // The customer's own salesperson wins; otherwise whoever is signed in owns
                // what they write.
                Salesperson_Code = string.IsNullOrWhiteSpace(customer.SalespersonCode)
                    ? await CurrentUserSalespersonAsync()
                    : customer.SalespersonCode,
                Registration_No = customer.RegistrationNo,
                VAT_Registration_No = customer.VATRegistrationNo,
                Item_Sales_Price_Group = customer.ItemSalesPriceGroup,
                Due_Date_Days = await PaymentTermDaysAsync(customer.PaymentTermsCode)
            };
        }

        public async Task<VendorDefaults?> ForVendorAsync(string? vendorNo)
        {
            if (string.IsNullOrWhiteSpace(vendorNo))
            {
                return null;
            }

            var code = vendorNo.Trim();

            var vendor = await _context.Vendors
                .AsNoTracking()
                .FirstOrDefaultAsync(v => v.No_ == code);

            if (vendor == null || vendor.Blocked == 1)
            {
                return null;
            }

            return new VendorDefaults
            {
                Buy_from_Vendor_No = vendor.No_,
                Buy_from_Vendor_Name = vendor.Name,
                // CARDIS keeps no separate pay-to vendor on the vendor card, so the
                // document pays whoever it bought from until someone changes it.
                Pay_to_Vendor_No = vendor.No_,
                General_Group_Code = vendor.GeneralGroupCode,
                VAT_Group_Code = vendor.VATGroupCode,
                Vendor_Posting_Group = vendor.VendorPostingGroup,
                Payment_Terms_Code = vendor.PaymentTermsCode,
                Payment_Method_Code = vendor.PaymentMethodCode,
                Currency_Code = vendor.CurrencyCode,
                Due_Date_Days = await PaymentTermDaysAsync(vendor.PaymentTermsCode)
            };
        }

        public async Task<LineDefaults> ForLineAsync(
            string? type, string? no, string? headerGeneralGroup, string? headerLocation,
            LinePriceContext? price = null)
        {
            var defaults = new LineDefaults { Location_Code = headerLocation };

            if (string.IsNullOrWhiteSpace(no))
            {
                return defaults;
            }

            var code = no.Trim();

            switch (type)
            {
                case "Item":
                    var item = await _context.Items.AsNoTracking()
                        .FirstOrDefaultAsync(i => i.Code == code);

                    if (item == null || item.Blocked == true)
                    {
                        defaults.Rejected = true;
                        defaults.Warning = $"Zboží '{code}' neexistuje nebo je blokované.";

                        return defaults;
                    }

                    defaults.Description = item.Description;
                    defaults.Product_Group_Code = item.Product_Group;
                    defaults.VAT_Prod_Posting_Group = item.VAT_Group;
                    defaults.Unit_of_Measure = item.Base_Unit_of_Measure;
                    defaults.Item_Type = item.Item_Type;
                    break;

                case "Vehicle":
                    var vehicle = await _context.Vehicles.AsNoTracking()
                        .FirstOrDefaultAsync(v => v.VIN == code);

                    if (vehicle == null || vehicle.Blocked == true)
                    {
                        defaults.Rejected = true;
                        defaults.Warning = $"Vozidlo '{code}' neexistuje nebo je blokované.";

                        return defaults;
                    }

                    var model = string.IsNullOrWhiteSpace(vehicle.Model_No)
                        ? null
                        : await _context.VehicleModels.AsNoTracking()
                            .FirstOrDefaultAsync(m => m.Code == vehicle.Model_No);

                    defaults.Description = vehicle.Search_Description;
                    // What tells two vehicles apart on paper: make, model and plate.
                    defaults.Description_2 = string.Join(" ", new[]
                    {
                        vehicle.Make_Code, vehicle.Model_No, vehicle.License_No
                    }.Where(part => !string.IsNullOrWhiteSpace(part)));
                    defaults.Product_Group_Code = model?.Product_Group;
                    defaults.VAT_Prod_Posting_Group = model?.VAT_Group;
                    break;

                // A purchase order buys a vehicle by its model, before it has a VIN.
                case "Model":
                    var purchasedModel = await _context.VehicleModels.AsNoTracking()
                        .FirstOrDefaultAsync(m => m.Code == code);

                    if (purchasedModel == null)
                    {
                        return defaults;
                    }

                    defaults.Description = purchasedModel.Description;
                    defaults.Product_Group_Code = purchasedModel.Product_Group;
                    defaults.VAT_Prod_Posting_Group = purchasedModel.VAT_Group;
                    break;

                case "Account":
                    var account = await _context.ChartOfAccounts.AsNoTracking()
                        .FirstOrDefaultAsync(a => a.Account_No == code);

                    if (account == null)
                    {
                        return defaults;
                    }

                    defaults.Description = account.Description;
                    defaults.VAT_Prod_Posting_Group = account.VAT_Group_Code;
                    break;

                case "Labor":
                    var labor = await _context.Labors.AsNoTracking()
                        .FirstOrDefaultAsync(l => l.Code == code);

                    if (labor == null)
                    {
                        return defaults;
                    }

                    defaults.Description = labor.Description;
                    defaults.Product_Group_Code = labor.Product_Group_Code;
                    defaults.VAT_Prod_Posting_Group = labor.VAT_Group_Code;
                    break;

                default:
                    return defaults;
            }

            defaults.VAT_Percent = await ResolveVatPercentAsync(
                headerGeneralGroup, defaults.VAT_Prod_Posting_Group);

            if (defaults.VAT_Percent == null)
            {
                defaults.Warning = "Sazba DPH nenalezena pro kombinaci "
                    + $"'{headerGeneralGroup}' x '{defaults.VAT_Prod_Posting_Group}' - doplňte ji ručně.";
            }

            // Only an item has a price list behind it; labour and ledger accounts are
            // priced by whoever writes the line.
            if (price != null && type == "Item")
            {
                var priced = await _linePrices.ForLineAsync(
                    code, price.Sales_Price_Group, price.Purch_Order_Type,
                    price.Document_Date, price.Target);

                defaults.Price = priced.Price;

                // A missing VAT rate is the more useful thing to say, so a price warning
                // only speaks when there is nothing else to report.
                defaults.Warning ??= priced.Warning;
            }

            return defaults;
        }

        public async Task ApplyToSalesHeaderAsync(SalesInvoiceHeader header, bool overwrite)
        {
            var defaults = await ForCustomerAsync(header.Customer_No);

            if (defaults == null)
            {
                return;
            }

            header.Sell_to_Customer_Name = Pick(header.Sell_to_Customer_Name, defaults.Sell_to_Customer_Name, overwrite);
            header.Sell_to_Address_ID = Pick(header.Sell_to_Address_ID, defaults.Sell_to_Address_ID, overwrite);
            header.Bill_to_Customer_No = Pick(header.Bill_to_Customer_No, defaults.Bill_to_Customer_No, overwrite);
            header.Bill_to_Customer_Name = Pick(header.Bill_to_Customer_Name, defaults.Bill_to_Customer_Name, overwrite);
            header.Bill_to_Address_ID = Pick(header.Bill_to_Address_ID, defaults.Bill_to_Address_ID, overwrite);
            // A contact is not a code, so it does not follow Pick's rule of never losing a
            // value: when the party is replaced and the new one has no phone or e-mail, the
            // old one has to go. Keeping it would leave one company's invoicing address on
            // another company's document, which is the one place that rule does harm.
            header.Phone_No = overwrite ? defaults.Phone_No : header.Phone_No ?? defaults.Phone_No;
            header.E_Mail = overwrite ? defaults.E_Mail : header.E_Mail ?? defaults.E_Mail;
            header.General_Group_Code = Pick(header.General_Group_Code, defaults.General_Group_Code, overwrite);
            header.VAT_Group_Code = Pick(header.VAT_Group_Code, defaults.VAT_Group_Code, overwrite);
            header.Customer_Posting_Group = Pick(header.Customer_Posting_Group, defaults.Customer_Posting_Group, overwrite);
            header.Payment_Terms_Code = Pick(header.Payment_Terms_Code, defaults.Payment_Terms_Code, overwrite);
            header.Payment_Method_Code = Pick(header.Payment_Method_Code, defaults.Payment_Method_Code, overwrite);
            header.Currency_Code = Pick(header.Currency_Code, defaults.Currency_Code, overwrite);
            header.Salesperson_Code = Pick(header.Salesperson_Code, defaults.Salesperson_Code, overwrite);
            header.Due_Date = DueDate(header.Due_Date, header.Document_Date, defaults.Due_Date_Days, overwrite);

            // The location belongs to whoever is writing the document, not to the partner,
            // so a partner change never moves it - it is only filled when still empty.
            if (string.IsNullOrWhiteSpace(header.Location_Code))
            {
                header.Location_Code = _currentUser.GetDefaultLocationCode();
            }
        }

        public async Task ApplyToPurchaseHeaderAsync(PurchaseHeader header, bool overwrite)
        {
            var defaults = await ForVendorAsync(header.Buy_from_Vendor_No);

            if (defaults == null)
            {
                return;
            }

            header.Buy_from_Vendor_Name = Pick(header.Buy_from_Vendor_Name, defaults.Buy_from_Vendor_Name, overwrite);
            header.Pay_to_Vendor_No = Pick(header.Pay_to_Vendor_No, defaults.Pay_to_Vendor_No, overwrite);
            header.General_Group_Code = Pick(header.General_Group_Code, defaults.General_Group_Code, overwrite);
            header.VAT_Group_Code = Pick(header.VAT_Group_Code, defaults.VAT_Group_Code, overwrite);
            header.Vendor_Posting_Group = Pick(header.Vendor_Posting_Group, defaults.Vendor_Posting_Group, overwrite);
            header.Payment_Terms_Code = Pick(header.Payment_Terms_Code, defaults.Payment_Terms_Code, overwrite);
            header.Payment_Method_Code = Pick(header.Payment_Method_Code, defaults.Payment_Method_Code, overwrite);
            header.Currency_Code = Pick(header.Currency_Code, defaults.Currency_Code, overwrite);
            header.Due_Date = DueDate(header.Due_Date, header.Document_Date, defaults.Due_Date_Days, overwrite);

            // The location belongs to whoever is writing the document, not to the partner,
            // so a partner change never moves it - it is only filled when still empty.
            if (string.IsNullOrWhiteSpace(header.Location_Code))
            {
                header.Location_Code = _currentUser.GetDefaultLocationCode();
            }
        }

        /// <summary>
        /// The rate for this combination, or null when the setup has no row for it - which
        /// is different from a genuine zero rate and has to stay tellable apart.
        /// </summary>
        public async Task<decimal?> ResolveVatPercentAsync(string? generalGroupCode, string? vatGroupCode)
        {
            if (string.IsNullOrWhiteSpace(generalGroupCode) || string.IsNullOrWhiteSpace(vatGroupCode))
            {
                return null;
            }

            var setup = await _context.VATPostingSetups
                .AsNoTracking()
                .FirstOrDefaultAsync(v => v.Tax_Territory_Code == generalGroupCode
                    && v.Product_VAT_Group_Code == vatGroupCode);

            return setup?.VAT_Percent;
        }

        private async Task<int?> PaymentTermDaysAsync(string? paymentTermsCode)
        {
            if (string.IsNullOrWhiteSpace(paymentTermsCode))
            {
                return null;
            }

            return await _context.PaymentTerms
                .AsNoTracking()
                .Where(t => t.Code == paymentTermsCode)
                .Select(t => t.Due_Date_Days)
                .FirstOrDefaultAsync();
        }

        private async Task<string?> CurrentUserSalespersonAsync()
        {
            var userId = _currentUser.UserId;

            if (string.IsNullOrWhiteSpace(userId))
            {
                return null;
            }

            return await _context.Users
                .AsNoTracking()
                .Where(u => u.Id == userId)
                .Select(u => u.Salesperson_Code)
                .FirstOrDefaultAsync();
        }

        /// <summary>
        /// Keeps what is already there unless the partner has just changed, in which case
        /// the document takes their values wholesale.
        /// </summary>
        private static string? Pick(string? current, string? fromMaster, bool overwrite) =>
            overwrite || string.IsNullOrWhiteSpace(current) ? fromMaster ?? current : current;

        private static int? Pick(int? current, int? fromMaster, bool overwrite) =>
            overwrite || current == null ? fromMaster ?? current : current;

        private static DateOnly? DueDate(DateOnly? current, DateOnly? documentDate, int? days, bool overwrite)
        {
            if (days == null || documentDate == null)
            {
                return current;
            }

            return overwrite || current == null ? documentDate.Value.AddDays(days.Value) : current;
        }
    }
}
