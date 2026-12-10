using Certificates.Web.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Certificates.Web.Services.Mail;

/// <summary>One email to send: the address and the certificates it covers.</summary>
public sealed record MailRequest(string To, IReadOnlyCollection<int> CertificateIds);

/// <summary>Puts emails in the queue (database). The background sender picks them up; nothing waits for Microsoft.</summary>
public sealed class MailQueue(CertificatesDbContext db, IBranchScope branch, IOptions<MailOptions> options, TimeProvider time)
{
    public const int MaxCertificatesPerEmail = 2000;

    public bool Enabled => options.Value.Enabled;

    /// <summary>The address recipients open: /c/{token}.</summary>
    public static string Link(MailOut m) => $"{m.LinkBaseUrl.TrimEnd('/')}/c/{m.Token}";

    public async Task<List<MailOut>> QueueAsync(IReadOnlyList<MailRequest> requests, int userId, string linkBaseUrl, int? batchId, CancellationToken ct)
    {
        if (!Enabled) throw new MailNotSentException("Email is turned off on this portal (Mail settings).");
        if (requests.Count == 0) throw new InvalidOperationException("There is nothing to send.");

        var now = time.GetUtcNow().UtcDateTime;
        var queued = new List<MailOut>();
        foreach (var r in requests)
        {
            if (!CertificateEmail.IsValidAddress(r.To)) throw new InvalidOperationException($"'{r.To}' is not a valid email address.");
            var ids = r.CertificateIds.Distinct().ToList();
            if (ids.Count == 0) continue;
            if (ids.Count > MaxCertificatesPerEmail) throw new InvalidOperationException($"One email can hold at most {MaxCertificatesPerEmail} certificates.");

            var mail = new MailOut
            {
                BranchId = branch.BranchId ?? Branch.MainId,
                Token = CertificateRules.NewVerifyCode(24),
                ToAddress = r.To.Trim(),
                CertificateCount = ids.Count,
                LinkBaseUrl = linkBaseUrl,
                ImportBatchId = batchId,
                CreatedUtc = now,
                CreatedByUserId = userId,
                Status = MailStatus.Queued,
                Items = ids.Select(id => new MailOutItem { CertificateId = id }).ToList(),
            };
            db.MailOuts.Add(mail);
            queued.Add(mail);
        }

        // All certificates must exist in this branch (the branch filter hides the others) and not be cancelled.
        var allIds = queued.SelectMany(m => m.Items.Select(i => i.CertificateId)).Distinct().ToList();
        var valid = 0;
        foreach (var chunk in allIds.Chunk(1000))
            valid += await db.Certificates.CountAsync(c => chunk.Contains(c.Id) && !c.IsRevoked, ct);
        if (valid != allIds.Count) throw new InvalidOperationException("Some certificates don't exist or are cancelled; they can't be emailed.");

        await db.SaveChangesAsync(ct);
        return queued;
    }

    public async Task RetryAsync(int mailOutId, CancellationToken ct)
    {
        var m = await db.MailOuts.SingleAsync(x => x.Id == mailOutId, ct);
        if (m.Status != MailStatus.Failed) return;
        m.Status = MailStatus.Queued;
        m.Attempts = 0;
        m.NextAttemptUtc = null;
        m.LastError = null;
        await db.SaveChangesAsync(ct);
    }
}

/// <summary>Sends one queued email at a time. Separate from the background loop so it can be tested.</summary>
public sealed class MailProcessor(CertificatesDbContext db, IMailSender sender, IOptions<MailOptions> options, TimeProvider time, ILogger<MailProcessor> logger)
{
    public const int MaxAttempts = 4;

    /// <summary>After a restart, emails left half-way ("Sending") go back to the queue.</summary>
    public Task<int> ReleaseStuckAsync(CancellationToken ct) =>
        db.MailOuts.Where(m => m.Status == MailStatus.Sending)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.Status, MailStatus.Queued), ct);

    /// <summary>Sends the next due email. Returns false when nothing is waiting.</summary>
    public async Task<bool> ProcessNextAsync(CancellationToken ct)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var mail = await db.MailOuts
            .Where(m => m.Status == MailStatus.Queued && (m.NextAttemptUtc == null || m.NextAttemptUtc <= now))
            .OrderBy(m => m.Id).FirstOrDefaultAsync(ct);
        if (mail is null) return false;

        mail.Status = MailStatus.Sending;
        mail.Attempts++;
        await db.SaveChangesAsync(ct);

        try
        {
            var certs = await db.MailOutItems.AsNoTracking().Where(i => i.MailOutId == mail.Id)
                .Select(i => i.Certificate!).OrderBy(c => c.Serial).ToListAsync(ct);
            var branch = await db.Branches.AsNoTracking().SingleOrDefaultAsync(b => b.Id == mail.BranchId, ct)
                ?? throw new MailNotSentException("The branch of these certificates no longer exists.");
            var html = CertificateEmail.Html(branch, certs, MailQueue.Link(mail), options.Value.ContactText);
            await sender.SendAsync(new OutgoingEmail(mail.ToAddress, CertificateEmail.Subject(branch, certs.Count), html, branch.NameEn), ct);

            mail.Status = sender.SendsForReal ? MailStatus.Sent : MailStatus.Saved;
            mail.SentUtc = time.GetUtcNow().UtcDateTime;
            mail.LastError = null;
            mail.NextAttemptUtc = null;
        }
        catch (MailThrottledException ex)
        {
            mail.Status = MailStatus.Queued;
            mail.Attempts--; // being told to wait is not a failed try
            mail.NextAttemptUtc = time.GetUtcNow().UtcDateTime + ex.RetryAfter;
            mail.LastError = ex.Message;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var reason = ex is MailNotSentException ? ex.Message : "Unexpected error while sending.";
            if (ex is not MailNotSentException) logger.LogError(ex, "Email {Id} to {To} failed", mail.Id, mail.ToAddress);
            mail.LastError = reason.Length > 500 ? reason[..500] : reason;
            if (mail.Attempts >= MaxAttempts)
            {
                mail.Status = MailStatus.Failed;
                mail.NextAttemptUtc = null;
            }
            else
            {
                mail.Status = MailStatus.Queued;
                mail.NextAttemptUtc = time.GetUtcNow().UtcDateTime + TimeSpan.FromMinutes(2 * mail.Attempts);
            }
        }
        await db.SaveChangesAsync(CancellationToken.None);
        return true;
    }
}

/// <summary>Background loop: sends queued emails one by one, within Microsoft 365's limit (Mail:MessagesPerMinute).</summary>
public sealed class MailWorker(IServiceScopeFactory scopes, IOptions<MailOptions> options, ILogger<MailWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var released = await scope.ServiceProvider.GetRequiredService<MailProcessor>().ReleaseStuckAsync(stoppingToken);
            if (released > 0) logger.LogInformation("{Count} emails put back in the queue after a restart", released);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not check the email queue at start");
        }

        var gap = TimeSpan.FromMilliseconds(60_000.0 / Math.Clamp(options.Value.MessagesPerMinute, 1, 120));
        while (!stoppingToken.IsCancellationRequested)
        {
            bool sentOne;
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                sentOne = await scope.ServiceProvider.GetRequiredService<MailProcessor>().ProcessNextAsync(stoppingToken);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                logger.LogError(ex, "Email queue error");
                sentOne = false;
            }

            try { await Task.Delay(sentOne ? gap : TimeSpan.FromSeconds(5), stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }
}
