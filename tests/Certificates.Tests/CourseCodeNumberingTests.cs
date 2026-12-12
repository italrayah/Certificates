using Certificates.Web.Services;

namespace Certificates.Tests;

/// <summary>Numbers like DDA/DRTP/2026/A0001: prefix / course code / year / letter + 4 digits.</summary>
public class CourseCodeNumberingTests
{
    [Theory]
    [InlineData(1, "A0001")]
    [InlineData(25, "A0025")]
    [InlineData(9999, "A9999")]
    [InlineData(10000, "B0001")]  // after A9999 comes B0001
    [InlineData(19998, "B9999")]
    [InlineData(19999, "C0001")]
    [InlineData(CertificateRules.MaxCodedSequence, "Z9999")]
    public void Letter_and_four_digits(int sequence, string expected)
    {
        Assert.Equal(expected, CertificateRules.FormatCodedSequence(sequence));
        Assert.Equal(sequence, CertificateRules.ParseCodedSequence(expected));
    }

    [Fact]
    public void Full_number_has_prefix_code_year_and_series()
    {
        Assert.Equal("DDA/DRTP/2026/A0001", CertificateRules.FormatCodedNumber("DDA", "DRTP", 2026, 1));
        Assert.Equal("DDA/DRTP/2027/B0001", CertificateRules.FormatCodedNumber("DDA", "DRTP", 2027, 10000));
    }

    [Fact]
    public void Longest_number_fits_the_number_column()
    {
        // Prefix (10) / code (8) / year / Z9999: the certificate number column holds 30 characters.
        var longest = CertificateRules.FormatCodedNumber("ABCDEFGHIJ", "ABCDEFGH", 2026, CertificateRules.MaxCodedSequence);
        Assert.Equal(30, longest.Length);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(CertificateRules.MaxCodedSequence + 1)]
    public void Series_outside_A0001_to_Z9999_is_refused(int sequence) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => CertificateRules.FormatCodedSequence(sequence));

    [Theory]
    [InlineData("a150", 150)]     // typed by an admin: any case, fewer digits
    [InlineData(" B0001 ", 10000)]
    [InlineData("A0000", null)]
    [InlineData("A10000", null)]
    [InlineData("150", null)]
    [InlineData("AB01", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Typed_next_number_is_read(string? text, int? expected) =>
        Assert.Equal(expected, CertificateRules.ParseCodedSequence(text));

    [Theory]
    [InlineData("DRTP", true)]
    [InlineData("DD", true)]
    [InlineData("ABCDEFGH", true)]
    [InlineData("ABCDEFGHI", false)] // longer than 8
    [InlineData("D", false)]
    [InlineData("1DRT", false)]
    [InlineData("DR-T", false)]
    [InlineData("drtp", false)]
    public void Course_code_rules(string code, bool valid) =>
        Assert.Equal(valid, CertificateRules.IsValidCourseCode(code));

    [Fact]
    public void Slashes_become_dashes_in_file_names() =>
        Assert.Equal("DDA-DRTP-2026-A0001 - ALI KHAN.pdf", CertificateRules.SafeFileName("DDA/DRTP/2026/A0001 - ALI KHAN.pdf"));

    [Fact]
    public void Counter_names_fit_the_counter_table()
    {
        // NumberCounters.Name holds 50 characters.
        Assert.Equal("Certificate:2:DRTP:2026", CertificateService.CodedCounterName(2, "DRTP", 2026));
        Assert.True(CertificateService.CodedCounterName(int.MaxValue, "ABCDEFGH", 2100).Length <= 50);
    }
}
