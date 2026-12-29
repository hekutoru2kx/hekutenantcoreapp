using Hekutenantcoreapp.Domain.Household.Interfaces;
using Hekutenantcoreapp.Infrastructure.Household.Import;
using Microsoft.Extensions.DependencyInjection;

namespace Hekutenantcoreapp.Infrastructure.Household;

public static class HouseholdServiceCollectionExtensions
{
    public static IServiceCollection AddHousehold(this IServiceCollection services) => services
        .AddScoped<ILedgerAccountService, LedgerAccountService>()
        .AddScoped<ILedgerCatalogService, LedgerCatalogService>()
        .AddScoped<ILedgerPeriodService, LedgerPeriodService>()
        .AddScoped<ILedgerTransactionService, LedgerTransactionService>()
        .AddScoped<ILedgerSyncService, LedgerSyncService>()
        .AddScoped<ILedgerReportService, LedgerReportService>()
        .AddScoped<ILedgerImportService, LedgerImportService>();
}
