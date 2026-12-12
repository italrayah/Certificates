using ClosedXML.Excel;

namespace Certificates.Web.Services;

public sealed class ImportRow
{
    public int RowNumber { get; set; }
    public string Name { get; set; } = "";
    public string NameAr { get; set; } = "";
    public string QatarId { get; set; } = "";
    public string Nationality { get; set; } = "";

    /// <summary>Optional "Training From" / "Training To" columns, as typed (real Excel dates come as yyyy-MM-dd).</summary>
    public string FromText { get; set; } = "";
    public string ToText { get; set; } = "";

    /// <summary>The row's own training period, read from FromText / ToText by <see cref="ExcelImport.Validate"/>. Null = use the batch's.</summary>
    public DateOnly? TrainingFrom { get; set; }
    public DateOnly? TrainingTo { get; set; }
    public bool HasOwnPeriod => TrainingFrom is not null || TrainingTo is not null;

    public List<string> Errors { get; } = [];

    /// <summary>Shown but not blocking, e.g. no Arabic name (the certificate is issued without one).</summary>
    public List<string> Warnings { get; } = [];
    public bool AlreadyIssued { get; set; }
    public bool IsValid => Errors.Count == 0;
}

/// <summary>Reads Name / Name (Arabic) / QID / Nationality rows from an Excel (.xlsx) sheet, and makes the blank template.</summary>
public static class ExcelImport
{
    public const int MaxRows = 1000;

    private static readonly string[] NameHeaders = ["name", "name (english)", "english name", "name english", "name in english", "student name", "full name", "trainee name", "student", "الاسم", "اسم الطالب"];
    private static readonly string[] NameArHeaders = ["name (arabic)", "arabic name", "name arabic", "name in arabic", "name ar", "الاسم بالعربي", "الاسم بالعربية", "الاسم (عربي)", "الاسم العربي", "اسم الطالب بالعربي"];
    private static readonly string[] QidHeaders = ["qid", "qatar id", "qid no", "qid number", "qatar id no", "id", "id no", "id number", "رقم البطاقة", "الرقم الشخصي"];
    private static readonly string[] NationalityHeaders = ["nationality", "country", "الجنسية"];
    private static readonly string[] FromHeaders = ["training from", "from", "from date", "start", "start date", "training start", "من"];
    private static readonly string[] ToHeaders = ["training to", "to", "to date", "end", "end date", "training end", "إلى", "الى"];

