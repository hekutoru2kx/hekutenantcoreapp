using System.Linq.Expressions;

namespace Hekutenantcoreapp.Infrastructure.Data;

public static class QueryableSortExtensions
{
    // Every paged list sorts by a user-chosen column that is usually not unique (LastName,
    // Status, CreatedAt…). Rows that tie have no guaranteed order in SQL, so the database can
    // return them differently per request and Skip/Take then shows a row on two pages or on none.
    // Ending every sort with a unique key makes the order total. Follows the main sort's
    // direction so the tie-break isn't visibly reversed when a user flips the column to desc.
    public static IOrderedQueryable<T> ThenByUniqueKey<T, TKey>(
        this IOrderedQueryable<T> query, Expression<Func<T, TKey>> uniqueKey, string? sortDirection) =>
        sortDirection == "desc" ? query.ThenByDescending(uniqueKey) : query.ThenBy(uniqueKey);
}
