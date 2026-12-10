using Certificates.Web.Data;
using Certificates.Web.Services.Mail;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Certificates.Tests;

public class MailTests
{
    private static readonly Branch Main = new() { Id = Branch.MainId, NameEn = "Al Rayah Driving School", NameAr = "مدرسة الراية للسواقة", NumberPrefix = "RDSC", Design = "TemplateB" };
    private static readonly Branch Other = new() { Id = 2, NameEn = "Second Branch School", NameAr = "الفرع الثاني", NumberPrefix = "RDSB", Design = "TemplateB" };

    private static Certificate Cert(int id, string name, string qid = "", bool revoked = false) => new()
    {
        Id = id, BranchId = Branch.MainId, Serial = id, Number = $"RDSC{id:000000}", VerifyCode = $"v{id}", PersonName = name,
        QatarId = qid == "" ? $"288000006{id:00}" : qid, Nationality = "INDIA",
        CourseNameEn = "Defensive Driving Course (Motorcycle)", CourseNameAr = "دورة القيادة الدفاعية (للدراجة النارية)",
        CertificateTypeId = 1, IssueDate = new DateOnly(2026, 12, 8), CreatedByUserId = 1, IsRevoked = revoked,
    };

    [Theory]
    [InlineData("hr@company.qa", true)]
    [InlineData("first.last@sub.domain.com", true)]
    [InlineData(" hr@company.qa ", true)]
    [InlineData("hr@company", false)]
    [InlineData("hr company@x.qa", false)]
    [InlineData("a@b.qa; c@d.qa", false)]
    [InlineData("Name <hr@company.qa>", false)]
    [InlineData("", false)]
    public void Email_addresses_are_checked(string value, bool ok) => Assert.Equal(ok, CertificateEmail.IsValidAddress(value));

    [Fact]
    public void Single_email_greets_the_student_and_has_the_link()
    {
        var html = CertificateEmail.Html(Main, [Cert(1, "ALI <KHAN>")], "https://certs.example/c/abc", "Call 4000 0000");
        Assert.Contains("Dear ALI &lt;KHAN&gt;", html); // names are encoded, never raw HTML
        Assert.Contains("href=\"https://certs.example/c/abc\"", html);
        Assert.Contains("View &amp; download certificate", html);
        Assert.Contains("Call 4000 0000", html);
        Assert.Equal("Your certificate from Al Rayah Driving School", CertificateEmail.Subject(Main, 1));
    }

    [Fact]
    public void Email_carries_the_name_of_the_branch_that_issued_the_certificates()
    {
        var html = CertificateEmail.Html(Other, [Cert(1, "A"), Cert(2, "B")], "https://x/c/t", null);
        Assert.Contains("Second Branch School", html);
        Assert.Contains("الفرع الثاني", html);
        Assert.DoesNotContain("Al Rayah Driving School", html);
        Assert.Equal("2 certificates from Second Branch School", CertificateEmail.Subject(Other, 2));
    }

    [Fact]
    public void Bulk_email_lists_the_first_25_and_counts_the_rest()
    {
        var certs = Enumerable.Range(1, 30).Select(i => Cert(i, $"STUDENT {i}")).ToList();
        var html = CertificateEmail.Html(Main, certs, "https://x/c/t", null);
        Assert.Contains("30 certificates", html);
        Assert.Contains("RDSC000025", html);
        Assert.DoesNotContain("RDSC000026", html);
        Assert.Contains("and 5 more", html);
        Assert.Equal("30 certificates from Al Rayah Driving School", CertificateEmail.Subject(Main, 30));
    }

    [Fact]
    public void Email_sheet_matches_by_number_or_qid_and_groups_by_address()
    {
        var certs = new List<Certificate> { Cert(1, "A"), Cert(2, "B"), Cert(3, "C"), Cert(4, "D", revoked: true) };
        var rows = new List<EmailSheetRow>
        {
            new() { RowNumber = 2, Number = "RDSC000001", Email = "hr@company.qa" },
            new() { RowNumber = 3, QatarId = certs[1].QatarId, Email = "HR@Company.qa" },   // same address, other case
            new() { RowNumber = 4, Number = "RDSC000003", Email = "c@person.qa" },
            new() { RowNumber = 5, Number = "RDSC000004", Email = "d@person.qa" },           // cancelled
            new() { RowNumber = 6, Number = "RDSC000099", Email = "x@person.qa" },           // not in the list
            new() { RowNumber = 7, Number = "RDSC000003", Email = "" },                      // no email
            new() { RowNumber = 8, Number = "RDSC000002", Email = "not-an-email" },
        };
        EmailSheet.Match(rows, certs);

        Assert.True(rows[0].IsValid && rows[1].IsValid && rows[2].IsValid);
        Assert.Contains("Certificate is cancelled", rows[3].Errors);
        Assert.Contains("Certificate not found in this list", rows[4].Errors);
        Assert.Contains("No email", rows[5].Errors);
        Assert.Contains("Not a valid email address", rows[6].Errors);

        var groups = EmailSheet.Group(rows);
        Assert.Equal(2, groups.Count);
        Assert.Equal([1, 2], groups.Single(g => g.To.Equals("hr@company.qa", StringComparison.OrdinalIgnoreCase)).CertificateIds.OrderBy(i => i));
    }

