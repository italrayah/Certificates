using Certificates.Web.Services;
using ClosedXML.Excel;

namespace Certificates.Tests;

public class ExcelImportTests
{
    private static MemoryStream Sheet(Action<IXLWorksheet> fill)
    {
        using var wb = new XLWorkbook();
        fill(wb.Worksheets.Add("Sheet1"));
        var ms = new MemoryStream();
        wb.SaveAs(ms);
        ms.Position = 0;
        return ms;
    }

    [Fact]
    public void Reads_columns_by_heading_in_any_order_and_numeric_qid()
    {
        using var s = Sheet(ws =>
        {
            ws.Cell(1, 1).Value = "Nationality";
            ws.Cell(1, 2).Value = "Student Name";
            ws.Cell(1, 3).Value = "QID No.";
            ws.Cell(2, 1).Value = "Bangladesh";
            ws.Cell(2, 2).Value = "Md Hriyad Hossain";
            ws.Cell(2, 3).Value = 29905013306; // typed as a number in Excel
        });

        var row = Assert.Single(ExcelImport.Read(s));
        Assert.Equal(("Md Hriyad Hossain", "29905013306", "Bangladesh", 2), (row.Name, row.QatarId, row.Nationality, row.RowNumber));
    }

    [Fact]
    public void Without_headings_uses_columns_A_B_C_and_skips_empty_rows()
    {
        using var s = Sheet(ws =>
        {
            ws.Cell(1, 1).Value = "Ali Khan"; ws.Cell(1, 2).Value = "28735600012"; ws.Cell(1, 3).Value = "Pakistan";
            ws.Cell(3, 1).Value = "Sara Ahmed"; ws.Cell(3, 2).Value = "29063400123"; ws.Cell(3, 3).Value = "Egypt";
        });

        var rows = ExcelImport.Read(s);
        Assert.Equal([1, 3], rows.Select(r => r.RowNumber));
    }

    [Fact]
    public void Validation_flags_missing_values_bad_qid_and_duplicates()
    {
        var rows = new List<ImportRow>
        {
            new() { RowNumber = 2, Name = " ali  khan ", QatarId = "287 3560 0012", Nationality = "pakistan" },
            new() { RowNumber = 3, Name = "", QatarId = "123", Nationality = "Egypt" },
            new() { RowNumber = 4, Name = "Sara", QatarId = "28735600012", Nationality = "" },
        };
        ExcelImport.Validate(rows);

        Assert.Equal(("ALI KHAN", "28735600012", "PAKISTAN"), (rows[0].Name, rows[0].QatarId, rows[0].Nationality));
        Assert.Contains("Same QID on rows 2, 4", rows[0].Errors);
        Assert.Contains("Name is missing", rows[1].Errors);
        Assert.Contains("QID must be 11 digits", rows[1].Errors);
        Assert.Contains("Nationality is missing", rows[2].Errors);
    }

    [Fact]
    public void Template_has_the_three_headings_and_reads_back_empty()
    {
        using var ms = new MemoryStream(ExcelImport.Template());
        using (var wb = new XLWorkbook(ms))
        {
            var ws = wb.Worksheets.First();
            Assert.Equal(["Name", "QID", "Nationality"], new[] { 1, 2, 3 }.Select(c => ws.Cell(1, c).GetString()));
        }
        ms.Position = 0;
        Assert.Empty(ExcelImport.Read(ms));
    }
}
