using Certificates.Web.Services;
using ClosedXML.Excel;

namespace Certificates.Tests;

public class TrainingPeriodTests
{
    private static readonly DateOnly Issue = new(2026, 12, 9);

    [Fact]
    public void A_period_ending_on_or_before_the_certificate_date_is_fine()
    {
        Assert.Null(CertificateRules.CheckTrainingPeriod(new(2026, 12, 1), new(2026, 12, 7), Issue));
        Assert.Null(CertificateRules.CheckTrainingPeriod(new(2026, 12, 9), new(2026, 12, 9), Issue)); // one-day course on the date itself
    }

    [Fact]
    public void Missing_reversed_or_late_periods_are_refused()
    {
        Assert.NotNull(CertificateRules.CheckTrainingPeriod(null, new(2026, 12, 7), Issue));
        Assert.NotNull(CertificateRules.CheckTrainingPeriod(new(2026, 12, 1), null, Issue));
        Assert.NotNull(CertificateRules.CheckTrainingPeriod(new(2026, 12, 8), new(2026, 12, 7), Issue));
        Assert.NotNull(CertificateRules.CheckTrainingPeriod(new(2026, 12, 1), new(2026, 12, 10), Issue));
        Assert.NotNull(CertificateRules.CheckTrainingPeriod(new(1999, 12, 31), new(2026, 12, 7), Issue));
    }

    [Theory]
    [InlineData("07/12/2026")]
    [InlineData("7/12/2026")]
    [InlineData("7-12-2026")]
    [InlineData("2026-12-07")]
    [InlineData("7 Dec 2026")]
    [InlineData("7 December 2026")]
    [InlineData(" 07.12.2026 ")]
    public void Dates_are_read_day_first(string text) =>
        Assert.Equal(new DateOnly(2026, 12, 7), CertificateRules.ParseDate(text));

    [Theory]
    [InlineData("")]
    [InlineData("next week")]
    [InlineData("31/02/2026")]
    public void Non_dates_give_null(string text) => Assert.Null(CertificateRules.ParseDate(text));

    [Fact]
    public void Short_date_for_the_period_boxes() =>
        Assert.Equal("7 Dec 2026", CertificateRules.FormatShortDate(new(2026, 12, 7)));

    [Fact]
    public void Optional_training_columns_give_a_row_its_own_period()
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Students");
        ws.Cell(1, 1).Value = "Name"; ws.Cell(1, 2).Value = "QID"; ws.Cell(1, 3).Value = "Nationality";
        ws.Cell(1, 4).Value = "Training From"; ws.Cell(1, 5).Value = "Training To";
        ws.Cell(2, 1).Value = "Ali Khan"; ws.Cell(2, 2).Value = "28735600012"; ws.Cell(2, 3).Value = "Pakistan";
        ws.Cell(2, 4).Value = new DateTime(2026, 12, 1); ws.Cell(2, 5).Value = "05/12/2026"; // a real date and a typed one
        ws.Cell(3, 1).Value = "Sara Ahmed"; ws.Cell(3, 2).Value = "29063400123"; ws.Cell(3, 3).Value = "Egypt"; // no dates
        ws.Cell(4, 1).Value = "Omar Ali"; ws.Cell(4, 2).Value = "29063400999"; ws.Cell(4, 3).Value = "Qatar";
        ws.Cell(4, 4).Value = "soon";
        ws.Cell(1, 6).Value = "Name (Arabic)";
        ws.Cell(2, 6).Value = "علي خان"; ws.Cell(3, 6).Value = "سارة أحمد"; ws.Cell(4, 6).Value = "عمر علي";
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        ms.Position = 0;

        var rows = ExcelImport.Read(ms);
        ExcelImport.Validate(rows);

        Assert.Equal((new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 5)), (rows[0].TrainingFrom!.Value, rows[0].TrainingTo!.Value));
        Assert.True(rows[0].IsValid);
        Assert.False(rows[1].HasOwnPeriod);
        Assert.True(rows[1].IsValid);
        Assert.False(rows[2].IsValid);
        Assert.Contains(rows[2].Errors, e => e.Contains("not a date"));
    }

    [Fact]
    public void Template_has_the_optional_training_columns()
    {
        using var wb = new XLWorkbook(new MemoryStream(ExcelImport.Template()));
        var ws = wb.Worksheet(1);
        Assert.Equal(["Name", "Name (Arabic)", "QID", "Nationality", "Training From", "Training To"], Enumerable.Range(1, 6).Select(c => ws.Cell(1, c).GetString()));
    }
}
