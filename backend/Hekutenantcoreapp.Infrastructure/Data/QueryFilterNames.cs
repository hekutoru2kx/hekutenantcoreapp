namespace Hekutenantcoreapp.Infrastructure.Data;

// Names of the filters that EF Core adds to every query. To see deleted records, pass SoftDelete to
// IgnoreQueryFilters: without a name it would switch off the tenant filter as well.
public static class QueryFilterNames
{
    public const string Tenant = nameof(Tenant);
    public const string SoftDelete = nameof(SoftDelete);
}
