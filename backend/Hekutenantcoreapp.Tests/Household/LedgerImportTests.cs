using System.IO.Compression;
using System.Security;
using Hekutenantcoreapp.Application.Household;
using Hekutenantcoreapp.Domain.Entities;
using Hekutenantcoreapp.Domain.Exceptions;
using Hekutenantcoreapp.Domain.Household.Entities;
using Hekutenantcoreapp.Domain.Household.Enums;
using Hekutenantcoreapp.Domain.Household.Import;
using Hekutenantcoreapp.Domain.Household.Models;
using Hekutenantcoreapp.Infrastructure.Data;
using Hekutenantcoreapp.Infrastructure.Household;
using Hekutenantcoreapp.Infrastructure.Household.Import;
using Hekutenantcoreapp.Infrastructure.Logging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Xunit;

namespace Hekutenantcoreapp.Tests.Household;

public class LedgerImportTests
{
    private readonly string _database = Guid.NewGuid().ToString();

    private static IStringLocalizer<HouseholdMessages> Localizer() => HouseholdTest.Localizer;

    private HekutenantcoreappDbContext CreateContext() => HouseholdTest.CreateContext(_database);

    private LedgerImportService Service() => new(CreateContext(), Localizer(), NullCategoryLogger.Instance);

    private LedgerTransactionService Transactions()
    {
        var context = CreateContext();
        return new(context, Localizer(), new LedgerAccountService(context, Localizer()), new LedgerCatalogService(context, Localizer()));
    }

    private const string Titles = "Cuenta Transacción|Periodo|Gestor|Cuenta Origen/Destino|Categoría|Localización / Evento|Descripción|Fecha|Valor|Valor Crédito|Estado";

    // A minimal .xlsx: one text per cell, columns separated by "|".
    internal static MemoryStream Sheet(params string[] rows)
    {
        var file = new MemoryStream();
        using (var zip = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Part(string path, string xml)
            {
                using var writer = new StreamWriter(zip.CreateEntry(path).Open());
                writer.Write(xml);
            }
            const string main = "xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"";
            Part("xl/workbook.xml", $"<workbook {main} xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"A\" r:id=\"rId1\"/></sheets></workbook>");
            Part("xl/_rels/workbook.xml.rels", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Target=\"worksheets/sheet1.xml\"/></Relationships>");
            Part("xl/worksheets/sheet1.xml", $"<worksheet {main}><sheetData>" + string.Concat(rows.Prepend(Titles).Select((row, r) =>
                $"<row r=\"{r + 1}\">" + string.Concat(row.Split('|').Select((v, c) => v == "" ? "" :
                    $"<c r=\"{(char)('A' + c)}{r + 1}\" t=\"inlineStr\"><is><t>{SecurityElement.Escape(v)}</t></is></c>")) + "</row>")) + "</sheetData></worksheet>");
        }
        file.Position = 0;
        return file;
    }

    internal const string Lunch = "Común|202601|Héctor||Alimentación|Medellín|Almuerzo|46030|-22500||CERRADO";

    [Fact]
    public async Task Creates_The_Lists_And_Keeps_Every_Total()
    {
        var result = await Service().ImportAsync(Sheet(
            Lunch,
            "Común|202601|Mary||alimentación|Cancún 2023|Cena|46031|-10000.005||CERRADO",
            "Común|202602|||Ingresos|General|Salario|46060|500000||",
            "Común|202602||Viajes|Distribución|General|Reparto|46061|-100000||",
            "Viajes|202602|||Distribución|General|Reparto|46061|100000||",
            "IVA|202602||Maribel|Distribución|General|Préstamo|46062|3000|-3000|",
            "Maribel|202602||IVA|Distribución|General|Préstamo|46062||3000|"),
            [new() { Name = "Héctor", CreatePerson = true }]);

        Assert.Equal((7, 7, 5), (result.RowCount, result.NewRows, result.TransactionCount));
        Assert.Equal(["Alimentación", "Distribución", "Ingresos"], result.NewCategories);
        Assert.Equal(["General", "Medellín"], result.NewLocations);
        Assert.Equal(["Cancún 2023"], result.NewEvents);
        Assert.Equal([202601], result.PeriodsToClose);

        await using var context = CreateContext();
        var accounts = await new LedgerAccountService(context, Localizer()).GetAllAsync();
        (long, long, LedgerAccountType) Of(string name) => accounts.Where(a => a.Name == name).Select(a => (a.Cash, a.Credit, a.Type)).Single();
        Assert.Equal((36749999L, 0L, LedgerAccountType.Fund), Of("Común"));
        Assert.Equal((10000000L, 0L, LedgerAccountType.Fund), Of("Viajes"));
        Assert.Equal((300000L, -300000L, LedgerAccountType.Fund), Of("IVA"));
        Assert.Equal((0L, 300000L, LedgerAccountType.Person), Of("Maribel"));

        var page = await Transactions().GetPageAsync(new() { SortDirection = "asc" });
        Assert.Equal(["Almuerzo", "Cena", "Salario", "Reparto", "Préstamo"], page.Items.Select(t => t.Description));
        Assert.Equal("Héctor", page.Items[0].ActorName);
        Assert.Null(page.Items[1].ActorName);
        Assert.Equal(["Maribel", "IVA"], page.Items[4].Entries.Select(e => e.AccountName));
        Assert.Equal(LedgerTransactionType.Loan, page.Items[4].Type);
    }

