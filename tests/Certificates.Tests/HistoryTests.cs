using System.Text;
using Certificates.Web.Data;
using Certificates.Web.Services;
using ClosedXML.Excel;

namespace Certificates.Tests;

public class HistoryTests
{
    private static readonly TimeZoneInfo Qatar = TimeZoneInfo.FindSystemTimeZoneById("Asia/Qatar");

    private static Certificate Cert(int serial, string name, DateTime createdUtc, DateOnly issueDate, int user = 1, int? batch = null, bool revoked = false) => new()
    {
        Id = serial, Serial = serial, Number = $"RDSC{serial:000000}", VerifyCode = $"code{serial}", PersonName = name,
        QatarId = $"288000002{serial:00}", Nationality = "INDIA", CourseNameEn = "Defensive Driving Course (Motorcycle)",
        CourseNameAr = "دورة القيادة الدفاعية (للدراجة النارية)", CertificateTypeId = 1, CreatedUtc = createdUtc, IssueDate = issueDate,
        CreatedByUserId = user, ImportBatchId = batch, IsRevoked = revoked,
    };

    private static readonly List<Certificate> Data =
    [
        // 5 Dec 22:30 UTC is already 6 Dec in Doha
        Cert(1, "ALI KHAN", new DateTime(2026, 12, 5, 22, 30, 0), new DateOnly(2026, 12, 8)),
        Cert(2, "SARA AHMED", new DateTime(2026, 12, 4, 8, 0, 0), new DateOnly(2026, 12, 20), user: 2, batch: 7),
        Cert(3, "JOHN SMITH", new DateTime(2026, 11, 30, 8, 0, 0), new DateOnly(2026, 12, 2), revoked: true),
    ];

    private static List<int> Run(HistoryFilter f) =>
        CertificateHistory.Apply(Data.AsQueryable(), f, Qatar).Select(c => c.Serial).OrderBy(s => s).ToList();

    [Fact]
    public void No_filters_returns_everything() => Assert.Equal([1, 2, 3], Run(new HistoryFilter()));

    [Fact]
    public void Issued_date_range_uses_Qatar_days() =>
        Assert.Equal([1], Run(new HistoryFilter { From = new DateOnly(2026, 12, 6), To = new DateOnly(2026, 12, 6) }));

    [Fact]
    public void Certificate_date_range_uses_printed_date() =>
        Assert.Equal([2], Run(new HistoryFilter { DateField = "certificate", From = new DateOnly(2026, 12, 15) }));

    [Fact]
    public void Status_user_and_source_filters()
    {
        Assert.Equal([3], Run(new HistoryFilter { Status = "cancelled" }));
        Assert.Equal([1, 2], Run(new HistoryFilter { Status = "valid" }));
        Assert.Equal([2], Run(new HistoryFilter { UserId = 2 }));
        Assert.Equal([2], Run(new HistoryFilter { Source = "excel" }));
        Assert.Equal([1, 3], Run(new HistoryFilter { Source = "single" }));
    }

    [Fact]
    public void Search_matches_name_number_and_qid()
    {
        Assert.Equal([2], Run(new HistoryFilter { Q = "SARA" })); // SQL Server also matches lower case
        Assert.Equal([3], Run(new HistoryFilter { Q = "RDSC000003" }));
        Assert.Equal([1], Run(new HistoryFilter { Q = "28800000201" }));
    }

    private static List<HistoryRow> Rows() => Data.Select(c => new HistoryRow(c, "Test Admin",
        CertificateHistory.ToLocal(c.CreatedUtc, Qatar), c.ImportBatchId is null ? "New certificate" : "Excel import #7 (a.xlsx)",
        c.IsRevoked ? "Test Admin" : null, null)).ToList();

    [Fact]
    public void Excel_export_has_headings_all_rows_and_text_qids()
    {
        var bytes = CertificateHistory.ToXlsx(Rows(), code => $"https://example.qa/verify/{code}", "All certificates");
        using var wb = new XLWorkbook(new MemoryStream(bytes));
        var ws = wb.Worksheet("Certificates");
        Assert.Equal("Certificate No", ws.Cell(1, 1).GetString());
        Assert.Equal("RDSC000003", ws.Cell(4, 1).GetString());
        Assert.Equal("Name (Arabic)", ws.Cell(1, 3).GetString());
        Assert.Equal("28800000201", ws.Cell(2, 4).GetString());
        Assert.Equal("Training from", ws.Cell(1, 9).GetString());
        Assert.Equal("Cancelled", ws.Cell(4, 14).GetString());
        Assert.Equal("https://example.qa/verify/code1", ws.Cell(2, 18).GetString());
    }

    [Fact]
    public void Csv_export_is_utf8_with_bom_and_quotes_values()
    {
        var bytes = CertificateHistory.ToCsv(Rows(), code => code);
        Assert.Equal(Encoding.UTF8.GetPreamble(), bytes[..3]);
        var text = Encoding.UTF8.GetString(bytes[3..]);
        Assert.Contains("\"Defensive Driving Course (Motorcycle)\"".Trim('"'), text);
        Assert.Contains("دورة القيادة الدفاعية", text);
        Assert.Equal(4, text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
    }

    [Theory]
    [InlineData("plain", "plain")]
    [InlineData("a,b", "\"a,b\"")]
    [InlineData("say \"hi\"", "\"say \"\"hi\"\"\"")]
    [InlineData("=1+1", "\"'=1+1\"")]
    public void Csv_values_are_escaped(string input, string expected) =>
        Assert.Equal(expected, CertificateHistory.Csv(input));
}
