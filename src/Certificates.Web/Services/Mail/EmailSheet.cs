using Certificates.Web.Data;
using ClosedXML.Excel;

namespace Certificates.Web.Services.Mail;

public sealed class EmailSheetRow
{
    public int RowNumber { get; set; }
    public string Number { get; set; } = "";
    public string QatarId { get; set; } = "";
    public string Email { get; set; } = "";
    public Certificate? Certificate { get; set; }
    public List<string> Errors { get; } = [];
    public bool IsValid => Errors.Count == 0 && Certificate is not null;
}

/// <summary>
/// "Each to its own address": an Excel sheet with Certificate No (or QID) and Email per row. The template is filled
/// with the batch's certificates, so staff only type the emails. Rows left without an email are skipped.
/// </summary>
public static class EmailSheet
{
    public const int MaxRows = 5000;
    private static readonly string[] NumberHeaders = ["certificate no", "certificate number", "certificate", "number", "no", "cert no"];
    private static readonly string[] QidHeaders = ["qid", "qatar id", "qid no", "qid number", "id"];
    private static readonly string[] EmailHeaders = ["email", "e-mail", "mail", "email address", "e-mail address"];

    public static byte[] Template(IEnumerable<Certificate> certificates)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Emails");
        string[] head = ["Certificate No", "Name", "QID", "Email"];
        for (var i = 0; i < head.Length; i++) ws.Cell(1, i + 1).Value = head[i];
        var h = ws.Range(1, 1, 1, head.Length);
        h.Style.Font.Bold = true;
        h.Style.Font.FontColor = XLColor.White;
        h.Style.Fill.BackgroundColor = XLColor.FromHtml("#6A1A33");
        ws.Cell(1, 4).Style.Fill.BackgroundColor = XLColor.FromHtml("#F07A26");

        var r = 2;
        foreach (var c in certificates)
        {
            ws.Cell(r, 1).Value = c.Number;
            ws.Cell(r, 2).Value = c.PersonName;
            ws.Cell(r, 3).Value = c.QatarId;
            r++;
        }
        ws.Column(3).Style.NumberFormat.Format = "@";
        ws.Column(1).Width = 16; ws.Column(2).Width = 40; ws.Column(3).Width = 16; ws.Column(4).Width = 36;
        ws.SheetView.FreezeRows(1);

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    /// <summary>Reads the first sheet. Needs an Email column and a Certificate No or QID column (headings in the first 5 rows).</summary>
    public static List<EmailSheetRow> Read(Stream stream)
    {
        using var wb = new XLWorkbook(stream);
        var ws = wb.Worksheets.First();
        var used = ws.RangeUsed();
        if (used is null) return [];
        int lastRow = used.LastRow().RowNumber(), lastCol = used.LastColumn().ColumnNumber();

        int numCol = 0, qidCol = 0, emailCol = 0, headerRow = 0;
        for (var r = 1; r <= Math.Min(5, lastRow) && headerRow == 0; r++)
        {
            int n = 0, q = 0, e = 0;
            for (var c = 1; c <= lastCol; c++)
            {
                var text = Normalize(ExcelImport.CellText(ws.Cell(r, c)));
                if (n == 0 && NumberHeaders.Contains(text)) n = c;
                else if (q == 0 && QidHeaders.Contains(text)) q = c;
                else if (e == 0 && EmailHeaders.Contains(text)) e = c;
            }
            if (e > 0 && (n > 0 || q > 0)) (numCol, qidCol, emailCol, headerRow) = (n, q, e, r);
        }
        if (headerRow == 0)
            throw new InvalidOperationException("The sheet needs an \"Email\" column and a \"Certificate No\" or \"QID\" column (use the template).");

        var rows = new List<EmailSheetRow>();
        for (var r = headerRow + 1; r <= lastRow; r++)
        {
            var row = new EmailSheetRow
            {
                RowNumber = r,
                Number = numCol > 0 ? ExcelImport.CellText(ws.Cell(r, numCol)).Trim().ToUpperInvariant() : "",
                QatarId = qidCol > 0 ? CertificateRules.NormalizeQatarId(ExcelImport.CellText(ws.Cell(r, qidCol))) : "",
                Email = ExcelImport.CellText(ws.Cell(r, emailCol)).Trim(),
            };
            if (row.Number.Length == 0 && row.QatarId.Length == 0 && row.Email.Length == 0) continue;
            rows.Add(row);
            if (rows.Count > MaxRows) throw new InvalidOperationException($"The sheet has more than {MaxRows} rows.");
        }
        return rows;
    }

    /// <summary>Finds each row's certificate among <paramref name="certificates"/> (by number, else QID) and checks the email.</summary>
    public static void Match(List<EmailSheetRow> rows, IReadOnlyList<Certificate> certificates)
    {
        var byNumber = certificates.GroupBy(c => c.Number.ToUpperInvariant()).ToDictionary(g => g.Key, g => g.First());
        var byQid = certificates.GroupBy(c => c.QatarId).ToDictionary(g => g.Key, g => g.ToList());
        var seen = new HashSet<int>();

        foreach (var row in rows)
        {
            row.Errors.Clear();
            row.Certificate = null;
            if (row.Number.Length > 0 && byNumber.TryGetValue(row.Number, out var c)) row.Certificate = c;
            else if (row.Number.Length == 0 && row.QatarId.Length > 0 && byQid.TryGetValue(row.QatarId, out var list))
            {
                if (list.Count == 1) row.Certificate = list[0];
                else row.Errors.Add("This QID has several certificates here; use the Certificate No column");
            }

            if (row.Certificate is null && row.Errors.Count == 0) row.Errors.Add("Certificate not found in this list");
            if (row.Certificate is { IsRevoked: true }) row.Errors.Add("Certificate is cancelled");
            if (row.Email.Length == 0) row.Errors.Add("No email");
            else if (!CertificateEmail.IsValidAddress(row.Email)) row.Errors.Add("Not a valid email address");
            if (row.Certificate is not null && row.Errors.Count == 0 && !seen.Add(row.Certificate.Id)) row.Errors.Add("Same certificate twice in the sheet");
        }
    }

    /// <summary>One email per address: rows with the same address are combined into one email.</summary>
    public static List<MailRequest> Group(IEnumerable<EmailSheetRow> rows) =>
        rows.Where(r => r.IsValid)
            .GroupBy(r => CertificateEmail.Normalize(r.Email))
            .Select(g => new MailRequest(g.First().Email.Trim(), g.Select(r => r.Certificate!.Id).ToList()))
            .ToList();

    private static string Normalize(string header) =>
        string.Join(' ', header.Trim().Trim(':', '.').ToLowerInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