    [Fact]
    public async Task Importing_Again_Adds_Only_The_New_Rows()
    {
        // Two identical lunches are two real transactions.
        await Service().ImportAsync(Sheet(Lunch.Replace("CERRADO", ""), Lunch.Replace("CERRADO", "")), []);
        var first = (await Transactions().GetPageAsync(new())).Items[0];
        // Edited in the app, and closed in the sheet since: still the same row.
        await Transactions().UpdateAsync(first.Id, new()
        {
            Version = first.Version, Type = first.Type, Date = first.Date, PeriodCode = first.PeriodCode, AccountId = first.Entries[0].AccountId,
            CategoryId = first.CategoryId, Amount = 5, Description = "Corregido"
        });

        var result = await Service().ImportAsync(Sheet(Lunch, Lunch, Lunch), []);

        Assert.Equal((2, 1), (result.AlreadyImportedRows, result.NewRows));
        Assert.Equal([202601], result.PeriodsToClose);
        Assert.Equal(3, (await Transactions().GetPageAsync(new())).TotalCount);
    }

    [Fact]
    public async Task The_Preview_Saves_Nothing_And_Suggests_The_Person()
    {
        await using (var context = CreateContext())
        {
            context.Persons.Add(new Person { Id = 4, FirstName = "Hector", LastName = "Pérez" });
            await context.SaveChangesAsync();
        }

        var result = await Service().PreviewAsync(Sheet(Lunch));

        Assert.Equal(4, Assert.Single(result.Actors).SuggestedPersonId);
        await using var after = CreateContext();
        Assert.False(await after.Set<LedgerAccount>().AnyAsync());
        Assert.False(await after.Set<LedgerTransaction>().AnyAsync());
    }

    [Fact]
    public async Task Explains_What_Was_Corrected_Or_Left_Out()
    {
        await using (var context = CreateContext())
        {
            context.Add(new LedgerPeriod { Code = 202512, TenantId = 1, Status = LedgerPeriodStatus.Closed });
            await context.SaveChangesAsync();
        }

        var result = await Service().ImportAsync(Sheet(
            Lunch.Replace("46030", "0206-01-24"),
            Lunch.Replace("-22500", ""),
            Lunch.Replace("202601", "202512"),
            Lunch.Replace("202601", "enero")), []);

        Assert.Equal([(2, "ImportDateCorrected", false), (3, "ImportRowIncomplete", true), (4, "ImportPeriodClosed", true), (5, "PeriodInvalid", true)],
            result.Notes.Select(n => (n.Row, n.Message, n.Skipped)));
        Assert.Equal(new DateOnly(2026, 1, 24), Assert.Single((await Transactions().GetPageAsync(new())).Items).Date);
    }

    [Fact]
    public async Task Refuses_Files_It_Cannot_Read()
    {
        var notExcel = await Assert.ThrowsAnyAsync<UserMessageException>(() => Service().PreviewAsync(new MemoryStream([1, 2, 3])));
        Assert.Equal("ImportFileInvalid", notExcel.Message);

        var empty = new MemoryStream();
        using (var zip = new ZipArchive(empty, ZipArchiveMode.Create, leaveOpen: true)) zip.CreateEntry("other.txt");
        empty.Position = 0;
        Assert.Equal("ImportFileInvalid", (await Assert.ThrowsAnyAsync<UserMessageException>(() => Service().PreviewAsync(empty))).Message);
    }

    [Theory]
    [InlineData("Cancún 2023", true)]
    [InlineData("Navidad", true)]
    [InlineData("Paseo", true)]
    [InlineData("Medellín", false)]
    [InlineData("Jardín Antioquia", false)]
    public void Tells_Events_From_Places(string name, bool expected) => Assert.Equal(expected, LedgerImportPlanner.IsEvent(name));

    private static LedgerImportRow Row(int number, string account, string? target, long? cash, long? credit = null, string category = "Distribución") =>
        new(number, account, 202601, null, target, category, null, "x", new DateOnly(2026, 1, 5), "1", cash, credit, false, null, null);

    private static readonly Dictionary<string, LedgerAccountType> Types = new()
    {
        ["comun"] = LedgerAccountType.Fund, ["viajes"] = LedgerAccountType.Fund, ["hector"] = LedgerAccountType.Person
    };

    private static LedgerTransactionType[] Plan(params LedgerImportRow[] rows) =>
        LedgerImportPlanner.Plan(rows, Types).Select(t => t.Type).ToArray();

    [Fact]
    public void Joins_Rows_Only_When_They_Mirror_Each_Other()
    {
        Assert.Equal([LedgerTransactionType.Transfer], Plan(Row(1, "Común", "Viajes", -5), Row(2, "Viajes", "Común", 5)));
        // Different amounts, or a debt without the cash a loan would move, stay apart.
        Assert.Equal([LedgerTransactionType.Adjustment, LedgerTransactionType.Adjustment],
            Plan(Row(1, "Común", "Viajes", -5), Row(2, "Viajes", "Común", 6)));
        Assert.Equal([LedgerTransactionType.Adjustment, LedgerTransactionType.Adjustment],
            Plan(Row(1, "Viajes", "Héctor", null, -5), Row(2, "Héctor", "Viajes", null, 5)));
    }

    [Fact]
    public void A_Loan_Paid_Back_Is_A_Repayment() => Assert.Equal([LedgerTransactionType.Loan, LedgerTransactionType.Repayment], Plan(
        Row(1, "Común", "Viajes", -5, 5), Row(2, "Viajes", "Común", 5, -5),
        Row(3, "Viajes", "Común", -5, 5), Row(4, "Común", "Viajes", 5, -5)));

    [Fact]
    public void Money_Moved_Is_Not_Income_Or_Expense() => Assert.Equal(
        [LedgerTransactionType.Adjustment, LedgerTransactionType.Expense, LedgerTransactionType.Income],
        Plan(Row(1, "Común", null, -5), Row(2, "Común", null, -5, null, "Hogar"), Row(3, "Viajes", "Viajes", 5, null, "Impuestos")));
}
