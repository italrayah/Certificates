using Certificates.Web.Services;

namespace Certificates.Tests;

public class CertificateRulesTests
{
    private static readonly TimeZoneInfo Qatar = TimeZoneInfo.FindSystemTimeZoneById("Asia/Qatar");

    [Theory]
    [InlineData(25, "RDSC000025")]
    [InlineData(1, "RDSC000001")]
    [InlineData(1234567, "RDSC1234567")]
    public void Number_is_prefix_plus_padded_serial(int serial, string expected) =>
        Assert.Equal(expected, CertificateRules.FormatNumber("RDSC", 6, serial));

    [Fact]
    public void Issue_date_is_two_days_after_today_in_Qatar()
    {
        var now = new DateTimeOffset(2026, 11, 8, 9, 0, 0, TimeSpan.Zero); // 12:00 in Doha
        Assert.Equal(new DateOnly(2026, 11, 10), CertificateRules.IssueDateFor(now, Qatar, 2));
    }

    [Fact]
    public void Issue_date_uses_Qatar_day_not_UTC_day()
    {
        var now = new DateTimeOffset(2026, 11, 8, 22, 30, 0, TimeSpan.Zero); // already 9 Nov 01:30 in Doha
        Assert.Equal(new DateOnly(2026, 11, 11), CertificateRules.IssueDateFor(now, Qatar, 2));
    }

    [Fact]
    public void Issue_date_crosses_month_and_year()
    {
        var now = new DateTimeOffset(2026, 12, 30, 8, 0, 0, TimeSpan.Zero);
        Assert.Equal(new DateOnly(2027, 1, 1), CertificateRules.IssueDateFor(now, Qatar, 2));
    }

    [Fact]
    public void Date_is_printed_like_the_sample() =>
        Assert.Equal("10 November 2026", CertificateRules.FormatDate(new DateOnly(2026, 11, 10)));

    [Theory]
    [InlineData("29905013306", "29905013306", true)]
    [InlineData(" 299-0501-3306 ", "29905013306", true)]
    [InlineData("2990501330", "2990501330", false)]
    [InlineData("299050133061", "299050133061", false)]
    [InlineData("", "", false)]
    public void Qid_is_cleaned_and_must_be_11_digits(string input, string cleaned, bool valid)
    {
        var n = CertificateRules.NormalizeQatarId(input);
        Assert.Equal(cleaned, n);
        Assert.Equal(valid, CertificateRules.IsValidQatarId(n));
    }

    [Fact]
    public void Text_is_trimmed_single_spaced_and_upper_case() =>
        Assert.Equal("MD HRIYAD HOSSAIN HARIS UDDIN", CertificateRules.NormalizeText("  md hriyad   hossain haris uddin "));

    [Fact]
    public void Qid_is_masked_on_verify_page() =>
        Assert.Equal("299*****306", CertificateRules.MaskQatarId("29905013306"));

    [Fact]
    public void Verify_codes_are_random_and_url_safe()
    {
        var codes = Enumerable.Range(0, 1000).Select(_ => CertificateRules.NewVerifyCode()).ToList();
        Assert.Equal(1000, codes.Distinct().Count());
        Assert.All(codes, c => Assert.Matches("^[a-z2-9]{16}$", c));
    }

    [Fact]
    public void Qr_code_is_svg()
    {
        var svg = QrCodes.Svg("https://example.qa/verify/abcdefgh23456789");
        Assert.Contains("<svg", svg);
        Assert.Contains("viewBox", svg);
    }
}
