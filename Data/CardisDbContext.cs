using CARDIS.Models;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Data
{
    // IdentityUserContext, not IdentityDbContext: Identity brings the user and password
    // tables only. Roles are CARDIS tables (Role, User_Role, Role_Permission), so there is
    // no AspNetRoles here.
    public class CardisDbContext : IdentityUserContext<ApplicationUser>
    {
        public CardisDbContext(DbContextOptions<CardisDbContext> options)
            : base(options)
        {
        }

        public DbSet<CompanyInformation> CompanyInformations { get; set; }
        public DbSet<Customer> Customers { get; set; }
        public DbSet<Address> Addresses { get; set; }
        public DbSet<NumberSeries> NumberSeries { get; set; }
        public DbSet<NumberSeriesLine> NumberSeriesLines { get; set; }
        public DbSet<CustomerSetup> CustomerSetups { get; set; }
        public DbSet<Salesperson> Salespersons { get; set; }
        public DbSet<Language> Languages { get; set; }
        public DbSet<Country> Countries { get; set; }
        public DbSet<PostCode> PostCodes { get; set; }
        public DbSet<PaymentTerm> PaymentTerms { get; set; }
        public DbSet<PaymentMethod> PaymentMethods { get; set; }
        public DbSet<Title> Titles { get; set; }
        public DbSet<CustomerPostingGroup> CustomerPostingGroups { get; set; }
        public DbSet<CustomerType> CustomerTypes { get; set; }
        public DbSet<GeneralGroup> GeneralGroups { get; set; }
        public DbSet<VatGroup> VatGroups { get; set; }
        public DbSet<AddressLink> AddressLinks { get; set; }
        public DbSet<AddressLinkType> AddressLinkTypes { get; set; }
        public DbSet<AddressType> AddressTypes { get; set; }
        public DbSet<Make> Makes { get; set; }
        public DbSet<Vehicle> Vehicles { get; set; }
        public DbSet<Vendor> Vendors { get; set; }
        public DbSet<Location> Locations { get; set; }
        public DbSet<ProductGroup> ProductGroups { get; set; }
        public DbSet<VehicleModel> VehicleModels { get; set; }
        public DbSet<Item> Items { get; set; }
        public DbSet<WorldManufacturerCode> WorldManufacturerCodes { get; set; }
        public DbSet<PurchaseLine> PurchaseLines { get; set; }
        public DbSet<PurchaseHeader> PurchaseHeaders { get; set; }
        public DbSet<BranchNoSeriesSetup> BranchNoSeriesSetups { get; set; }
        public DbSet<GeneralPostingSetup> GeneralPostingSetups { get; set; }
        public DbSet<VATPostingSetup> VATPostingSetups { get; set; }
        public DbSet<ChartOfAccounts> ChartOfAccounts { get; set; }
        public DbSet<SalesInvoiceHeader> SalesInvoiceHeaders { get; set; }
        public DbSet<SalesInvoiceLine> SalesInvoiceLines { get; set; }
        public DbSet<PostedSalesInvoiceHeader> PostedSalesInvoiceHeaders { get; set; }
        public DbSet<PostedSalesInvoiceLine> PostedSalesInvoiceLines { get; set; }
        public DbSet<Labor> Labors { get; set; }
        public DbSet<GLEntry> GLEntries { get; set; }
        public DbSet<VendorPostingGroup> VendorPostingGroups { get; set; }
        public DbSet<PostedPurchaseInvoiceHeader> PostedPurchaseInvoiceHeaders { get; set; }
        public DbSet<PostedPurchaseInvoiceLine> PostedPurchaseInvoiceLines { get; set; }
        public DbSet<Role> Roles { get; set; }
        public DbSet<MenuItem> MenuItems { get; set; }
        public DbSet<SetupItem> SetupItems { get; set; }
        public DbSet<Branch> Branches { get; set; }
        public DbSet<UserLocation> UserLocations { get; set; }
        public DbSet<UserRole> UserRoles { get; set; }
        public DbSet<Permission> Permissions { get; set; }
        public DbSet<RolePermission> RolePermissions { get; set; }
        public DbSet<UserPermission> UserPermissions { get; set; }
        public DbSet<AuditLogEntry> AuditLog { get; set; }
        public DbSet<RoleMenuItem> RoleMenuItems { get; set; }
        public DbSet<HomeWidget> HomeWidgets { get; set; }
        public DbSet<RoleHomeWidget> RoleHomeWidgets { get; set; }
        public DbSet<PurchaseReceiptHeader> PurchaseReceiptHeaders { get; set; }
        public DbSet<PurchaseReceiptLine> PurchaseReceiptLines { get; set; }
        public DbSet<SalesShipmentHeader> SalesShipmentHeaders { get; set; }
        public DbSet<SalesShipmentLine> SalesShipmentLines { get; set; }
        public DbSet<ServiceHeader> ServiceHeaders { get; set; }
        public DbSet<ServiceLine> ServiceLines { get; set; }
        public DbSet<PostedServiceHeader> PostedServiceHeaders { get; set; }
        public DbSet<PostedServiceLine> PostedServiceLines { get; set; }
        public DbSet<ItemLedgerEntry> ItemLedgerEntries { get; set; }
        public DbSet<ItemApplicationEntry> ItemApplicationEntries { get; set; }
        public DbSet<ItemMaster> ItemMasters { get; set; }
        public DbSet<ItemMasterPrice> ItemMasterPrices { get; set; }
        public DbSet<ItemPriceCategory> ItemPriceCategories { get; set; }
        public DbSet<UnitOfMeasure> UnitsOfMeasure { get; set; }
        public DbSet<ItemGroup> ItemGroups { get; set; }
        public DbSet<ItemFilePriceCalc> ItemFilePriceCalcs { get; set; }
        public DbSet<ItemSalesPriceCalc> ItemSalesPriceCalcs { get; set; }
        public DbSet<ItemSalesPriceGroup> ItemSalesPriceGroups { get; set; }
        public DbSet<PurchOrderType> PurchOrderTypes { get; set; }
        public DbSet<ItemCategory> ItemCategories { get; set; }
        public DbSet<MasterDefault> MasterDefaults { get; set; }
        public DbSet<MasterValueConvert> MasterValueConverts { get; set; }
        public DbSet<ReservationEntry> ReservationEntries { get; set; }
        public DbSet<RequirementWorksheet> RequirementWorksheets { get; set; }
        public DbSet<RequirementWorksheetLine> RequirementWorksheetLines { get; set; }
        public DbSet<DeletionLogEntry> DeletionLog { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            // Identity maps its own user tables (AspNetUsers and the rest) here.
            base.OnModelCreating(modelBuilder);

            // Passkeys are not used and have no table in the database; CARDIS signs in with a
            // password, and an external account would come through AspNetUserLogins.
            modelBuilder.Ignore<Microsoft.AspNetCore.Identity.IdentityUserPasskey<string>>();

            modelBuilder.Entity<Customer>()
                .HasOne(c => c.Address)
                .WithMany()
                .HasForeignKey(c => c.AddressID)
                .HasPrincipalKey(a => a.ID);

            modelBuilder.Entity<Customer>()
                .HasOne(c => c.Salesperson)
                .WithMany()
                .HasForeignKey(c => c.SalespersonCode)
                .HasPrincipalKey(s => s.Code);

            modelBuilder.Entity<Customer>()
                .HasOne(c => c.Language)
                .WithMany()
                .HasForeignKey(c => c.LanguageCode)
                .HasPrincipalKey(l => l.Code);

            modelBuilder.Entity<Address>()
                .HasOne(a => a.Country)
                .WithMany()
                .HasForeignKey(a => a.CountryCode)
                .HasPrincipalKey(c => c.Code);

            modelBuilder.Entity<Address>()
                .HasOne(a => a.PostCode)
                .WithMany()
                .HasForeignKey(a => a.PostCodeCode)
                .HasPrincipalKey(p => p.Code);

            modelBuilder.Entity<PostCode>()
                .HasOne(p => p.Country)
                .WithMany()
                .HasForeignKey(p => p.CountryCode)
                .HasPrincipalKey(c => c.Code);

            modelBuilder.Entity<Customer>()
                .HasOne(c => c.PaymentTerm)
                .WithMany()
                .HasForeignKey(c => c.PaymentTermsCode)
                .HasPrincipalKey(p => p.Code);

            modelBuilder.Entity<Customer>()
                .HasOne(c => c.PaymentMethod)
                .WithMany()
                .HasForeignKey(c => c.PaymentMethodCode)
                .HasPrincipalKey(p => p.Code);

            modelBuilder.Entity<Customer>()
                .HasOne(c => c.Title)
                .WithMany()
                .HasForeignKey(c => c.TitleCode)
                .HasPrincipalKey(t => t.Code);

            modelBuilder.Entity<Customer>()
                .HasOne(c => c.CustomerPostingGroupLookup)
                .WithMany()
                .HasForeignKey(c => c.CustomerPostingGroup)
                .HasPrincipalKey(g => g.Code);

            modelBuilder.Entity<Customer>()
                .HasOne(c => c.CustomerType)
                .WithMany()
                .HasForeignKey(c => c.CustomerTypeCode)
                .HasPrincipalKey(t => t.Code);

            modelBuilder.Entity<CustomerType>()
                .HasOne(t => t.GeneralGroup)
                .WithMany()
                .HasForeignKey(t => t.GeneralGroupCode)
                .HasPrincipalKey(g => g.Code);

            modelBuilder.Entity<CustomerType>()
                .HasOne(t => t.VatGroup)
                .WithMany()
                .HasForeignKey(t => t.VatGroupCode)
                .HasPrincipalKey(v => v.Code);

            modelBuilder.Entity<Customer>()
                .HasOne(c => c.GeneralGroup)
                .WithMany()
                .HasForeignKey(c => c.GeneralGroupCode)
                .HasPrincipalKey(g => g.Code);

            modelBuilder.Entity<Customer>()
                .HasOne(c => c.VatGroup)
                .WithMany()
                .HasForeignKey(c => c.VATGroupCode)
                .HasPrincipalKey(v => v.Code);

            modelBuilder.Entity<AddressLink>()
                .HasKey(al => new { al.AddressID, al.LinkTypeCode, al.EntityID });

            modelBuilder.Entity<AddressLink>()
                .HasOne(al => al.Address)
                .WithMany()
                .HasForeignKey(al => al.AddressID)
                .HasPrincipalKey(a => a.ID);

            modelBuilder.Entity<AddressLink>()
                .HasOne(al => al.AddressLinkType)
                .WithMany()
                .HasForeignKey(al => al.LinkTypeCode)
                .HasPrincipalKey(t => t.Code);

            modelBuilder.Entity<AddressLink>()
                .HasOne(al => al.AddressType)
                .WithMany()
                .HasForeignKey(al => al.AddressTypeCode)
                .HasPrincipalKey(t => t.AddressTypeCode);

            modelBuilder.Entity<Vehicle>()
                .HasOne(v => v.Make)
                .WithMany()
                .HasForeignKey(v => v.Make_Code)
                .HasPrincipalKey(m => m.Code);

            modelBuilder.Entity<Vehicle>()
                .HasOne(v => v.Model)
                .WithMany()
                .HasForeignKey(v => v.Model_No)
                .HasPrincipalKey(m => m.Code);

            modelBuilder.Entity<Vehicle>()
                .HasOne(v => v.Vendor)
                .WithMany()
                .HasForeignKey(v => v.Vendor_No)
                .HasPrincipalKey(vn => vn.No_);

            modelBuilder.Entity<Vehicle>()
                .HasOne(v => v.Location)
                .WithMany()
                .HasForeignKey(v => v.Location_Code)
                .HasPrincipalKey(l => l.Code);

            modelBuilder.Entity<Location>()
                .HasIndex(l => l.Code)
                .IsUnique();

            modelBuilder.Entity<ProductGroup>()
                .HasOne(pg => pg.VatGroup)
                .WithMany()
                .HasForeignKey(pg => pg.VAT_Group)
                .HasPrincipalKey(v => v.Code);

            modelBuilder.Entity<VehicleModel>()
                .HasOne(m => m.ProductGroup)
                .WithMany()
                .HasForeignKey(m => m.Product_Group)
                .HasPrincipalKey(pg => pg.Code);

            modelBuilder.Entity<VehicleModel>()
                .HasOne(m => m.VatGroup)
                .WithMany()
                .HasForeignKey(m => m.VAT_Group)
                .HasPrincipalKey(v => v.Code);

            modelBuilder.Entity<VehicleModel>()
                .HasOne(m => m.MakeLookup)
                .WithMany()
                .HasForeignKey(m => m.Make)
                .HasPrincipalKey(mk => mk.Code);

            modelBuilder.Entity<Item>()
                .HasOne(i => i.ProductGroup)
                .WithMany()
                .HasForeignKey(i => i.Product_Group)
                .HasPrincipalKey(pg => pg.Code);

            modelBuilder.Entity<Item>()
                .HasOne(i => i.VatGroup)
                .WithMany()
                .HasForeignKey(i => i.VAT_Group)
                .HasPrincipalKey(v => v.Code);

            modelBuilder.Entity<WorldManufacturerCode>()
                .HasOne(w => w.MakeLookup)
                .WithMany()
                .HasForeignKey(w => w.Make)
                .HasPrincipalKey(m => m.Code);

            modelBuilder.Entity<WorldManufacturerCode>()
                .HasOne(w => w.DefaultModel)
                .WithMany()
                .HasForeignKey(w => w.Default_Model)
                .HasPrincipalKey(m => m.Code);

            modelBuilder.Entity<Vendor>()
                .HasOne(v => v.PaymentTerm)
                .WithMany()
                .HasForeignKey(v => v.PaymentTermsCode)
                .HasPrincipalKey(p => p.Code);

            modelBuilder.Entity<Vendor>()
                .HasOne(v => v.PaymentMethod)
                .WithMany()
                .HasForeignKey(v => v.PaymentMethodCode)
                .HasPrincipalKey(p => p.Code);

            modelBuilder.Entity<Vendor>()
                .HasOne(v => v.Language)
                .WithMany()
                .HasForeignKey(v => v.LanguageCode)
                .HasPrincipalKey(l => l.Code);

            modelBuilder.Entity<Vendor>()
                .HasOne(v => v.VatGroup)
                .WithMany()
                .HasForeignKey(v => v.VATGroupCode)
                .HasPrincipalKey(vg => vg.Code);

            modelBuilder.Entity<Vendor>()
                .HasOne(v => v.Address)
                .WithMany()
                .HasForeignKey(v => v.AddressID)
                .HasPrincipalKey(a => a.ID);

            modelBuilder.Entity<Vendor>()
                .HasOne(v => v.GeneralGroup)
                .WithMany()
                .HasForeignKey(v => v.GeneralGroupCode)
                .HasPrincipalKey(g => g.Code);

            modelBuilder.Entity<Vendor>()
                .HasOne(v => v.VendorPostingGroupLookup)
                .WithMany()
                .HasForeignKey(v => v.VendorPostingGroup)
                .HasPrincipalKey(g => g.Code);

            modelBuilder.Entity<PurchaseLine>()
                .HasKey(pl => new { pl.Document_Type, pl.Document_No, pl.Line_No });

            modelBuilder.Entity<PurchaseHeader>()
                .HasKey(ph => new { ph.Document_Type, ph.No_ });

            modelBuilder.Entity<PurchaseHeader>()
                .HasOne(ph => ph.BuyFromVendor)
                .WithMany()
                .HasForeignKey(ph => ph.Buy_from_Vendor_No)
                .HasPrincipalKey(v => v.No_);

            modelBuilder.Entity<PurchaseHeader>()
                .HasOne(ph => ph.PayToVendor)
                .WithMany()
                .HasForeignKey(ph => ph.Pay_to_Vendor_No)
                .HasPrincipalKey(v => v.No_);

            modelBuilder.Entity<PurchaseHeader>()
                .HasOne(ph => ph.PaymentTerm)
                .WithMany()
                .HasForeignKey(ph => ph.Payment_Terms_Code)
                .HasPrincipalKey(p => p.Code);

            modelBuilder.Entity<PurchaseHeader>()
                .HasOne(ph => ph.PaymentMethod)
                .WithMany()
                .HasForeignKey(ph => ph.Payment_Method_Code)
                .HasPrincipalKey(p => p.Code);

            modelBuilder.Entity<PurchaseHeader>()
                .HasOne(ph => ph.Location)
                .WithMany()
                .HasForeignKey(ph => ph.Location_Code)
                .HasPrincipalKey(l => l.Code);

            modelBuilder.Entity<PurchaseHeader>()
                .HasOne(ph => ph.GeneralGroup)
                .WithMany()
                .HasForeignKey(ph => ph.General_Group_Code)
                .HasPrincipalKey(g => g.Code);

            modelBuilder.Entity<PurchaseHeader>()
                .HasOne(ph => ph.VatGroup)
                .WithMany()
                .HasForeignKey(ph => ph.VAT_Group_Code)
                .HasPrincipalKey(v => v.Code);

            modelBuilder.Entity<PurchaseLine>()
                .HasOne(pl => pl.ProductGroup)
                .WithMany()
                .HasForeignKey(pl => pl.Product_Group_Code)
                .HasPrincipalKey(pg => pg.Code);

            modelBuilder.Entity<PurchaseLine>()
                .HasOne(pl => pl.PurchaseHeader)
                .WithMany()
                .HasForeignKey(pl => new { pl.Document_Type, pl.Document_No })
                .HasPrincipalKey(ph => new { ph.Document_Type, ph.No_ });

            modelBuilder.Entity<NumberSeriesLine>()
                .HasOne(l => l.NumberSeries)
                .WithMany()
                .HasForeignKey(l => l.SeriesCode)
                .HasPrincipalKey(n => n.Code);

            modelBuilder.Entity<GeneralPostingSetup>()
                .HasKey(g => new { g.General_Group_Code, g.Product_Group_Code });

            modelBuilder.Entity<GeneralPostingSetup>()
                .HasOne(g => g.GeneralGroup)
                .WithMany()
                .HasForeignKey(g => g.General_Group_Code)
                .HasPrincipalKey(gg => gg.Code);

            modelBuilder.Entity<GeneralPostingSetup>()
                .HasOne(g => g.ProductGroup)
                .WithMany()
                .HasForeignKey(g => g.Product_Group_Code)
                .HasPrincipalKey(pg => pg.Code);

            modelBuilder.Entity<GeneralPostingSetup>()
                .HasOne(g => g.SalesAccount)
                .WithMany()
                .HasForeignKey(g => g.Sales_Account)
                .HasPrincipalKey(a => a.Account_No);

            modelBuilder.Entity<GeneralPostingSetup>()
                .HasOne(g => g.SalesCreditMemoAccount)
                .WithMany()
                .HasForeignKey(g => g.Sales_Credit_Memo_Account)
                .HasPrincipalKey(a => a.Account_No);

            modelBuilder.Entity<GeneralPostingSetup>()
                .HasOne(g => g.COGSAccount)
                .WithMany()
                .HasForeignKey(g => g.COGS_Account)
                .HasPrincipalKey(a => a.Account_No);

            modelBuilder.Entity<GeneralPostingSetup>()
                .HasOne(g => g.InventoryAccount)
                .WithMany()
                .HasForeignKey(g => g.Inventory_Account)
                .HasPrincipalKey(a => a.Account_No);

            modelBuilder.Entity<GeneralPostingSetup>()
                .HasOne(g => g.PurchaseAccount)
                .WithMany()
                .HasForeignKey(g => g.Purchase_Account)
                .HasPrincipalKey(a => a.Account_No);

            modelBuilder.Entity<GeneralPostingSetup>()
                .HasOne(g => g.RoundingAccount)
                .WithMany()
                .HasForeignKey(g => g.Rounding_Account)
                .HasPrincipalKey(a => a.Account_No);

            modelBuilder.Entity<GeneralPostingSetup>()
                .HasOne(g => g.AdjustedCostAccount)
                .WithMany()
                .HasForeignKey(g => g.Adjusted_Cost_Account)
                .HasPrincipalKey(a => a.Account_No);

            modelBuilder.Entity<GLEntry>()
                .HasOne(g => g.Account)
                .WithMany()
                .HasForeignKey(g => g.Account_No)
                .HasPrincipalKey(a => a.Account_No);

            modelBuilder.Entity<VendorPostingGroup>()
                .HasOne(g => g.PayablesAccount)
                .WithMany()
                .HasForeignKey(g => g.Payables_Account)
                .HasPrincipalKey(a => a.Account_No);

            modelBuilder.Entity<PostedPurchaseInvoiceHeader>()
                .HasOne(h => h.BuyFromVendor)
                .WithMany()
                .HasForeignKey(h => h.Buy_from_Vendor_No)
                .HasPrincipalKey(v => v.No_);

            modelBuilder.Entity<PostedPurchaseInvoiceHeader>()
                .HasOne(h => h.PayToVendor)
                .WithMany()
                .HasForeignKey(h => h.Pay_to_Vendor_No)
                .HasPrincipalKey(v => v.No_);

            modelBuilder.Entity<PostedPurchaseInvoiceHeader>()
                .HasOne(h => h.GeneralGroup)
                .WithMany()
                .HasForeignKey(h => h.General_Group_Code)
                .HasPrincipalKey(g => g.Code);

            modelBuilder.Entity<PostedPurchaseInvoiceHeader>()
                .HasOne(h => h.VatGroup)
                .WithMany()
                .HasForeignKey(h => h.VAT_Group_Code)
                .HasPrincipalKey(v => v.Code);

            modelBuilder.Entity<PostedPurchaseInvoiceLine>()
                .HasKey(l => new { l.Document_No, l.Line_No });

            modelBuilder.Entity<PostedPurchaseInvoiceLine>()
                .HasOne(l => l.PostedPurchaseInvoiceHeader)
                .WithMany()
                .HasForeignKey(l => l.Document_No)
                .HasPrincipalKey(h => h.Document_No);

            modelBuilder.Entity<PostedPurchaseInvoiceLine>()
                .HasOne(l => l.ProductGroup)
                .WithMany()
                .HasForeignKey(l => l.Product_Group_Code)
                .HasPrincipalKey(pg => pg.Code);

            modelBuilder.Entity<PostedPurchaseInvoiceLine>()
                .HasOne(l => l.VatProdPostingGroup)
                .WithMany()
                .HasForeignKey(l => l.VAT_Prod_Posting_Group)
                .HasPrincipalKey(v => v.Code);

            modelBuilder.Entity<VATPostingSetup>()
                .HasKey(v => new { v.Tax_Territory_Code, v.Product_VAT_Group_Code });

            modelBuilder.Entity<VATPostingSetup>()
                .HasOne(v => v.GeneralGroup)
                .WithMany()
                .HasForeignKey(v => v.Tax_Territory_Code)
                .HasPrincipalKey(gg => gg.Code);

            modelBuilder.Entity<VATPostingSetup>()
                .HasOne(v => v.ProductVatGroup)
                .WithMany()
                .HasForeignKey(v => v.Product_VAT_Group_Code)
                .HasPrincipalKey(vg => vg.Code);

            modelBuilder.Entity<VATPostingSetup>()
                .HasOne(v => v.SalesVATAccount)
                .WithMany()
                .HasForeignKey(v => v.Sales_VAT_Account)
                .HasPrincipalKey(a => a.Account_No);

            modelBuilder.Entity<VATPostingSetup>()
                .HasOne(v => v.PurchaseVATAccount)
                .WithMany()
                .HasForeignKey(v => v.Purchase_VAT_Account)
                .HasPrincipalKey(a => a.Account_No);

            modelBuilder.Entity<CustomerPostingGroup>()
                .HasOne(g => g.ReceivablesAccount)
                .WithMany()
                .HasForeignKey(g => g.Receivables_Account)
                .HasPrincipalKey(a => a.Account_No);

            modelBuilder.Entity<SalesInvoiceHeader>()
                .HasKey(s => new { s.Document_Type, s.Document_No });

            modelBuilder.Entity<SalesInvoiceHeader>()
                .HasOne(s => s.GeneralGroup)
                .WithMany()
                .HasForeignKey(s => s.General_Group_Code)
                .HasPrincipalKey(g => g.Code);

            modelBuilder.Entity<SalesInvoiceHeader>()
                .HasOne(s => s.VatGroup)
                .WithMany()
                .HasForeignKey(s => s.VAT_Group_Code)
                .HasPrincipalKey(v => v.Code);

            modelBuilder.Entity<SalesInvoiceHeader>()
                .HasOne(s => s.Customer)
                .WithMany()
                .HasForeignKey(s => s.Customer_No)
                .HasPrincipalKey(c => c.CustomerNo);

            modelBuilder.Entity<SalesInvoiceHeader>()
                .HasOne(s => s.PaymentTerm)
                .WithMany()
                .HasForeignKey(s => s.Payment_Terms_Code)
                .HasPrincipalKey(p => p.Code);

            modelBuilder.Entity<SalesInvoiceHeader>()
                .HasOne(s => s.PaymentMethod)
                .WithMany()
                .HasForeignKey(s => s.Payment_Method_Code)
                .HasPrincipalKey(p => p.Code);

            modelBuilder.Entity<SalesInvoiceHeader>()
                .HasOne(s => s.Location)
                .WithMany()
                .HasForeignKey(s => s.Location_Code)
                .HasPrincipalKey(l => l.Code);

            modelBuilder.Entity<SalesInvoiceLine>()
                .HasKey(l => new { l.Document_Type, l.Document_No, l.Line_No });

            modelBuilder.Entity<SalesInvoiceLine>()
                .HasOne(l => l.SalesInvoiceHeader)
                .WithMany()
                .HasForeignKey(l => new { l.Document_Type, l.Document_No })
                .HasPrincipalKey(h => new { h.Document_Type, h.Document_No });

            modelBuilder.Entity<SalesInvoiceLine>()
                .HasOne(l => l.ProductGroup)
                .WithMany()
                .HasForeignKey(l => l.Product_Group_Code)
                .HasPrincipalKey(pg => pg.Code);

            modelBuilder.Entity<PostedSalesInvoiceHeader>()
                .HasOne(s => s.GeneralGroup)
                .WithMany()
                .HasForeignKey(s => s.General_Group_Code)
                .HasPrincipalKey(g => g.Code);

            modelBuilder.Entity<PostedSalesInvoiceHeader>()
                .HasOne(s => s.VatGroup)
                .WithMany()
                .HasForeignKey(s => s.VAT_Group_Code)
                .HasPrincipalKey(v => v.Code);

            modelBuilder.Entity<PostedSalesInvoiceLine>()
                .HasKey(l => new { l.Document_No, l.Line_No });

            modelBuilder.Entity<PostedSalesInvoiceLine>()
                .HasOne(l => l.PostedSalesInvoiceHeader)
                .WithMany()
                .HasForeignKey(l => l.Document_No)
                .HasPrincipalKey(h => h.Document_No);

            modelBuilder.Entity<PostedSalesInvoiceLine>()
                .HasOne(l => l.ProductGroup)
                .WithMany()
                .HasForeignKey(l => l.Product_Group_Code)
                .HasPrincipalKey(pg => pg.Code);

            // A number series is assigned per branch, location and document kind.
            modelBuilder.Entity<BranchNoSeriesSetup>()
                .HasKey(setup => new { setup.Branch_ID, setup.Location_Code, setup.Register_Code });

            modelBuilder.Entity<BranchNoSeriesSetup>()
                .HasOne(setup => setup.NumberSeries)
                .WithMany()
                .HasForeignKey(setup => setup.No_Series_Code)
                .HasPrincipalKey(series => series.Code);

            // Users: who may work where, which roles they hold and the per-user exceptions
            // to what their roles allow. Every link table is keyed by its pair.
            modelBuilder.Entity<UserLocation>()
                .HasKey(l => new { l.User_Id, l.Location_Code });

            modelBuilder.Entity<UserLocation>()
                .HasOne(l => l.User)
                .WithMany()
                .HasForeignKey(l => l.User_Id);

            modelBuilder.Entity<UserRole>()
                .HasKey(r => new { r.User_Id, r.Role_Code });

            modelBuilder.Entity<UserRole>()
                .HasOne(r => r.User)
                .WithMany()
                .HasForeignKey(r => r.User_Id);

            modelBuilder.Entity<UserRole>()
                .HasOne(r => r.Role)
                .WithMany()
                .HasForeignKey(r => r.Role_Code)
                .HasPrincipalKey(role => role.Code);

            modelBuilder.Entity<RolePermission>()
                .HasKey(r => new { r.Role_Code, r.Permission_Code });

            modelBuilder.Entity<RolePermission>()
                .HasOne(r => r.Role)
                .WithMany()
                .HasForeignKey(r => r.Role_Code)
                .HasPrincipalKey(role => role.Code);

            modelBuilder.Entity<RolePermission>()
                .HasOne(r => r.Permission)
                .WithMany()
                .HasForeignKey(r => r.Permission_Code)
                .HasPrincipalKey(permission => permission.Code);

            modelBuilder.Entity<UserPermission>()
                .HasKey(p => new { p.User_Id, p.Permission_Code });

            modelBuilder.Entity<UserPermission>()
                .HasOne(p => p.User)
                .WithMany()
                .HasForeignKey(p => p.User_Id);

            modelBuilder.Entity<UserPermission>()
                .HasOne(p => p.Permission)
                .WithMany()
                .HasForeignKey(p => p.Permission_Code)
                .HasPrincipalKey(permission => permission.Code);

            // The application frame: roles, the menu each role sees and the home widgets
            // each role gets. All link tables are keyed by their pair.
            modelBuilder.Entity<RoleMenuItem>()
                .HasKey(r => new { r.Role_Code, r.Menu_Item_Code });

            modelBuilder.Entity<RoleMenuItem>()
                .HasOne(r => r.Role)
                .WithMany()
                .HasForeignKey(r => r.Role_Code)
                .HasPrincipalKey(role => role.Code);

            modelBuilder.Entity<RoleMenuItem>()
                .HasOne(r => r.MenuItem)
                .WithMany()
                .HasForeignKey(r => r.Menu_Item_Code)
                .HasPrincipalKey(m => m.Code);

            modelBuilder.Entity<RoleHomeWidget>()
                .HasKey(r => new { r.Role_Code, r.Widget_Code });

            modelBuilder.Entity<RoleHomeWidget>()
                .HasOne(r => r.Role)
                .WithMany()
                .HasForeignKey(r => r.Role_Code)
                .HasPrincipalKey(role => role.Code);

            modelBuilder.Entity<RoleHomeWidget>()
                .HasOne(r => r.HomeWidget)
                .WithMany()
                .HasForeignKey(r => r.Widget_Code)
                .HasPrincipalKey(w => w.Code);

            // The goods receipt: header keyed by Receipt_No, lines by (Receipt_No, Line_No),
            // the same shape the posted invoice pair uses.
            modelBuilder.Entity<PurchaseReceiptHeader>()
                .HasOne(r => r.BuyFromVendor)
                .WithMany()
                .HasForeignKey(r => r.Buy_from_Vendor_No)
                .HasPrincipalKey(v => v.No_);

            modelBuilder.Entity<PurchaseReceiptHeader>()
                .HasOne(r => r.Location)
                .WithMany()
                .HasForeignKey(r => r.Location_Code)
                .HasPrincipalKey(l => l.Code);

            modelBuilder.Entity<PurchaseReceiptLine>()
                .HasKey(l => new { l.Receipt_No, l.Line_No });

            modelBuilder.Entity<PurchaseReceiptLine>()
                .HasOne(l => l.PurchaseReceiptHeader)
                .WithMany()
                .HasForeignKey(l => l.Receipt_No)
                .HasPrincipalKey(h => h.Receipt_No);

            modelBuilder.Entity<PurchaseReceiptLine>()
                .HasOne(l => l.Location)
                .WithMany()
                .HasForeignKey(l => l.Location_Code)
                .HasPrincipalKey(l => l.Code);

            // The goods shipment mirrors the receipt: header keyed by Shipment_No, lines by
            // (Shipment_No, Line_No).
            modelBuilder.Entity<SalesShipmentHeader>()
                .HasOne(s => s.Location)
                .WithMany()
                .HasForeignKey(s => s.Location_Code)
                .HasPrincipalKey(l => l.Code);

            modelBuilder.Entity<SalesShipmentLine>()
                .HasKey(l => new { l.Shipment_No, l.Line_No });

            modelBuilder.Entity<SalesShipmentLine>()
                .HasOne(l => l.SalesShipmentHeader)
                .WithMany()
                .HasForeignKey(l => l.Shipment_No)
                .HasPrincipalKey(h => h.Shipment_No);

            modelBuilder.Entity<SalesShipmentLine>()
                .HasOne(l => l.Location)
                .WithMany()
                .HasForeignKey(l => l.Location_Code)
                .HasPrincipalKey(l => l.Code);

            // Service documents are shaped like the sales ones: the open pair keyed by
            // (Document_Type, Document_No), the posted pair by Document_No. VIN is what they
            // have on top of sales - the vehicle being serviced.
            modelBuilder.Entity<ServiceHeader>()
                .HasKey(s => new { s.Document_Type, s.Document_No });

            modelBuilder.Entity<ServiceHeader>()
                .HasOne(s => s.Vehicle)
                .WithMany()
                .HasForeignKey(s => s.VIN)
                .HasPrincipalKey(v => v.VIN);

            modelBuilder.Entity<ServiceHeader>()
                .HasOne(s => s.Customer)
                .WithMany()
                .HasForeignKey(s => s.Customer_No)
                .HasPrincipalKey(c => c.CustomerNo);

            modelBuilder.Entity<ServiceHeader>()
                .HasOne(s => s.GeneralGroup)
                .WithMany()
                .HasForeignKey(s => s.General_Group_Code)
                .HasPrincipalKey(g => g.Code);

            modelBuilder.Entity<ServiceHeader>()
                .HasOne(s => s.VatGroup)
                .WithMany()
                .HasForeignKey(s => s.VAT_Group_Code)
                .HasPrincipalKey(v => v.Code);

            modelBuilder.Entity<ServiceHeader>()
                .HasOne(s => s.PaymentTerm)
                .WithMany()
                .HasForeignKey(s => s.Payment_Terms_Code)
                .HasPrincipalKey(p => p.Code);

            modelBuilder.Entity<ServiceHeader>()
                .HasOne(s => s.PaymentMethod)
                .WithMany()
                .HasForeignKey(s => s.Payment_Method_Code)
                .HasPrincipalKey(p => p.Code);

            modelBuilder.Entity<ServiceHeader>()
                .HasOne(s => s.Location)
                .WithMany()
                .HasForeignKey(s => s.Location_Code)
                .HasPrincipalKey(l => l.Code);

            modelBuilder.Entity<ServiceLine>()
                .HasKey(l => new { l.Document_Type, l.Document_No, l.Line_No });

            modelBuilder.Entity<ServiceLine>()
                .HasOne(l => l.ServiceHeader)
                .WithMany()
                .HasForeignKey(l => new { l.Document_Type, l.Document_No })
                .HasPrincipalKey(h => new { h.Document_Type, h.Document_No });

            modelBuilder.Entity<ServiceLine>()
                .HasOne(l => l.ProductGroup)
                .WithMany()
                .HasForeignKey(l => l.Product_Group_Code)
                .HasPrincipalKey(pg => pg.Code);

            modelBuilder.Entity<PostedServiceHeader>()
                .HasOne(s => s.Vehicle)
                .WithMany()
                .HasForeignKey(s => s.VIN)
                .HasPrincipalKey(v => v.VIN);

            modelBuilder.Entity<PostedServiceHeader>()
                .HasOne(s => s.GeneralGroup)
                .WithMany()
                .HasForeignKey(s => s.General_Group_Code)
                .HasPrincipalKey(g => g.Code);

            modelBuilder.Entity<PostedServiceHeader>()
                .HasOne(s => s.VatGroup)
                .WithMany()
                .HasForeignKey(s => s.VAT_Group_Code)
                .HasPrincipalKey(v => v.Code);

            modelBuilder.Entity<PostedServiceLine>()
                .HasKey(l => new { l.Document_No, l.Line_No });

            modelBuilder.Entity<PostedServiceLine>()
                .HasOne(l => l.PostedServiceHeader)
                .WithMany()
                .HasForeignKey(l => l.Document_No)
                .HasPrincipalKey(h => h.Document_No);

            modelBuilder.Entity<PostedServiceLine>()
                .HasOne(l => l.ProductGroup)
                .WithMany()
                .HasForeignKey(l => l.Product_Group_Code)
                .HasPrincipalKey(pg => pg.Code);

            modelBuilder.Entity<ChartOfAccounts>()
                .HasOne(a => a.VatGroup)
                .WithMany()
                .HasForeignKey(a => a.VAT_Group_Code)
                .HasPrincipalKey(v => v.Code);

            modelBuilder.Entity<Labor>()
                .HasOne(l => l.VatGroup)
                .WithMany()
                .HasForeignKey(l => l.VAT_Group_Code)
                .HasPrincipalKey(v => v.Code);

            modelBuilder.Entity<Labor>()
                .HasOne(l => l.ProductGroup)
                .WithMany()
                .HasForeignKey(l => l.Product_Group_Code)
                .HasPrincipalKey(pg => pg.Code);

            modelBuilder.Entity<ItemLedgerEntry>()
                .HasOne(e => e.Item)
                .WithMany()
                .HasForeignKey(e => e.Item_No)
                .HasPrincipalKey(i => i.Code);

            modelBuilder.Entity<ItemLedgerEntry>()
                .HasOne(e => e.Location)
                .WithMany()
                .HasForeignKey(e => e.Location_Code)
                .HasPrincipalKey(l => l.Code);

            modelBuilder.Entity<ReservationEntry>()
                .HasOne(e => e.Item)
                .WithMany()
                .HasForeignKey(e => e.Item_No)
                .HasPrincipalKey(i => i.Code);

            modelBuilder.Entity<RequirementWorksheetLine>()
                .HasKey(l => new { l.Worksheet_Code, l.Line_No });

            modelBuilder.Entity<RequirementWorksheetLine>()
                .HasOne(l => l.Item)
                .WithMany()
                .HasForeignKey(l => l.Item_No)
                .HasPrincipalKey(i => i.Code);

            modelBuilder.Entity<ItemApplicationEntry>()
                .HasOne(e => e.OutboundItemLedgerEntry)
                .WithMany()
                .HasForeignKey(e => e.Outbound_Entry_No)
                .HasPrincipalKey(e => e.Entry_No);

            modelBuilder.Entity<ItemApplicationEntry>()
                .HasOne(e => e.InboundItemLedgerEntry)
                .WithMany()
                .HasForeignKey(e => e.Inbound_Entry_No)
                .HasPrincipalKey(e => e.Entry_No);

            // Both halves of the catalogue are keyed by make first: a part number alone
            // does not identify a part, only a number within one manufacturer's scheme.
            modelBuilder.Entity<ItemMaster>()
                .HasKey(m => new { m.Make_Code, m.No_ });

            modelBuilder.Entity<ItemMasterPrice>()
                .HasKey(p => new { p.Make_Code, p.Item_No, p.Item_Price_Category, p.Valid_From_Date });

            modelBuilder.Entity<ItemGroup>()
                .HasKey(g => new { g.Make_Code, g.Code });

            // The key is the whole of what selects a rule: the target field, the make, the
            // group of parts, the price band it starts at and the day it takes effect.
            modelBuilder.Entity<ItemFilePriceCalc>()
                .HasKey(c => new
                {
                    c.Item_Price_Base, c.Make_Code, c.Item_Group, c.From_Old_Price, c.Valid_From_Date
                });

            modelBuilder.Entity<ItemSalesPriceCalc>()
                .HasKey(c => new
                {
                    c.Item_Sales_Price_Group, c.Make_Code, c.Purch_Order_Type, c.Item_Group,
                    c.From_Sales_Price, c.Valid_From_Date, c.Price_Selection
                });

            modelBuilder.Entity<MasterDefault>()
                .HasKey(d => new { d.Make_Code, d.Record_Type, d.Field_Name });

            modelBuilder.Entity<MasterValueConvert>()
                .HasKey(c => new
                {
                    c.Make_Code, c.Record_Type, c.Field_Name, c.Source_Field, c.Master_Value
                });
        }
    }
}
