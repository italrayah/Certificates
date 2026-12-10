using System.Globalization;
using System.Text;
using Certificates.Web.Data;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Routing;

namespace Certificates.Web.Services;

/// <summary>Filters for the certificate history page and its Excel / CSV export (all optional).</summary>
public sealed class HistoryFilter
{
    public string? Q { get; set; }
    public int? TypeId { get; set; }
    public int? BatchId { get; set; }
    public int? UserId { get; set; }

    /// <summary>"all", "valid" or "cancelled".</summary>
    public string? Status { get; set; }

    /// <summary>"all", "single" (New certificate page) or "excel" (Excel import).</summary>
    public string? Source { get; set; }

    /// <summary>Which date From / To look at: "issued" (when it was made) or "certificate" (the printed date).</summary>
    public string? DateField { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }

    public bool ByCertificateDate => DateField == "certificate";

    public bool IsFiltered =>
        !string.IsNullOrWhiteSpace(Q) || TypeId is not null || BatchId is not null || UserId is not null ||
        From is not null || To is not null || Status is "valid" or "cancelled" || Source is "single" or "excel";

    /// <summary>The same filters as query-string values, for paging and export links.</summary>
    public RouteValueDictionary ToRouteValues()
    {
        var r = new RouteValueDictionary();
        if (!string.IsNullOrWhiteSpace(Q)) r["Q"] = Q;
        if (TypeId is not null) r["TypeId"] = TypeId;
        if (BatchId is not null) r["BatchId"] = BatchId;
        if (UserId is not null) r["UserId"] = UserId;
        if (Status is "valid" or "cancelled") r["Status"] = Status;
        if (Source is "single" or "excel") r["Source"] = Source;
        if (ByCertificateDate) r["DateField"] = "certificate";
        if (From is not null) r["From"] = From.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (To is not null) r["To"] = To.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return r;
    }
}

/// <summary>One certificate as shown in the history and written to the export.</summary>
public sealed record HistoryRow(
    Certificate Certificate,
    string IssuedBy,
    DateTime IssuedOnLocal,
    string Source,
    string? CancelledBy,
    DateTime? CancelledOnLocal);

public static class CertificateHistory
{
    /// <summary>Applies the filters. Day ranges use school (Qatar) days for the "issued" date.</summary>
    public static IQueryable<Certificate> Apply(IQueryable<Certificate> query, HistoryFilter f, TimeZoneInfo zone)
    {
        if (f.BatchId is not null) query = query.Where(c => c.ImportBatchId == f.BatchId);
        if (f.TypeId is not null) query = query.Where(c => c.CertificateTypeId == f.TypeId);
        if (f.UserId is not null) query = query.Where(c => c.CreatedByUserId == f.UserId);
        if (f.Status == "valid") query = query.Where(c => !c.IsRevoked);
        if (f.Status == "cancelled") query = query.Where(c => c.IsRevoked);
        if (f.Source == "single") query = query.Where(c => c.ImportBatchId == null);
        if (f.Source == "excel") query = query.Where(c => c.ImportBatchId != null);

        if (!string.IsNullOrWhiteSpace(f.Q))
        {
            var term = f.Q.Trim();
            var digits = CertificateRules.NormalizeQatarId(term);
            query = query.Where(c => c.Number.Contains(term) || c.PersonName.Contains(term) || (c.PersonNameAr != null && c.PersonNameAr.Contains(term))
                                     || c.Nationality.Contains(term)
                                     || (digits.Length >= 4 && c.QatarId.Contains(digits)));
        }

        if (f.ByCertificateDate)
        {
            if (f.From is { } from) query = query.Where(c => c.IssueDate >= from);
            if (f.To is { } to) query = query.Where(c => c.IssueDate <= to);
        }
        else
        {
            if (f.From is { } from)
            {
                var fromUtc = DayStartUtc(from, zone);
                query = query.Where(c => c.CreatedUtc >= fromUtc);
            }
            if (f.To is { } to)
            {
                var toUtc = DayStartUtc(to.AddDays(1), zone);
                query = query.Where(c => c.CreatedUtc < toUtc);
            }
        }
        return query;
    }

