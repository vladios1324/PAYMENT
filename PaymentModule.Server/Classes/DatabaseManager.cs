using Microsoft.EntityFrameworkCore;
using PaymentModule.Server.Models;

namespace PaymentModule.Server.Classes;

public class DatabaseManager : DbContext
{
    public DatabaseManager()
    {
    }

    public DatabaseManager(DbContextOptions<DatabaseManager> options) : base(options)
    {
    }

    public DbSet<Charge> Charges { get; set; }
    public DbSet<Payment> Payments { get; set; }
    public DbSet<Resident> Residents { get; set; }
    public DbSet<Role> Roles { get; set; }
    public DbSet<Tariff> Tariffs { get; set; }
    public DbSet<User> Users { get; set; }
    public DbSet<ResidentBalance> ResidentBalances { get; set; }

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        if (!optionsBuilder.IsConfigured)
        {
            optionsBuilder.UseMySql(
                "server=127.0.1.15;port=3306;database=dormitory_payments_db;user=root;password=;",
                ServerVersion.Parse("8.0.43-mysql"),
                mySql => mySql.EnableRetryOnFailure());
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.UseCollation("utf8mb4_unicode_ci").HasCharSet("utf8mb4");

        modelBuilder.Entity<Charge>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");

            entity.HasOne(d => d.CreatedByUser).WithMany(p => p.Charges)
                .OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("fk_charges_created_by");

            entity.HasOne(d => d.Resident).WithMany(p => p.Charges)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("fk_charges_resident");

            entity.HasOne(d => d.Tariff).WithMany(p => p.Charges)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("fk_charges_tariff");
        });

        modelBuilder.Entity<Payment>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");

            entity.HasOne(d => d.Charge).WithMany(p => p.Payments)
                .OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("fk_payments_charge");

            entity.HasOne(d => d.Resident).WithMany(p => p.Payments)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("fk_payments_resident");

            entity.HasOne(d => d.VerifiedByUser).WithMany(p => p.Payments)
                .OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("fk_payments_verified_by");
        });

        modelBuilder.Entity<Resident>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");

            entity.HasOne(d => d.Tariff).WithMany(p => p.Residents)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("fk_residents_tariff");
        });

        modelBuilder.Entity<Role>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");
        });

        modelBuilder.Entity<Tariff>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");
            entity.Property(e => e.BillingUnit).HasDefaultValueSql("'month'");
        });

        modelBuilder.Entity<User>(entity =>
        {
            entity.HasKey(e => e.IdUser).HasName("PRIMARY");
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");
            entity.Property(e => e.IsActive).HasDefaultValueSql("'1'");

            entity.HasOne(d => d.Resident).WithOne(p => p.User)
                .OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("fk_users_resident");

            entity.HasOne(d => d.Role).WithMany(p => p.Users)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("fk_users_role");
        });

        modelBuilder.Entity<ResidentBalance>(entity =>
        {
            entity.ToView("v_resident_balances");
        });
    }
}
