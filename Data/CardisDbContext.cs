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

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Customer>()
                .HasOne(c => c.Address)
                .WithMany()
                .HasForeignKey(c => c.address_id)
                .HasPrincipalKey(a => a.ID);
        }
    }
}