    public static DateTime DayStartUtc(DateOnly day, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified), zone);

    public static DateTime ToLocal(DateTime utc, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone);

    public static string FormatDateTime(DateTime local) => local.ToString("d MMM yyyy HH:mm", CultureInfo.InvariantCulture);

    private static readonly string[] Headers =
    [
        "Certificate No", "Name", "Name (Arabic)", "QID", "Nationality", "Certificate", "Certificate (Arabic)", "Certificate date",
        "Training from", "Training to", "Issued on", "Issued by", "Source", "Status", "Cancelled on", "Cancelled by", "Cancel reason", "Verify link",
    ];

    private static object?[] Values(HistoryRow r, Func<string, string> verifyUrl)
    {
        var c = r.Certificate;
        return
        [
            c.Number, c.PersonName, c.PersonNameAr, c.QatarId, c.Nationality, c.CourseNameEn, c.CourseNameAr, c.IssueDate,
            c.TrainingFrom, c.TrainingTo, r.IssuedOnLocal, r.IssuedBy, r.Source, c.IsRevoked ? "Cancelled" : "Valid",
            r.CancelledOnLocal, r.CancelledBy, c.RevokeReason, verifyUrl(c.VerifyCode),
        ];
    }

    /// <summary>Excel sheet with headings, filters on every column and the top row frozen.</summary>
    public static byte[] ToXlsx(IReadOnlyList<HistoryRow> rows, Func<string, string> verifyUrl, string filterSummary)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Certificates");

        for (var i = 0; i < Headers.Length; i++) ws.Cell(1, i + 1).Value = Headers[i];
        var header = ws.Range(1, 1, 1, Headers.Length);
        header.Style.Font.Bold = true;
        header.Style.Font.FontColor = XLColor.White;
        header.Style.Fill.BackgroundColor = XLColor.FromHtml("#6A1A33");

        for (var r = 0; r < rows.Count; r++)
        {
            var values = Values(rows[r], verifyUrl);
            for (var c = 0; c < values.Length; c++)
            {
                var cell = ws.Cell(r + 2, c + 1);
                switch (values[c])
                {
                    case null: break;
                    case DateOnly d:
                        cell.Value = d.ToDateTime(TimeOnly.MinValue);
                        cell.Style.DateFormat.Format = "d mmmm yyyy";
                        break;
                    case DateTime dt:
                        cell.Value = dt;
                        cell.Style.DateFormat.Format = "d mmm yyyy hh:mm";
                        break;
                    default:
                        cell.Value = values[c]!.ToString();
                        break;
                }
            }
            if (rows[r].Certificate.IsRevoked) ws.Range(r + 2, 1, r + 2, Headers.Length).Style.Font.FontColor = XLColor.FromHtml("#B91C1C");
        }

        ws.Column(4).Style.NumberFormat.Format = "@"; // QID stays text (all 11 digits)
        if (rows.Count > 0) ws.Range(1, 1, rows.Count + 1, Headers.Length).SetAutoFilter();
        ws.SheetView.FreezeRows(1);
        ws.Columns().AdjustToContents(1, Math.Min(rows.Count + 1, 500));
        ws.Column(Headers.Length).Width = Math.Min(ws.Column(Headers.Length).Width, 45); // verify link

        var info = wb.Worksheets.Add("About");
        info.Cell(1, 1).Value = "Exported";
        info.Cell(1, 2).Value = DateTime.UtcNow;
        info.Cell(1, 2).Style.DateFormat.Format = "d mmm yyyy hh:mm \"UTC\"";
        info.Cell(2, 1).Value = "Certificates";
        info.Cell(2, 2).Value = rows.Count;
        info.Cell(3, 1).Value = "Filters";
        info.Cell(3, 2).Value = filterSummary;
        info.Column(1).Style.Font.Bold = true;
        info.Columns().AdjustToContents();

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    /// <summary>CSV in UTF-8 with BOM, so Excel shows the Arabic names correctly.</summary>
    public static byte[] ToCsv(IReadOnlyList<HistoryRow> rows, Func<string, string> verifyUrl)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(",", Headers.Select(Csv)));
        foreach (var r in rows)
        {
            var values = Values(r, verifyUrl).Select(v => v switch
            {
                null => "",
                DateOnly d => CertificateRules.FormatDate(d),
                DateTime dt => FormatDateTime(dt),
                _ => v.ToString() ?? "",
            });
            sb.AppendLine(string.Join(",", values.Select(Csv)));
        }
        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(sb.ToString())];
    }

    /// <summary>Quotes a CSV value, and stops Excel treating a value starting with = + - @ as a formula.</summary>
    internal static string Csv(string value)
    {
        if (value.Length > 0 && "=+-@\t\r".Contains(value[0])) value = "'" + value;
        return value.IndexOfAny([',', '"', '\n', '\r']) >= 0 || value.StartsWith('\'') ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
    }
}
