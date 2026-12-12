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

    [Theory]
    [InlineData("Name (Arabic)")]
    [InlineData("Arabic Name")]
    [InlineData("الاسم بالعربي")]
    public void Arabic_name_column_is_found_by_heading_and_not_taken_for_the_English_name(string heading)
    {
        using var s = Sheet(ws =>
        {
            ws.Cell(1, 1).Value = heading; ws.Cell(1, 2).Value = "Name"; ws.Cell(1, 3).Value = "QID"; ws.Cell(1, 4).Value = "Nationality";
            ws.Cell(2, 1).Value = "علي خان"; ws.Cell(2, 2).Value = "Ali Khan"; ws.Cell(2, 3).Value = "28735600012"; ws.Cell(2, 4).Value = "Pakistan";
        });

        var row = Assert.Single(ExcelImport.Read(s));
        Assert.Equal(("Ali Khan", "علي خان"), (row.Name, row.NameAr));
    }

    [Fact]
    public void Arabic_name_is_optional_but_must_be_in_Arabic_letters()
    {
        var rows = new List<ImportRow>
        {
            new() { RowNumber = 2, Name = "Ali Khan", NameAr = "  علي   خان ", QatarId = "28735600012", Nationality = "Pakistan" },
            new() { RowNumber = 3, Name = "Sara Ahmed", NameAr = "", QatarId = "29063400123", Nationality = "Egypt" },
            new() { RowNumber = 4, Name = "Omar Ali", NameAr = "Omar Ali", QatarId = "29063400999", Nationality = "Qatar" },
        };
        ExcelImport.Validate(rows);

        Assert.True(rows[0].IsValid);
        Assert.Equal("علي خان", rows[0].NameAr);
        Assert.True(rows[1].IsValid); // issued without an Arabic name
        Assert.Contains("No Arabic name", rows[1].Warnings);
        Assert.Empty(rows[0].Warnings);
        Assert.Contains("Type the name in Arabic letters", rows[2].Errors);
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
    public void Template_has_the_headings_and_reads_back_empty()
    {
        using var ms = new MemoryStream(ExcelImport.Template());
        using (var wb = new XLWorkbook(ms))
        {
            var ws = wb.Worksheets.First();
            Assert.Equal(["Name", "Name (Arabic)", "QID", "Nationality"], new[] { 1, 2, 3, 4 }.Select(c => ws.Cell(1, c).GetString()));
        }
        ms.Position = 0;
        Assert.Empty(ExcelImport.Read(ms));
    }
}
