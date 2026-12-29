using System.Linq.Expressions;
using Hekutenantcoreapp.Domain.Common;
using Hekutenantcoreapp.Domain.Entities;
using Hekutenantcoreapp.Domain.Household.Entities;
using Hekutenantcoreapp.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hekutenantcoreapp.Infrastructure.Household;

// Every table of the household module. HekutenantcoreappDbContext only calls this one method, so the
// module can be removed without touching the rest of the model. The tenant filter is added there, like
// for every ITenantScoped entity; here only what is particular to the module.
public static class HouseholdModelConfiguration
{
    public static void ApplyHousehold(this ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Currency>(entity =>
        {
            entity.HasKey(c => c.Code);
            entity.Property(c => c.Code).HasMaxLength(3);
            entity.HasData(
                new Currency { Code = "COP", DecimalDigits = 2 },
                new Currency { Code = "USD", DecimalDigits = 2 },
                new Currency { Code = "EUR", DecimalDigits = 2 },
                new Currency { Code = "MXN", DecimalDigits = 2 },
                new Currency { Code = "PEN", DecimalDigits = 2 });
        });

        ConfigureRecord<LedgerAccount>(modelBuilder, entity =>
        {
            entity.Property(a => a.Name).HasMaxLength(100);
            entity.Property(a => a.Type).HasConversion<string>().HasMaxLength(20);
            entity.HasIndex(a => new { a.TenantId, a.Name }).IsUnique().HasFilter("is_deleted = false");
            entity.HasOne(a => a.Currency).WithMany().HasForeignKey(a => a.CurrencyCode).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(a => a.Person).WithMany().HasForeignKey(a => a.PersonId).OnDelete(DeleteBehavior.Restrict);
        });

        ConfigureCatalog<LedgerCategory>(modelBuilder);
        ConfigureCatalog<LedgerLocation>(modelBuilder);
        ConfigureCatalog<LedgerEvent>(modelBuilder);

        modelBuilder.Entity<LedgerPeriod>(entity =>
        {
            // The code goes first because the log shows the first column of the key.
            entity.HasKey(p => new { p.Code, p.TenantId });
            BelongsToTenant(entity);
            entity.Property(p => p.Code).ValueGeneratedNever();
            entity.Property(p => p.Status).HasConversion<string>().HasMaxLength(20);
            entity.Property(p => p.Version).IsConcurrencyToken();
            entity.HasIndex(p => new { p.TenantId, p.ChangeNumber });
        });

        modelBuilder.Entity<LedgerChangeCounter>(entity =>
        {
            entity.HasKey(c => c.TenantId);
            entity.Property(c => c.TenantId).ValueGeneratedNever();
            BelongsToTenant(entity);
        });

        modelBuilder.Entity<LedgerSyncedChange>(entity =>
        {
            entity.HasKey(c => new { c.TenantId, c.ChangeId });
            BelongsToTenant(entity);
        });

        ConfigureRecord<LedgerTransaction>(modelBuilder, entity =>
        {
            entity.Property(t => t.Type).HasConversion<string>().HasMaxLength(20);
            entity.Property(t => t.Status).HasConversion<string>().HasMaxLength(20);
            entity.Property(t => t.Description).HasMaxLength(300);
            entity.Property(t => t.Comments).HasMaxLength(2000);
            entity.HasIndex(t => new { t.TenantId, t.PeriodCode });
            entity.HasIndex(t => new { t.TenantId, t.Date });
            entity.HasOne(t => t.ActorPerson).WithMany().HasForeignKey(t => t.ActorPersonId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(t => t.Category).WithMany().HasForeignKey(t => t.CategoryId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(t => t.Location).WithMany().HasForeignKey(t => t.LocationId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(t => t.Event).WithMany().HasForeignKey(t => t.EventId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<LedgerEntry>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedNever();
            BelongsToTenant(entity);
            entity.HasOne(e => e.Transaction).WithMany(t => t.Entries).HasForeignKey(e => e.TransactionId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Account).WithMany().HasForeignKey(e => e.AccountId).OnDelete(DeleteBehavior.Restrict);
            // Balances add up entries directly, so a deleted transaction must hide them too.
            entity.HasQueryFilter(QueryFilterNames.SoftDelete, e => !e.Transaction!.IsDeleted);
        });
    }

    private static void BelongsToTenant<T>(EntityTypeBuilder<T> entity) where T : class, ITenantScoped =>
        entity.HasOne<Tenant>().WithMany().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.Restrict);

    private static void ConfigureCatalog<T>(ModelBuilder modelBuilder) where T : LedgerCatalogItem =>
        ConfigureRecord<T>(modelBuilder, entity =>
        {
            entity.Property(c => c.Name).HasMaxLength(100);
            entity.HasIndex(c => new { c.TenantId, c.Name }).IsUnique().HasFilter("is_deleted = false");
        });

    private static void ConfigureRecord<T>(ModelBuilder modelBuilder, Action<EntityTypeBuilder<T>> configure)
        where T : HouseholdEntity
    {
        modelBuilder.Entity<T>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedNever();
            entity.Property(e => e.Version).IsConcurrencyToken();
            entity.HasIndex(e => new { e.TenantId, e.ChangeNumber });
            BelongsToTenant(entity);
            Expression<Func<T, bool>> notDeleted = e => !e.IsDeleted;
            entity.HasQueryFilter(QueryFilterNames.SoftDelete, notDeleted);
            configure(entity);
        });
    }
}
