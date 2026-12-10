using Certificates.Web.Data;
using Certificates.Web.Services;

namespace Certificates.Tests;

public class BranchRulesTests
{
    [Theory]
    [InlineData("علي خان", null)]
    [InlineData("محمد عبد الله", null)]
    [InlineData("", "Enter the name in Arabic.")]
    [InlineData("Ali Khan", "Type the name in Arabic letters.")]
    [InlineData("علي Khan", "Type the name in Arabic letters.")]
    public void Arabic_name_must_be_Arabic_letters(string name, string? error) =>
        Assert.Equal(error, CertificateRules.CheckArabicName(CertificateRules.NormalizeArabicName(name)));

    [Fact]
    public void Arabic_name_spaces_are_tidied_and_length_is_limited()
    {
        Assert.Equal("علي خان", CertificateRules.NormalizeArabicName("  علي    خان "));
        Assert.Equal("The Arabic name is longer than 150 characters.", CertificateRules.CheckArabicName(new string('ع', 151)));
    }

    [Theory]
    [InlineData("RDSC", true)]
    [InlineData("RDS2", true)]
    [InlineData("AB", true)]
    [InlineData("A", false)]           // too short
    [InlineData("ABCDEFGHIJK", false)] // too long
    [InlineData("2RDS", false)]        // must start with a letter
    [InlineData("rdsc", false)]        // capitals only (the form upper-cases what is typed)
    [InlineData("RD-SC", false)]
    public void Number_prefix_rules(string prefix, bool valid) =>
        Assert.Equal(valid, CertificateRules.IsValidPrefix(prefix));

    [Fact]
    public void Course_detail_lines_are_tidied_and_empty_ones_dropped()
    {
        Assert.Equal("Training duration: 4 hours (one day)\nTraining format: Theory-based",
            CertificateRules.NormalizeLines("  Training duration:  4 hours (one day) \r\n\r\nTraining format: Theory-based\n"));
        Assert.Null(CertificateRules.NormalizeLines(" \n "));
        Assert.Equal(2, CertificateRules.LineCount("a\nb"));
        Assert.Empty(CertificateRules.Lines(null));
    }

    [Fact]
    public void Dallah_design_is_available_and_unknown_designs_fall_back_to_Template_B()
    {
        Assert.Equal("~/Views/Certificates/_SheetDallah.cshtml", CertificateDesigns.Get("Dallah").Partial);
        Assert.True(CertificateDesigns.Get("Dallah").LogoWide);
        Assert.Equal("TemplateB", CertificateDesigns.Get("Nope").Key);
    }

    [Fact]
    public void Dallah_pages_use_the_navy_theme_and_Al_Rayah_keeps_the_default_colours()
    {
        Assert.Equal("theme-dallah", CertificateDesigns.Get("Dallah").Theme);
        Assert.Null(CertificateDesigns.Get("TemplateB").Theme);
        // The theme class must exist in the stylesheet, or Dallah pages would silently show the default colours.
        var css = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..",
            "src", "Certificates.Web", "wwwroot", "css", "site.css"));
        Assert.Contains("body.theme-dallah", css);
    }

    [Fact]
    public void Each_branch_counts_its_own_numbers_and_the_main_branch_keeps_the_existing_counter()
    {
        Assert.Equal(CertificatesDbContext.CertificateCounter, Branch.CounterName(Branch.MainId));
        Assert.Equal($"{CertificatesDbContext.CertificateCounter}:2", Branch.CounterName(2));
    }
}
