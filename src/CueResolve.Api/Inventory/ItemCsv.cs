using System.Globalization;
using CueResolve.Domain.Contacts;
using CueResolve.Domain.Inventory;

namespace CueResolve.Api.Inventory;

/// <param name="Problem">Why it cannot be imported, or null.</param>
/// <param name="Hint">What was not understood but does not stop the import, or null.</param>
public record CsvItem(int Line, ItemDetails Details, string? Problem, string? Hint);

/// <summary>Reads inventory from a spreadsheet saved as CSV.</summary>
public static class ItemCsv
{
    public enum Column { Name, Category, Count, Size, Condition, Place, Note }

    private static readonly Dictionary<string, Column> Headings = CsvSheet.Headings(new Dictionary<Column, string[]>
    {
        [Column.Name] = ["name", "item", "itemname", "title", "article", "description", "नाम", "सामान", "वस्तु"],
        [Column.Category] = ["category", "type", "kind", "department", "श्रेणी", "प्रकार"],
        // Not "number" or "संख्या", which often head a column of serial numbers.
        [Column.Count] = ["count", "quantity", "qty", "nos", "pieces", "pcs", "मात्रा"],
        [Column.Size] = ["size", "dimensions", "measurements", "आकार", "साइज"],
        [Column.Condition] = ["condition", "state", "status", "हालत", "स्थिति"],
        [Column.Place] = ["place", "location", "storage", "storageplace", "storagelocation", "storedat", "shelf", "box", "room", "स्थान", "जगह"],
        [Column.Note] = ["notes", "note", "remarks", "remark", "comments", "comment", "टिप्पणी"],
    });

    private static readonly Dictionary<string, ItemCategory> Categories = CsvSheet.Headings(new Dictionary<ItemCategory, string[]>
    {
        [ItemCategory.Prop] = ["prop", "props", "property", "handprop", "प्रॉप", "प्रॉप्स"],
        [ItemCategory.Costume] = ["costume", "costumes", "clothes", "clothing", "wardrobe", "dress", "पोशाक", "कपड़े", "वेशभूषा"],
        [ItemCategory.Set] = ["set", "setpiece", "setpieces", "scenery", "backdrop", "सेट"],
        [ItemCategory.Furniture] = ["furniture", "फर्नीचर", "फ़र्नीचर"],
        [ItemCategory.Lights] = ["light", "lights", "lighting", "लाइट", "लाइट्स"],
        [ItemCategory.Sound] = ["sound", "audio", "साउंड"],
        [ItemCategory.Other] = ["other", "misc", "miscellaneous", "अन्य"],
    });

    private static readonly Dictionary<string, ItemCondition> Conditions = CsvSheet.Headings(new Dictionary<ItemCondition, string[]>
    {
        [ItemCondition.Good] = ["good", "new", "ok", "okay", "fine", "excellent", "अच्छा", "अच्छी", "ठीक"],
        [ItemCondition.Worn] = ["worn", "used", "old", "fair", "पुराना", "पुरानी"],
        [ItemCondition.NeedsRepair] = ["needsrepair", "repair", "damaged", "torn", "मरम्मत"],
        [ItemCondition.Unusable] = ["unusable", "broken", "bad", "खराब", "ख़राब", "टूटा", "टूटी"],
    });

    public static (List<CsvItem> Rows, List<string> IgnoredColumns, string? Error) Read(string csv)
    {
        var sheet = CsvSheet.Read(csv, Headings, Column.Name);
        return (sheet.Rows.Select(ToItem).ToList(), sheet.IgnoredColumns, sheet.Error);
    }

    private static CsvItem ToItem(CsvRow<Column> row)
    {
        var hints = new List<string>();
        T Known<T>(Column column, Dictionary<string, T> names, T otherwise, string becomes) where T : struct, Enum
        {
            var cell = row[column];
            if (cell.Length == 0) return otherwise;
            if (names.TryGetValue(CsvSheet.Key(cell), out var value)) return value;
            hints.Add($"\"{CsvSheet.Shorten(cell)}\" is not known as a {column.ToString().ToLowerInvariant()}, so it becomes {becomes}.");
            return otherwise;
        }

        var countIsValid = TryCount(row[Column.Count], out var count);
        var details = new ItemDetails(
            row[Column.Name], Known(Column.Category, Categories, ItemCategory.Other, "Other"), count, row[Column.Size],
            Known(Column.Condition, Conditions, ItemCondition.Good, "Good"), row[Column.Place], row[Column.Note]).Clean();
        var problem = countIsValid
            ? details.Errors().Values.SelectMany(e => e).FirstOrDefault()
            : $"\"{CsvSheet.Shorten(row[Column.Count])}\" is not a count.";
        return new(
            row.Line, details with { Name = CsvSheet.Shorten(details.Name, InventoryItem.NameMaxLength) }, problem,
            hints.Count > 0 ? string.Join(' ', hints) : null);
    }

    /// <summary>Blank means one. Spreadsheets save some whole numbers as 12.0, and Hindi digits count too.</summary>
    private static bool TryCount(string cell, out int count)
    {
        count = 1;
        if (cell.Length == 0) return true;
        var digits = string.Concat(cell.Select(c => char.IsDigit(c) ? ((int)char.GetNumericValue(c)).ToString(CultureInfo.InvariantCulture) : c.ToString()));
        if (!decimal.TryParse(digits, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number)
            || number != decimal.Truncate(number) || number is < 1 or > InventoryItem.MaxCount) return false;
        count = (int)number;
        return true;
    }
}