    [Fact]
    public void Email_sheet_template_reads_back_with_emails_typed_in()
    {
        var bytes = EmailSheet.Template([Cert(1, "A"), Cert(2, "B")]);
        using var wb = new XLWorkbook(new MemoryStream(bytes));
        var ws = wb.Worksheet(1);
        ws.Cell(2, 4).Value = "a@x.qa";
        var ms = new MemoryStream();
        wb.SaveAs(ms);
        ms.Position = 0;

        var rows = EmailSheet.Read(ms);
        Assert.Equal(2, rows.Count);
        Assert.Equal(("RDSC000001", "a@x.qa"), (rows[0].Number, rows[0].Email));
        Assert.Equal("", rows[1].Email); // left empty -> skipped as "No email"
    }

    // ---- background sending ----

    private sealed class FakeSender : IMailSender
    {
        public bool SendsForReal => true;
        public List<OutgoingEmail> Sent { get; } = [];
        public Queue<Exception?> Results { get; } = new();
        public Task SendAsync(OutgoingEmail email, CancellationToken ct)
        {
            if (Results.Count > 0 && Results.Dequeue() is { } ex) throw ex;
            Sent.Add(email);
            return Task.CompletedTask;
        }
    }

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static (CertificatesDbContext Db, MailProcessor Processor, FakeSender Sender, Clock Clock) Setup()
    {
        var db = new CertificatesDbContext(new DbContextOptionsBuilder<CertificatesDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        db.Branches.Add(new Branch { Id = Main.Id, NameEn = Main.NameEn, NameAr = Main.NameAr, NumberPrefix = Main.NumberPrefix, Design = Main.Design });
        db.Certificates.AddRange(Cert(1, "A"), Cert(2, "B"));
        db.MailOuts.Add(new MailOut
        {
            Id = 1, BranchId = Branch.MainId, Token = "tok", ToAddress = "hr@company.qa", CertificateCount = 2, LinkBaseUrl = "https://certs.example",
            CreatedByUserId = 1, Status = MailStatus.Queued,
            Items = [new MailOutItem { CertificateId = 1 }, new MailOutItem { CertificateId = 2 }],
        });
        db.SaveChanges();
        var sender = new FakeSender();
        var clock = new Clock(new DateTimeOffset(2026, 12, 6, 8, 0, 0, TimeSpan.Zero));
        var processor = new MailProcessor(db, sender, Options.Create(new MailOptions { Mode = "Graph" }), clock, NullLogger<MailProcessor>.Instance);
        return (db, processor, sender, clock);
    }

    [Fact]
    public async Task Queued_email_is_sent_with_both_certificates_and_the_link()
    {
        var (db, p, sender, _) = Setup();
        Assert.True(await p.ProcessNextAsync(default));
        Assert.False(await p.ProcessNextAsync(default)); // nothing left

        var mail = db.MailOuts.Single();
        Assert.Equal(MailStatus.Sent, mail.Status);
        var email = Assert.Single(sender.Sent);
        Assert.Equal("hr@company.qa", email.To);
        Assert.Equal("Al Rayah Driving School", email.FromName);
        Assert.Contains("https://certs.example/c/tok", email.Html);
        Assert.Contains("RDSC000002", email.Html);
    }

    [Fact]
    public async Task Failures_are_retried_later_then_marked_failed()
    {
        var (db, p, sender, clock) = Setup();
        for (var i = 0; i < MailProcessor.MaxAttempts; i++) sender.Results.Enqueue(new MailNotSentException("Microsoft 365 refused the email (403)."));

        await p.ProcessNextAsync(default);
        var mail = db.MailOuts.Single();
        Assert.Equal(MailStatus.Queued, mail.Status);
        Assert.False(await p.ProcessNextAsync(default)); // waits before the next try

        for (var i = 1; i < MailProcessor.MaxAttempts; i++)
        {
            clock.Now = clock.Now.AddHours(1);
            await p.ProcessNextAsync(default);
        }
        Assert.Equal(MailStatus.Failed, mail.Status);
        Assert.Contains("403", mail.LastError);
        Assert.Empty(sender.Sent);
    }

    [Fact]
    public async Task Slow_down_from_Microsoft_waits_without_counting_as_a_failed_try()
    {
        var (db, p, sender, clock) = Setup();
        sender.Results.Enqueue(new MailThrottledException(TimeSpan.FromSeconds(30)));

        await p.ProcessNextAsync(default);
        var mail = db.MailOuts.Single();
        Assert.Equal((MailStatus.Queued, 0), (mail.Status, mail.Attempts));

        clock.Now = clock.Now.AddSeconds(31);
        await p.ProcessNextAsync(default);
        Assert.Equal(MailStatus.Sent, mail.Status);
    }
}
