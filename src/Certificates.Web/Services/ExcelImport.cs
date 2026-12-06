using ClosedXML.Excel;

namespace Certificates.Web.Services;

public sealed class ImportRow
{
    public int RowNumber { get; set; }
    public string Name { get; set; } = "";
    public string QatarId { get; set; } = "";
    public string Nationality { get; set; } = "";
    public List<string> Errors { get; } = [];
    public bool AlreadyIssued { get; set; }
    public bool IsValid => Errors.Count == 0;
}

/// <summary>Reads Name / QID / Nationality rows from an Excel (.xlsx) sheet, and makes the blank template.</summary>
public static class ExcelImport
{
    public const int MaxRows = 1000;

    private static readonly string[] NameHeaders = ["name", "student name", "full name", "trainee name", "student", "الاسم", "اسم الطالب"];
    private static readonly string[] QidHeaders = ["qid", "qatar id", "qid no", "qid number", "qatar id no", "id", "id no", "id number", "رقم البطاقة", "الرقم الشخصي"];
    private static readonly string[] NationalityHeaders = ["nationality", "country", "الجنسية"];

    /// <summary>
    /// Reads the first sheet. Columns are found by their headings (Name, QID, Nationality, in any order) in the
    /// first 5 rows; without headings, columns A, B, C are used from row 1. Empty rows are skipped.
    /// </summary>
    public static List<ImportRow> Read(Stream stream)
    {
        using var wb = new XLWorkbook(stream);
        var ws = wb.Worksheets.First();
        var used = ws.RangeUsed();
        if (used is null) return [];

        int lastRow = used.LastRow().RowNumber(), lastCol = used.LastColumn().ColumnNumber();
        int nameCol = 1, qidCol = 2, natCol = 3, firstDataRow = 1;

        for (var r = 1; r <= Math.Min(5, lastRow); r++)
        {
            int n = 0, q = 0, t = 0;
            for (var c = 1; c <= lastCol; c++)
            {
                var h = Normalize(CellText(ws.Cell(r, c)));
                if (n == 0 && NameHeaders.Contains(h)) n = c;
                else if (q == 0 && QidHeaders.Contains(h)) q = c;
                else if (t == 0 && NationalityHeaders.Contains(h)) t = c;
            }
            if (n > 0 && q > 0 && t > 0)
            {
                (nameCol, qidCol, natCol, firstDataRow) = (n, q, t, r + 1);
                break;
            }
        }

        var rows = new List<ImportRow>();
        for (var r = firstDataRow; r <= lastRow; r++)
        {
            var name = CellText(ws.Cell(r, nameCol));
            var qid = CellText(ws.Cell(r, qidCol));
            var nat = CellText(ws.Cell(r, natCol));
            if (name.Length == 0 && qid.Length == 0 && nat.Length == 0) continue;

            rows.Add(new ImportRow { RowNumber = r, Name = name, QatarId = qid, Nationality = nat });
            if (rows.Count > MaxRows)
                throw new InvalidOperationException($"The sheet has more than {MaxRows} rows. Split it into smaller files.");
        }
        return rows;
    }

    /// <summary>Checks each row and the file as a whole (the same QID twice in one file is an error).</summary>
    public static void Validate(List<ImportRow> rows)
    {
        foreach (var row in rows)
        {
            row.Errors.Clear();
            row.Name = CertificateRules.NormalizeText(row.Name);
            row.Nationality = CertificateRules.NormalizeText(row.Nationality);
            var qid = CertificateRules.NormalizeQatarId(row.QatarId);
            if (row.Name.Length == 0) row.Errors.Add("Name is missing");
            else if (row.Name.Length > 150) row.Errors.Add("Name is longer than 150 characters");
            if (row.QatarId.Trim().Length == 0) row.Errors.Add("QID is missing");
            else if (!CertificateRules.IsValidQatarId(qid)) row.Errors.Add("QID must be 11 digits");
            else row.QatarId = qid;
            if (row.Nationality.Length == 0) row.Errors.Add("Nationality is missing");
            else if (row.Nationality.Length > 100) row.Errors.Add("Nationality is longer than 100 characters");
        }

        foreach (var group in rows.Where(r => CertificateRules.IsValidQatarId(r.QatarId)).GroupBy(r => r.QatarId).Where(g => g.Count() > 1))
        {
            var lines = string.Join(", ", group.Select(r => r.RowNumber));
            foreach (var row in group) row.Errors.Add($"Same QID on rows {lines}");
        }
    }

    /// <summary>Blank sheet with the three headings; the QID column is text so Excel keeps all 11 digits.</summary>
    public static byte[] Template()
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Students");
        ws.Cell(1, 1).Value = "Name";
        ws.Cell(1, 2).Value = "QID";
        ws.Cell(1, 3).Value = "Nationality";
        var header = ws.Range(1, 1, 1, 3);
        header.Style.Font.Bold = true;
        header.Style.Fill.BackgroundColor = XLColor.FromHtml("#6A1A33");
        header.Style.Font.FontColor = XLColor.White;
        ws.Column(1).Width = 45;
        ws.Column(2).Width = 18;
        ws.Column(2).Style.NumberFormat.Format = "@";
        ws.Column(3).Width = 22;
        ws.SheetView.FreezeRows(1);

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    /// <summary>Cell as text. Whole numbers (QIDs typed as numbers) come out without decimals or exponent.</summary>
    internal static string CellText(IXLCell cell)
    {
        if (cell.DataType == XLDataType.Number)
        {
            var d = cell.GetDouble();
            if (Math.Abs(d % 1) < 1e-9 && Math.Abs(d) < 1e15) return ((long)Math.Round(d)).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        return cell.GetFormattedString().Trim();
    }

    private static string Normalize(string header) =>
        string.Join(' ', header.Trim().Trim(':', '.').ToLowerInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
