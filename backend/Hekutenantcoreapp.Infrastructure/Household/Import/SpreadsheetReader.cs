using System.IO.Compression;
using System.Xml.Linq;

namespace Hekutenantcoreapp.Infrastructure.Household.Import;

public record SpreadsheetRow(int Number, IReadOnlyDictionary<string, string> Cells);

// Reads the values of the first sheet of an .xlsx file (a zip of XML files). Dates come out as
// Excel's day number. Only what the import needs, to avoid one more package.
public static class SpreadsheetReader
{
    private const long MaxPartBytes = 100 * 1024 * 1024;
    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace Links = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    // Throws InvalidDataException when the file is not a readable spreadsheet.
    public static List<SpreadsheetRow> Read(Stream file)
    {
        try
        {
            using var zip = new ZipArchive(file, ZipArchiveMode.Read);
            var texts = zip.GetEntry("xl/sharedStrings.xml") == null ? []
                : Load(zip, "xl/sharedStrings.xml").Elements(Main + "si").Select(TextOf).ToList();

            return Load(zip, FirstSheetPath(zip)).Element(Main + "sheetData")!.Elements(Main + "row")
                .Select(row => new SpreadsheetRow((int)row.Attribute("r")!, row.Elements(Main + "c")
                    .Select(c => (Column: string.Concat(((string)c.Attribute("r")!).TakeWhile(char.IsAsciiLetter)), Value: ValueOf(c, texts)))
                    .Where(c => !string.IsNullOrWhiteSpace(c.Value))
                    .ToDictionary(c => c.Column, c => c.Value.Trim())))
                .Where(row => row.Cells.Count > 0)
                .ToList();
        }
        catch (Exception ex) when (ex is not InvalidDataException)
        {
            throw new InvalidDataException("Not a readable .xlsx file", ex);
        }
    }

    private static string FirstSheetPath(ZipArchive zip)
    {
        var linkId = (string)Load(zip, "xl/workbook.xml").Element(Main + "sheets")!.Elements(Main + "sheet").First().Attribute(Links + "id")!;
        var target = (string)Load(zip, "xl/_rels/workbook.xml.rels").Elements().First(e => (string?)e.Attribute("Id") == linkId).Attribute("Target")!;
        return target.StartsWith('/') ? target[1..] : "xl/" + target;
    }

    private static XElement Load(ZipArchive zip, string path)
    {
        var part = zip.GetEntry(path) ?? throw new InvalidDataException($"Missing {path}");
        if (part.Length > MaxPartBytes) throw new InvalidDataException($"{path} is too large");
        using var stream = part.Open();
        return XDocument.Load(stream).Root!;
    }

    private static string ValueOf(XElement cell, List<string> texts) => (string?)cell.Attribute("t") switch
    {
        "s" => texts[(int)cell.Element(Main + "v")!],
        "inlineStr" => TextOf(cell.Element(Main + "is")!),
        "e" => "",
        _ => (string?)cell.Element(Main + "v") ?? ""
    };

    // Formatted text is split in runs; phonetic hints (rPh) are not part of it.
    private static string TextOf(XElement item) =>
        string.Concat(item.Descendants(Main + "t").Where(t => t.Parent!.Name != Main + "rPh").Select(t => t.Value));
}
