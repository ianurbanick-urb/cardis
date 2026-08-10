using CARDIS.Models;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Data
{
    public class CardisDbContext : DbContext
    {
        public CardisDbContext(DbContextOptions<CardisDbContext> options)
            : base(options)
        {
        }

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
        public DbSet<NoSeriesSetup> NoSeriesSetups { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Customer>()
                .HasOne(c => c.Address)
                .WithMany()
                .HasForeignKey(c => c.address_id)
                .HasPrincipalKey(a => a.ID);

            modelBuilder.Entity<Customer>()
                .HasOne(c => c.Salesperson)
                .WithMany()
                .HasForeignKey(c => c.SalespersonCode)
                .HasPrincipalKey(s => s.code);

            modelBuilder.Entity<Customer>()
                .HasOne(c => c.Language)
                .WithMany()
                .HasForeignKey(c => c.LanguageCode)
                .HasPrincipalKey(l => l.code);

            modelBuilder.Entity<Address>()
                .HasOne(a => a.Country)
                .WithMany()
                .HasForeignKey(a => a.country_code)
                .HasPrincipalKey(c => c.code);

            modelBuilder.Entity<Address>()
                .HasOne(a => a.PostCode)
                .WithMany()
                .HasForeignKey(a => a.post_code)
                .HasPrincipalKey(p => p.code);

            modelBuilder.Entity<PostCode>()
                .HasOne(p => p.Country)
                .WithMany()
                .HasForeignKey(p => p.country_code)
                .HasPrincipalKey(c => c.code);

            modelBuilder.Entity<Customer>()
                .HasOne(c => c.PaymentTerm)
                .WithMany()
                .HasForeignKey(c => c.PaymentTermsCode)
                .HasPrincipalKey(p => p.code);

            modelBuilder.Entity<Customer>()
                .HasOne(c => c.PaymentMethod)
                .WithMany()
                .HasForeignKey(c => c.PaymentMethodCode)
                .HasPrincipalKey(p => p.code);

            modelBuilder.Entity<Customer>()
                .HasOne(c => c.Title)
                .WithMany()
                .HasForeignKey(c => c.TitleCode)
                .HasPrincipalKey(t => t.code);

            modelBuilder.Entity<Customer>()
                .HasOne(c => c.CustomerPostingGroupLookup)
                .WithMany()
                .HasForeignKey(c => c.CustomerPostingGroup)
                .HasPrincipalKey(g => g.code);

            modelBuilder.Entity<Customer>()
                .HasOne(c => c.CustomerType)
                .WithMany()
                .HasForeignKey(c => c.CustomerTypeCode)
                .HasPrincipalKey(t => t.code);

            modelBuilder.Entity<CustomerType>()
                .HasOne(t => t.GeneralGroup)
                .WithMany()
                .HasForeignKey(t => t.gen_group_code)
                .HasPrincipalKey(g => g.code);

            modelBuilder.Entity<CustomerType>()
                .HasOne(t => t.VatGroup)
                .WithMany()
                .HasForeignKey(t => t.vat_group_code)
                .HasPrincipalKey(v => v.code);

            modelBuilder.Entity<Customer>()
                .HasOne(c => c.GeneralGroup)
                .WithMany()
                .HasForeignKey(c => c.GeneralGroupCode)
                .HasPrincipalKey(g => g.code);

            modelBuilder.Entity<Customer>()
                .HasOne(c => c.VatGroup)
                .WithMany()
                .HasForeignKey(c => c.VATGroupCode)
                .HasPrincipalKey(v => v.code);

            modelBuilder.Entity<AddressLink>()
                .HasKey(al => new { al.address_id, al.link_type_code, al.entity_id });

            modelBuilder.Entity<AddressLink>()
                .HasOne(al => al.Address)
                .WithMany()
                .HasForeignKey(al => al.address_id)
                .HasPrincipalKey(a => a.ID);

            modelBuilder.Entity<AddressLink>()
                .HasOne(al => al.AddressLinkType)
                .WithMany()
                .HasForeignKey(al => al.link_type_code)
                .HasPrincipalKey(t => t.code);

            modelBuilder.Entity<AddressLink>()
                .HasOne(al => al.AddressType)
                .WithMany()
                .HasForeignKey(al => al.AddressTypeCode)
                .HasPrincipalKey(t => t.AddressTypeCode);

            modelBuilder.Entity<Vehicle>()
                .HasOne(v => v.Make)
                .WithMany()
                .HasForeignKey(v => v.Make_Code)
                .HasPrincipalKey(m => m.code);

            modelBuilder.Entity<Vehicle>()
                .HasOne(v => v.Model)
                .WithMany()
                .HasForeignKey(v => v.Model_No)
                .HasPrincipalKey(m => m.Code);

            modelBuilder.Entity<Vehicle>()
                .HasOne(v => v.Vendor)
                .WithMany()
                .HasForeignKey(v => v.Vendor_No)
                .HasPrincipalKey(vn => vn.No);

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
                .HasPrincipalKey(v => v.code);

            modelBuilder.Entity<VehicleModel>()
                .HasOne(m => m.ProductGroup)
                .WithMany()
                .HasForeignKey(m => m.Product_Group)
                .HasPrincipalKey(pg => pg.Code);

            modelBuilder.Entity<VehicleModel>()
                .HasOne(m => m.VatGroup)
                .WithMany()
                .HasForeignKey(m => m.VAT_Group)
                .HasPrincipalKey(v => v.code);

            modelBuilder.Entity<VehicleModel>()
                .HasOne(m => m.MakeLookup)
                .WithMany()
                .HasForeignKey(m => m.Make)
                .HasPrincipalKey(mk => mk.code);

            modelBuilder.Entity<Item>()
                .HasOne(i => i.ProductGroup)
                .WithMany()
                .HasForeignKey(i => i.Product_Group)
                .HasPrincipalKey(pg => pg.Code);

            modelBuilder.Entity<Item>()
                .HasOne(i => i.VatGroup)
                .WithMany()
                .HasForeignKey(i => i.VAT_Group)
                .HasPrincipalKey(v => v.code);

            modelBuilder.Entity<WorldManufacturerCode>()
                .HasOne(w => w.MakeLookup)
                .WithMany()
                .HasForeignKey(w => w.Make)
                .HasPrincipalKey(m => m.code);

            modelBuilder.Entity<WorldManufacturerCode>()
                .HasOne(w => w.DefaultModel)
                .WithMany()
                .HasForeignKey(w => w.Default_Model)
                .HasPrincipalKey(m => m.Code);

            modelBuilder.Entity<Vendor>()
                .HasOne(v => v.PaymentTerm)
                .WithMany()
                .HasForeignKey(v => v.PaymentTermsCode)
                .HasPrincipalKey(p => p.code);

            modelBuilder.Entity<Vendor>()
                .HasOne(v => v.PaymentMethod)
                .WithMany()
                .HasForeignKey(v => v.PaymentMethodCode)
                .HasPrincipalKey(p => p.code);

            modelBuilder.Entity<Vendor>()
                .HasOne(v => v.Language)
                .WithMany()
                .HasForeignKey(v => v.LanguageCode)
                .HasPrincipalKey(l => l.code);

            modelBuilder.Entity<Vendor>()
                .HasOne(v => v.VatGroup)
                .WithMany()
                .HasForeignKey(v => v.VATGroupCode)
                .HasPrincipalKey(vg => vg.code);

            modelBuilder.Entity<Vendor>()
                .HasOne(v => v.Address)
                .WithMany()
                .HasForeignKey(v => v.address_id)
                .HasPrincipalKey(a => a.ID);

            modelBuilder.Entity<Vendor>()
                .HasOne(v => v.GeneralGroup)
                .WithMany()
                .HasForeignKey(v => v.GeneralGroupCode)
                .HasPrincipalKey(g => g.code);

            modelBuilder.Entity<PurchaseLine>()
                .HasKey(pl => new { pl.Document_Type, pl.Document_No, pl.Line_No });

            modelBuilder.Entity<PurchaseHeader>()
                .HasKey(ph => new { ph.Document_Type, ph.No_ });

            modelBuilder.Entity<PurchaseHeader>()
                .HasOne(ph => ph.BuyFromVendor)
                .WithMany()
                .HasForeignKey(ph => ph.Buy_from_Vendor_No)
                .HasPrincipalKey(v => v.No);

            modelBuilder.Entity<PurchaseHeader>()
                .HasOne(ph => ph.PayToVendor)
                .WithMany()
                .HasForeignKey(ph => ph.Pay_to_Vendor_No)
                .HasPrincipalKey(v => v.No);

            modelBuilder.Entity<PurchaseHeader>()
                .HasOne(ph => ph.PaymentTerm)
                .WithMany()
                .HasForeignKey(ph => ph.Payment_Terms_Code)
                .HasPrincipalKey(p => p.code);

            modelBuilder.Entity<PurchaseHeader>()
                .HasOne(ph => ph.PaymentMethod)
                .WithMany()
                .HasForeignKey(ph => ph.Payment_Method_Code)
                .HasPrincipalKey(p => p.code);

            modelBuilder.Entity<PurchaseHeader>()
                .HasOne(ph => ph.Location)
                .WithMany()
                .HasForeignKey(ph => ph.Location_Code)
                .HasPrincipalKey(l => l.Code);

            modelBuilder.Entity<PurchaseLine>()
                .HasOne(pl => pl.PurchaseHeader)
                .WithMany()
                .HasForeignKey(pl => new { pl.Document_Type, pl.Document_No })
                .HasPrincipalKey(ph => new { ph.Document_Type, ph.No_ });

            modelBuilder.Entity<NoSeriesSetup>()
                .HasKey(s => new { s.Branch_ID, s.Location, s.Document_Type });
        }
    }
}