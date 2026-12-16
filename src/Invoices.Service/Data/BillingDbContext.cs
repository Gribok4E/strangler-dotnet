using Microsoft.EntityFrameworkCore;

namespace Invoices.Service.Data;

/// <summary>Maps the invoice tables of the shared legacy database.</summary>
/// <remarks>The schema is owned by the scripts in <c>db/</c>. Do not add EF Core migrations here.</remarks>
public sealed class BillingDbContext(DbContextOptions<BillingDbContext> options) : DbContext(options)
{
    public DbSet<Customer> Customers => Set<Customer>();

    public DbSet<Invoice> Invoices => Set<Invoice>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Customer>(customer =>
        {
            customer.ToTable("Customers", "dbo");
            customer.HasKey(c => c.Id);
            customer.Property(c => c.Id).HasColumnName("CustomerId");
            customer.Property(c => c.Name).HasMaxLength(100);
            customer.Property(c => c.TaxRatePercent).HasPrecision(5, 2);
        });

        modelBuilder.Entity<Invoice>(invoice =>
        {
            invoice.ToTable("Invoices", "dbo");
            invoice.HasKey(i => i.Id);
            invoice.Property(i => i.Id).HasColumnName("InvoiceId");
            invoice.Property(i => i.Number).HasMaxLength(20).IsUnicode(false);
            invoice.Property(i => i.Status)
                .HasConversion(status => InvoiceStatusCodes.ToCode(status), code => InvoiceStatusCodes.FromCode(code))
                .HasColumnType("char(1)");
            invoice.Property(i => i.TaxRate).HasPrecision(5, 2);
            invoice.Property(i => i.Subtotal).HasPrecision(18, 2);
            invoice.Property(i => i.Tax).HasPrecision(18, 2);
            invoice.Property(i => i.Total).HasPrecision(18, 2);
            invoice.Property(i => i.CreatedAt).HasPrecision(0).HasDefaultValueSql("SYSUTCDATETIME()");
            invoice.Property(i => i.PaidAt).HasPrecision(0);
            invoice.HasOne(i => i.Customer).WithMany().HasForeignKey(i => i.CustomerId);
            invoice.HasMany(i => i.Lines).WithOne().HasForeignKey(l => l.InvoiceId);
        });

        modelBuilder.Entity<InvoiceLine>(line =>
        {
            line.ToTable("InvoiceLines", "dbo");
            line.HasKey(l => new { l.InvoiceId, l.LineNo });
            line.Property(l => l.Description).HasMaxLength(200);
            line.Property(l => l.UnitPrice).HasPrecision(18, 2);
            line.Property(l => l.LineTotal).HasPrecision(18, 2);
        });
    }
}
