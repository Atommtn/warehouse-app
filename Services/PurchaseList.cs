using System.IO.Compression;
using System.Security;
using System.Text;
using Microsoft.EntityFrameworkCore;

namespace WarehouseApp.Services;

/// <summary>Last purchase of a material: price of one stock unit, its date and the entry's warehouse.</summary>
public record LastPurchase(decimal PricePerStockUnit, DateTime Date);

public partial class WarehouseService
{
    /// <summary>The newest stock entry of every material (by entry date, then id).</summary>
    public async Task<Dictionary<int, LastPurchase>> GetLastPurchasesAsync()
    {
        await using var db = await _factory.CreateDbContextAsync();
        var entries = await db.StockEntries.AsNoTracking()
            .Select(e => new { e.MaterialId, e.Id, e.EntryDate, e.Quantity, e.TotalPrice, e.PricePerUnit })
            .ToListAsync();
        return entries.GroupBy(e => e.MaterialId).ToDictionary(g => g.Key, g =>
        {
            var e = g.OrderByDescending(x => x.EntryDate).ThenByDescending(x => x.Id).First();
            var price = e.Quantity > 0 && e.TotalPrice > 0 ? e.TotalPrice / e.Quantity : e.PricePerUnit;
            return new LastPurchase(price, e.EntryDate);
        });
    }
}

/// <summary>Writes a single-sheet, right-to-left .xlsx file without any external package.</summary>
public static class SimpleXlsx
{
    /// <param name="rows">Each cell is a string, a number (decimal/int/double) or null.</param>
    public static byte[] Build(string sheetName, string? title, IReadOnlyList<string> headers, IEnumerable<object?[]> rows, IReadOnlyList<double>? widths = null)
    {
        var sheet = new StringBuilder();
        sheet.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
        sheet.Append("<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">");
        sheet.Append("<sheetViews><sheetView rightToLeft=\"1\" workbookViewId=\"0\"/></sheetViews>");
        if (widths != null && widths.Count > 0)
        {
            sheet.Append("<cols>");
            for (int i = 0; i < widths.Count; i++) sheet.Append($"<col min=\"{i + 1}\" max=\"{i + 1}\" width=\"{widths[i].ToString(System.Globalization.CultureInfo.InvariantCulture)}\" customWidth=\"1\"/>");
            sheet.Append("</cols>");
        }
        sheet.Append("<sheetData>");
        int r = 0;
        void Row(IEnumerable<object?> cells, int style)
        {
            r++;
            sheet.Append($"<row r=\"{r}\">");
            int c = 0;
            foreach (var cell in cells)
            {
                var refName = Col(c++) + r;
                switch (cell)
                {
                    case null: break;
                    case decimal or int or long or double or float:
                        var num = Convert.ToDecimal(cell).ToString(System.Globalization.CultureInfo.InvariantCulture);
                        sheet.Append($"<c r=\"{refName}\" s=\"{(style == 0 ? 3 : style)}\"><v>{num}</v></c>");
                        break;
                    default:
                        sheet.Append($"<c r=\"{refName}\" t=\"inlineStr\" s=\"{(style == 0 ? 4 : style)}\"><is><t xml:space=\"preserve\">{SecurityElement.Escape(cell.ToString() ?? "")}</t></is></c>");
                        break;
                }
            }
            sheet.Append("</row>");
        }
        if (!string.IsNullOrEmpty(title)) { Row(new object?[] { title }, 1); r++; }
        Row(headers, 2);
        foreach (var row in rows) Row(row, 0);
        sheet.Append("</sheetData></worksheet>");

        const string styles = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">" +
            "<numFmts count=\"1\"><numFmt numFmtId=\"164\" formatCode=\"#,##0.##\"/></numFmts>" +
            "<fonts count=\"3\"><font><sz val=\"11\"/><name val=\"Tahoma\"/></font><font><b/><sz val=\"13\"/><name val=\"Tahoma\"/></font><font><b/><sz val=\"11\"/><name val=\"Tahoma\"/></font></fonts>" +
            "<fills count=\"3\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill><fill><patternFill patternType=\"solid\"><fgColor rgb=\"FFE5E7EB\"/></patternFill></fill></fills>" +
            "<borders count=\"2\"><border/><border><left style=\"thin\"/><right style=\"thin\"/><top style=\"thin\"/><bottom style=\"thin\"/></border></borders>" +
            "<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>" +
            "<cellXfs count=\"5\">" +
            "<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\"/>" +
            "<xf fontId=\"1\" applyFont=\"1\"/>" +
            "<xf fontId=\"2\" fillId=\"2\" borderId=\"1\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\"/>" +
            "<xf numFmtId=\"164\" borderId=\"1\" applyNumberFormat=\"1\" applyBorder=\"1\"/>" +
            "<xf borderId=\"1\" applyBorder=\"1\"/>" +
            "</cellXfs><cellStyles count=\"1\"><cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\"/></cellStyles></styleSheet>";

        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            void Add(string path, string content)
            {
                using var w = new StreamWriter(zip.CreateEntry(path, CompressionLevel.Optimal).Open(), new UTF8Encoding(false));
                w.Write(content);
            }
            Add("[Content_Types].xml", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/><Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/><Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/></Types>");
            Add("_rels/.rels", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
            Add("xl/workbook.xml", $"<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"{SecurityElement.Escape(sheetName)}\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
            Add("xl/_rels/workbook.xml.rels", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet1.xml\"/><Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/></Relationships>");
            Add("xl/styles.xml", styles);
            Add("xl/worksheets/sheet1.xml", sheet.ToString());
        }
        return ms.ToArray();
    }

    static string Col(int i) { var s = ""; i++; while (i > 0) { var m = (i - 1) % 26; s = (char)('A' + m) + s; i = (i - 1) / 26; } return s; }
}
