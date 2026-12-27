using Hekutenantcoreapp.Infrastructure.Data;
using Xunit;

namespace Hekutenantcoreapp.Tests.Infrastructure;

public class QueryableSortExtensionsTests
{
    private sealed record Row(int Id, string Name);

    // Inserted out of Id order on purpose, with every Name tied.
    private static readonly Row[] TiedRows = [new(3, "Same"), new(1, "Same"), new(2, "Same")];

    [Fact]
    public void Ties_Are_Broken_By_The_Unique_Key_Ascending()
    {
        var ids = TiedRows.AsQueryable()
            .OrderBy(r => r.Name)
            .ThenByUniqueKey(r => r.Id, "asc")
            .Select(r => r.Id);

        Assert.Equal([1, 2, 3], ids);
    }

    [Fact]
    public void Ties_Are_Broken_By_The_Unique_Key_Descending_When_The_Sort_Is_Desc()
    {
        var ids = TiedRows.AsQueryable()
            .OrderByDescending(r => r.Name)
            .ThenByUniqueKey(r => r.Id, "desc")
            .Select(r => r.Id);

        Assert.Equal([3, 2, 1], ids);
    }

    [Fact]
    public void The_Main_Sort_Still_Wins_Over_The_Tie_Breaker()
    {
        Row[] rows = [new(1, "B"), new(2, "A"), new(3, "B")];

        var ids = rows.AsQueryable()
            .OrderBy(r => r.Name)
            .ThenByUniqueKey(r => r.Id, null)
            .Select(r => r.Id);

        Assert.Equal([2, 1, 3], ids);
    }
}