    /// <summary>
    /// Reads the first sheet. Columns are found by their headings (Name, Name (Arabic), QID, Nationality, in any
    /// order) in the first 5 rows; without headings, columns A, B, C are used from row 1 (and there is no Arabic name).
    /// Optional "Training From" / "Training To" columns give a student their own training period. Empty rows are skipped.
    /// </summary>
    public static List<ImportRow> Read(Stream stream)
    {
        using var wb = new XLWorkbook(stream);
        var ws = wb.Worksheets.First();
        var used = ws.RangeUsed();
        if (used is null) return [];

        int lastRow = used.LastRow().RowNumber(), lastCol = used.LastColumn().ColumnNumber();
        int nameCol = 1, nameArCol = 0, qidCol = 2, natCol = 3, fromCol = 0, toCol = 0, firstDataRow = 1;

        for (var r = 1; r <= Math.Min(5, lastRow); r++)
        {
            int n = 0, a = 0, q = 0, t = 0, f = 0, e = 0;
            for (var c = 1; c <= lastCol; c++)
            {
                var h = Normalize(CellText(ws.Cell(r, c)));
                if (a == 0 && NameArHeaders.Contains(h)) a = c;
                else if (n == 0 && NameHeaders.Contains(h)) n = c;
                else if (q == 0 && QidHeaders.Contains(h)) q = c;
                else if (t == 0 && NationalityHeaders.Contains(h)) t = c;
                else if (f == 0 && FromHeaders.Contains(h)) f = c;
                else if (e == 0 && ToHeaders.Contains(h)) e = c;
            }
            if (n > 0 && q > 0 && t > 0)
            {
                (nameCol, nameArCol, qidCol, natCol, fromCol, toCol, firstDataRow) = (n, a, q, t, f, e, r + 1);
                break;
            }
        }

        var rows = new List<ImportRow>();
        for (var r = firstDataRow; r <= lastRow; r++)
        {
            var name = CellText(ws.Cell(r, nameCol));
            var nameAr = nameArCol > 0 ? CellText(ws.Cell(r, nameArCol)) : "";
            var qid = CellText(ws.Cell(r, qidCol));
            var nat = CellText(ws.Cell(r, natCol));
            if (name.Length == 0 && nameAr.Length == 0 && qid.Length == 0 && nat.Length == 0) continue;

            rows.Add(new ImportRow
            {
                RowNumber = r, Name = name, NameAr = nameAr, QatarId = qid, Nationality = nat,
                FromText = fromCol > 0 ? DateCellText(ws.Cell(r, fromCol)) : "",
                ToText = toCol > 0 ? DateCellText(ws.Cell(r, toCol)) : "",
            });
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
            row.Warnings.Clear();
            row.Name = CertificateRules.NormalizeText(row.Name);
            row.NameAr = CertificateRules.NormalizeArabicName(row.NameAr);
            row.Nationality = CertificateRules.NormalizeText(row.Nationality);
            var qid = CertificateRules.NormalizeQatarId(row.QatarId);
            if (row.Name.Length == 0) row.Errors.Add("Name is missing");
            else if (row.Name.Length > 150) row.Errors.Add("Name is longer than 150 characters");
            if (row.NameAr.Length == 0) row.Warnings.Add("No Arabic name"); // optional: printed without it
            else if (CertificateRules.CheckArabicName(row.NameAr) is { } arError) row.Errors.Add(arError.TrimEnd('.'));
            if (row.QatarId.Trim().Length == 0) row.Errors.Add("QID is missing");
            else if (!CertificateRules.IsValidQatarId(qid)) row.Errors.Add("QID must be 11 digits");
            else row.QatarId = qid;
            if (row.Nationality.Length == 0) row.Errors.Add("Nationality is missing");
            else if (row.Nationality.Length > 100) row.Errors.Add("Nationality is longer than 100 characters");

            row.FromText = row.FromText.Trim();
            row.ToText = row.ToText.Trim();
            row.TrainingFrom = CertificateRules.ParseDate(row.FromText);
            row.TrainingTo = CertificateRules.ParseDate(row.ToText);
            if (row.FromText.Length > 0 && row.TrainingFrom is null) row.Errors.Add($"Training from '{row.FromText}' is not a date (use e.g. 07/12/2026)");
            if (row.ToText.Length > 0 && row.TrainingTo is null) row.Errors.Add($"Training to '{row.ToText}' is not a date (use e.g. 07/12/2026)");
            if (row.TrainingFrom is not null) row.FromText = row.TrainingFrom.Value.ToString("yyyy-MM-dd");
            if (row.TrainingTo is not null) row.ToText = row.TrainingTo.Value.ToString("yyyy-MM-dd");
        }

        foreach (var group in rows.Where(r => CertificateRules.IsValidQatarId(r.QatarId)).GroupBy(r => r.QatarId).Where(g => g.Count() > 1))
        {
            var lines = string.Join(", ", group.Select(r => r.RowNumber));
            foreach (var row in group) row.Errors.Add($"Same QID on rows {lines}");
        }
    }

    /// <summary>
    /// Blank sheet with the headings; the QID column is text so Excel keeps all 11 digits. The two training columns
    /// are optional: left empty, the training period typed on the check page is used for everyone.
    /// </summary>
    public static byte[] Template()
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Students");
        ws.Cell(1, 1).Value = "Name";
        ws.Cell(1, 2).Value = "Name (Arabic)";
        ws.Cell(1, 3).Value = "QID";
        ws.Cell(1, 4).Value = "Nationality";
        ws.Cell(1, 5).Value = "Training From";
        ws.Cell(1, 6).Value = "Training To";
        var header = ws.Range(1, 1, 1, 4);
        header.Style.Font.Bold = true;
        header.Style.Fill.BackgroundColor = XLColor.FromHtml("#6A1A33");
        header.Style.Font.FontColor = XLColor.White;
        var optional = ws.Range(1, 5, 1, 6);
        optional.Style.Font.Bold = true;
        optional.Style.Fill.BackgroundColor = XLColor.FromHtml("#F07A26");
        optional.Style.Font.FontColor = XLColor.White;
        ws.Cell(1, 2).CreateComment().AddText("Optional. The student's name in Arabic letters, as it should be printed on the certificate. Empty: the certificate shows the English name only.");
        ws.Cell(1, 5).CreateComment().AddText("Optional. Leave empty to use the training period typed on the check page for everyone.");
        ws.Column(1).Width = 40;
        ws.Column(2).Width = 34;
        ws.Column(2).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
        ws.Column(3).Width = 18;
        ws.Column(3).Style.NumberFormat.Format = "@";
        ws.Column(4).Width = 22;
        ws.Columns(5, 6).Width = 16;
        ws.Columns(5, 6).Style.NumberFormat.Format = "dd/mm/yyyy";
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

    /// <summary>A date cell as yyyy-MM-dd when Excel stored a real date; otherwise the text as shown.</summary>
    internal static string DateCellText(IXLCell cell) =>
        cell.DataType == XLDataType.DateTime ? cell.GetDateTime().ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)
        : cell.DataType == XLDataType.Number && cell.GetDouble() is > 30000 and < 80000
            ? DateTime.FromOADate(cell.GetDouble()).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)
            : cell.GetFormattedString().Trim();

    private static string Normalize(string header) =>
        string.Join(' ', header.Trim().Trim(':', '.').ToLowerInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
