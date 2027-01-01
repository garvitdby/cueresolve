using System.Globalization;
using System.Text;
using CsvHelper;
using CsvHelper.Configuration;

namespace CueResolve.Api;

/// <summary>A row of a spreadsheet, read by what its columns mean.</summary>
/// <param name="line">Where it starts in the file.</param>
public class CsvRow<TColumn>(int line, string[] cells, Dictionary<TColumn, int> columns) where TColumn : struct, Enum
{
    public int Line => line;
    public string this[TColumn column] => columns.TryGetValue(column, out var i) && i < cells.Length ? cells[i] : "";
}

/// <param name="Error">Why the whole file cannot be used, or null.</param>
public record CsvSheet<TColumn>(List<CsvRow<TColumn>> Rows, List<string> IgnoredColumns, string? Error = null) where TColumn : struct, Enum;

/// <summary>Reads a spreadsheet saved as CSV. Headings vary, so common ones are recognized.</summary>
public static class CsvSheet
{
    public const int MaxRows = 1000;

    /// <summary>The headings each column can have, without spaces or punctuation.</summary>
    public static Dictionary<string, TColumn> Headings<TColumn>(Dictionary<TColumn, string[]> names) where TColumn : struct, Enum =>
        names.SelectMany(c => c.Value.Select(heading => (Key: Key(heading), Column: c.Key))).ToDictionary(h => h.Key, h => h.Column);

    /// <param name="nameColumns">At least one of them has to be there.</param>
    public static CsvSheet<TColumn> Read<TColumn>(string csv, Dictionary<string, TColumn> headings, params TColumn[] nameColumns)
        where TColumn : struct, Enum
    {
        static CsvSheet<TColumn> Fail(string error) => new([], [], error);

        csv = csv.TrimStart('\uFEFF').Replace("\0", "");
        using var parser = new CsvParser(new StringReader(csv), new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            Delimiter = Delimiter(csv),
            BadDataFound = null,
            TrimOptions = TrimOptions.Trim,
        });
        if (!parser.Read()) return Fail("The file is empty.");

        var columns = new Dictionary<TColumn, int>();
        var ignored = new List<string>();
        var header = parser.Record!;
        for (var i = 0; i < header.Length; i++)
        {
            var isKnown = headings.TryGetValue(Key(header[i]), out var column);
            if (!(isKnown && columns.TryAdd(column, i)) && header[i].Length > 0) ignored.Add(header[i]);
        }
        if (!nameColumns.Any(columns.ContainsKey))
            return Fail("No name column was found. The first row must hold column headings, and one must be \"Name\".");

        var rows = new List<CsvRow<TColumn>>();
        var line = parser.RawRow + 1;
        while (parser.Read())
        {
            var record = parser.Record!;
            if (record.Any(cell => cell.Length > 0))
            {
                if (rows.Count == MaxRows) return Fail($"The file has more than {MaxRows} rows. Split it into smaller files.");
                rows.Add(new(line, record, columns));
            }
            line = parser.RawRow + 1;
        }
        return rows.Count == 0 ? Fail("The file has headings but no rows.") : new(rows, ignored);
    }

    // Marks are kept, because Hindi vowels are marks rather than letters.
    public static string Key(string text) =>
        string.Concat(text.Normalize(NormalizationForm.FormC).ToLowerInvariant().Where(c => !char.IsWhiteSpace(c) && !char.IsPunctuation(c)));

    public static string Shorten(string text, int length = 40) => text.Length <= length ? text : text[..length] + "…";

    /// <summary>Excel separates by comma, semicolon or tab, depending on the computer's region.</summary>
    private static string Delimiter(string csv)
    {
        var heading = csv.Split('\n', 2)[0];
        return new[] { ",", ";", "\t" }.MaxBy(d => heading.Split(d).Length)!;
    }
}
