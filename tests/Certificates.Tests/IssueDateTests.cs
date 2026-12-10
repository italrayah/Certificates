using Certificates.Web.Services;
using Microsoft.Extensions.Options;

namespace Certificates.Tests;

public class IssueDateTests
{
    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    // 6 Dec 2026, 09:00 in Doha. CheckIssueDate and IssueDateForNow don't touch the database.
    private static readonly CertificateService Service = new(null!, null!, Options.Create(new CertificateOptions()),
        new FixedTime(new DateTimeOffset(2026, 12, 6, 6, 0, 0, TimeSpan.Zero)));

    [Fact]
    public void Default_is_today_plus_two_days() =>
        Assert.Equal(new DateOnly(2026, 12, 8), Service.IssueDateForNow());

    [Theory]
    [InlineData(2026, 12, 8)]   // default
    [InlineData(2026, 11, 20)]  // earlier date (course finished before)
    [InlineData(2027, 12, 6)]   // exactly one year ahead
    public void Changed_dates_within_limits_are_allowed(int y, int m, int d) =>
        Assert.Null(Service.CheckIssueDate(new DateOnly(y, m, d)));

    [Theory]
    [InlineData(2027, 12, 7)]
    [InlineData(1999, 12, 31)]
    public void Dates_outside_limits_are_refused(int y, int m, int d) =>
        Assert.NotNull(Service.CheckIssueDate(new DateOnly(y, m, d)));
}
