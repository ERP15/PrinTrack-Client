using Microsoft.EntityFrameworkCore;
using PrintTrack.Models;

namespace PrintTrack.Data

{
    public class ApplicationDBContext : DbContext
    {
        public ApplicationDBContext(DbContextOptions<ApplicationDBContext> Options) : base(Options)
        {
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<Models.Inventory>()
               .HasOne(i => i.CategoryNavigation)
               .WithMany()
               .HasForeignKey(i => i.CategoryID)
               .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Models.Inventory>()
                .HasIndex(i => i.VariantKey)
                .IsUnique();


            modelBuilder.Entity<Models.SalesDetails>()
             .HasOne(sd => sd.Item)
             .WithMany()
             .HasForeignKey(sd => sd.ItemID)
             .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<Models.SalesDetails>()
             .HasOne(sd => sd.Sale)
             .WithMany(s => s.SalesDetails)
             .HasForeignKey(sd => sd.SaleID)
             .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<Models.Sales>()
             .HasOne(s => s.ProcessedByUser)
             .WithMany()
             .HasForeignKey(s => s.ProcessedBy)
             .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Models.Sales>()
             .HasOne(s => s.ApprovedByUser)
             .WithMany()
             .HasForeignKey(s => s.ApprovedByUserId)
             .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<Models.Sales>()
                .HasIndex(s => s.ApprovalStatus);

            modelBuilder.Entity<Models.Sales>()
                .HasIndex(s => s.ProcessedBy);

            modelBuilder.Entity<Models.Sales>()
                .HasIndex(s => new { s.IdempotencyKey, s.ProcessedBy })
                .IsUnique();

            modelBuilder.Entity<Models.ServicePrice>()
                .HasIndex(sp => new { sp.ServiceType, sp.OptionKey })
                .IsUnique();

            modelBuilder.Entity<Models.ServicePrice>()
                .HasData(
                    new Models.ServicePrice { ServicePriceID = 1, ServiceType = "Printing", OptionKey = "Black & White", UnitPrice = 3.00m, IsActive = true },
                    new Models.ServicePrice { ServicePriceID = 2, ServiceType = "Printing", OptionKey = "Colored", UnitPrice = 2.50m, IsActive = false },
                    new Models.ServicePrice { ServicePriceID = 3, ServiceType = "Photocopy", OptionKey = "Black & White", UnitPrice = 2.00m, IsActive = true },
                    new Models.ServicePrice { ServicePriceID = 4, ServiceType = "Photocopy", OptionKey = "Colored", UnitPrice = 2.00m, IsActive = false },
                    new Models.ServicePrice { ServicePriceID = 5, ServiceType = "Lamination", OptionKey = "Default", UnitPrice = 5.00m, IsActive = true },
                    new Models.ServicePrice { ServicePriceID = 6, ServiceType = "Printing", OptionKey = "Colored - Low", UnitPrice = 5.00m, IsActive = true },
                    new Models.ServicePrice { ServicePriceID = 7, ServiceType = "Printing", OptionKey = "Colored - Medium", UnitPrice = 10.00m, IsActive = true },
                    new Models.ServicePrice { ServicePriceID = 8, ServiceType = "Printing", OptionKey = "Colored - Full", UnitPrice = 15.00m, IsActive = true },
                    new Models.ServicePrice { ServicePriceID = 9, ServiceType = "Photocopy", OptionKey = "Colored - Low", UnitPrice = 5.00m, IsActive = true },
                    new Models.ServicePrice { ServicePriceID = 10, ServiceType = "Photocopy", OptionKey = "Colored - Medium", UnitPrice = 10.00m, IsActive = true },
                    new Models.ServicePrice { ServicePriceID = 11, ServiceType = "Photocopy", OptionKey = "Colored - Full", UnitPrice = 15.00m, IsActive = true }
                );

            modelBuilder.Entity<Models.AuditLog>()
                .HasOne(log => log.User)
                .WithMany()
                .HasForeignKey(log => log.UserId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<Models.AuditLog>()
                .HasIndex(log => log.DateTime);

            modelBuilder.Entity<Models.AuditLog>()
                .HasIndex(log => log.EntityType);

            modelBuilder.Entity<Models.StockMovement>()
                .HasOne(sm => sm.Item)
                .WithMany()
                .HasForeignKey(sm => sm.ItemID)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<Models.StockMovement>()
                .HasOne(sm => sm.User)
                .WithMany()
                .HasForeignKey(sm => sm.UserId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<Models.StockMovement>()
                .HasOne(sm => sm.Sale)
                .WithMany()
                .HasForeignKey(sm => sm.SaleID)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<Models.StockMovement>()
                .HasIndex(sm => sm.CreatedAt);

            modelBuilder.Entity<Models.SaleReversal>()
                .HasOne(r => r.OriginalSale)
                .WithOne(s => s.Reversal)
                .HasForeignKey<Models.SaleReversal>(r => r.OriginalSaleID)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Models.SaleReversal>()
                .HasOne(r => r.ApprovedByUser)
                .WithMany()
                .HasForeignKey(r => r.ApprovedByUserId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Models.SaleReversal>()
                .HasIndex(r => r.OriginalSaleID)
                .IsUnique();

            modelBuilder.Entity<Models.CreditPayment>()
                .HasOne(p => p.Sale)
                .WithMany(s => s.CreditPayments)
                .HasForeignKey(p => p.SaleID)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Models.CreditPayment>()
                .HasOne(p => p.RecordedByUser)
                .WithMany()
                .HasForeignKey(p => p.RecordedByUserId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Models.CreditPayment>()
                .HasIndex(p => p.PaymentDate);

            modelBuilder.Entity<Models.CreditAdjustment>()
                .HasOne(a => a.Sale)
                .WithMany(s => s.CreditAdjustments)
                .HasForeignKey(a => a.SaleID)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Models.CreditAdjustment>()
                .HasOne(a => a.ApprovedByUser)
                .WithMany()
                .HasForeignKey(a => a.ApprovedByUserId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Models.CreditAdjustment>()
                .HasIndex(a => a.CreatedAt);

            modelBuilder.Entity<Models.SaleCancellationRequest>()
                .HasOne(r => r.Sale)
                .WithMany(s => s.CancellationRequests)
                .HasForeignKey(r => r.SaleID)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Models.SaleCancellationRequest>()
                .HasOne(r => r.RequestedByUser)
                .WithMany()
                .HasForeignKey(r => r.RequestedByUserId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Models.SaleCancellationRequest>()
                .HasOne(r => r.ReviewedByUser)
                .WithMany()
                .HasForeignKey(r => r.ReviewedByUserId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<Models.SaleCancellationRequest>()
                .HasIndex(r => r.SaleID);

            modelBuilder.Entity<Models.SaleCancellationRequest>()
                .HasIndex(r => r.Status);

            modelBuilder.Entity<Models.SaleCancellationRequest>()
                .HasIndex(r => r.RequestedAt);

            modelBuilder.Entity<Models.TrustedDevice>()
                .HasOne(td => td.User)
                .WithMany()
                .HasForeignKey(td => td.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<Models.TrustedDevice>()
                .HasIndex(td => td.TokenHash)
                .IsUnique();

            modelBuilder.Entity<Models.TrustedDevice>()
                .HasIndex(td => td.UserId);
        }

        public DbSet<Models.User> Users  { get; set; }
        public DbSet<Models.Inventory> Inventory { get; set; }
  
        public DbSet<Models.Sales> Sales { get; set; }

        public DbSet<Models.SalesDetails> SalesDetails { get; set; }
        public DbSet<Models.Category> Categories { get; set; }
        public DbSet<Models.ServicePrice> ServicePrices { get; set; }
        public DbSet<MFASettings> MFASettings { get; set; }

        public DbSet<MFAVerificationAttempt> MFAVerificationAttempts { get; set; }
        public DbSet<Models.AuditLog> AuditLogs { get; set; }
        public DbSet<Models.StockMovement> StockMovements { get; set; }
        public DbSet<Models.SaleReversal> SaleReversals { get; set; }
        public DbSet<Models.CreditPayment> CreditPayments { get; set; }
        public DbSet<Models.CreditAdjustment> CreditAdjustments { get; set; }
        public DbSet<Models.SaleCancellationRequest> SaleCancellationRequests { get; set; }
        public DbSet<Models.TrustedDevice> TrustedDevices { get; set; }

        public override int SaveChanges()
        {
            EnforceAuditLogImmutability();
            return base.SaveChanges();
        }

        public override int SaveChanges(bool acceptAllChangesOnSuccess)
        {
            EnforceAuditLogImmutability();
            return base.SaveChanges(acceptAllChangesOnSuccess);
        }

        public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            EnforceAuditLogImmutability();
            return base.SaveChangesAsync(cancellationToken);
        }

        public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
        {
            EnforceAuditLogImmutability();
            return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }

        private void EnforceAuditLogImmutability()
        {
            var hasIllegalAuditMutation = ChangeTracker.Entries<Models.AuditLog>()
                .Any(entry => entry.State == EntityState.Modified || entry.State == EntityState.Deleted);

            if (hasIllegalAuditMutation)
            {
                throw new InvalidOperationException("Audit logs are append-only and cannot be modified or deleted.");
            }
        }
    }
}
