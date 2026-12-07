using Certificates.Web.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Certificates.Web.Services;

public sealed record IssueRequest(int CertificateTypeId, string PersonName, string QatarId, string Nationality,
    DateOnly TrainingFrom, DateOnly TrainingTo, DateOnly? IssueDate = null);

/// <summary>One person to issue a certificate to, with their training period.</summary>
public sealed record PersonRow(string Name, string QatarId, string Nationality, DateOnly TrainingFrom, DateOnly TrainingTo);

/// <summary>Issues certificates: hands out the next number and works out the certificate date.</summary>
public sealed class CertificateService(CertificatesDbContext db, IOptions<CertificateOptions> options, TimeProvider time)
{
    private readonly CertificateOptions _opt = options.Value;

    public TimeZoneInfo Zone => CertificateRules.FindZone(_opt.TimeZone);

    /// <summary>The date a certificate issued right now would carry.</summary>
    public DateOnly IssueDateForNow() => CertificateRules.IssueDateFor(time.GetUtcNow(), Zone, _opt.IssueDateOffsetDays);

    /// <summary>
    /// Staff may change the date (default today + 2 days). It must be a real date, from 2000 up to one year ahead.
    /// Returns an error message, or null when the date is fine.
    /// </summary>
    public string? CheckIssueDate(DateOnly date)
    {
        var today = CertificateRules.IssueDateFor(time.GetUtcNow(), Zone, 0);
        if (date < new DateOnly(2000, 1, 1)) return "The certificate date is too far in the past.";
        if (date > today.AddYears(1)) return "The certificate date can be at most one year ahead.";
        return null;
    }

    public string Format(int serial) => CertificateRules.FormatNumber(_opt.NumberPrefix, _opt.NumberDigits, serial);

    public async Task<int> GetNextSerialAsync(CancellationToken ct) =>
        await db.NumberCounters.Where(c => c.Name == CertificatesDbContext.CertificateCounter)
            .Select(c => c.NextValue).SingleAsync(ct);

    /// <summary>Active (not revoked) certificates of the same type already issued to this QID.</summary>
    public Task<List<Certificate>> FindExistingAsync(int typeId, string qatarId, CancellationToken ct) =>
        db.Certificates.AsNoTracking()
            .Where(c => c.CertificateTypeId == typeId && c.QatarId == qatarId && !c.IsRevoked)
            .OrderByDescending(c => c.Id).ToListAsync(ct);

    public async Task<Certificate> IssueAsync(IssueRequest req, int userId, CancellationToken ct) =>
        (await IssueManyAsync(req.CertificateTypeId, [new PersonRow(req.PersonName, req.QatarId, req.Nationality, req.TrainingFrom, req.TrainingTo)], userId, null, req.IssueDate, ct)).Single();

    /// <summary>
    /// Issues one certificate per person, with consecutive numbers, all or nothing. When <paramref name="fileName"/>
    /// is given (Excel import) the certificates are grouped in an <see cref="ImportBatch"/> for printing together.
    /// <paramref name="issueDate"/> is the date printed on all of them; null means the default (today + 2 days).
    /// </summary>
    public async Task<List<Certificate>> IssueManyAsync(int typeId, IReadOnlyList<PersonRow> people, int userId, string? fileName, DateOnly? issueDate, CancellationToken ct)
    {
        if (people.Count == 0) throw new InvalidOperationException("There is nobody to issue a certificate to.");
        var date = issueDate ?? IssueDateForNow();
        if (CheckIssueDate(date) is { } dateError) throw new InvalidOperationException(dateError);
        var type = await db.CertificateTypes.SingleOrDefaultAsync(t => t.Id == typeId && t.IsActive, ct)
            ?? throw new InvalidOperationException("Choose an active certificate type.");

        foreach (var p in people)
        {
            if (!CertificateRules.IsValidQatarId(CertificateRules.NormalizeQatarId(p.QatarId)))
                throw new InvalidOperationException($"QID '{p.QatarId}' must be 11 digits.");
            if (string.IsNullOrWhiteSpace(p.Name) || string.IsNullOrWhiteSpace(p.Nationality))
                throw new InvalidOperationException("Name and nationality are required.");
            if (CertificateRules.CheckTrainingPeriod(p.TrainingFrom, p.TrainingTo, date) is { } periodError)
                throw new InvalidOperationException($"{p.Name}: {periodError}");
        }

        // The counter update and the inserts share one transaction, so a failed save never skips numbers.
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var first = (await db.Database.SqlQuery<int>(
            $"UPDATE dbo.NumberCounters SET NextValue = NextValue + {people.Count} OUTPUT deleted.NextValue AS [Value] WHERE Name = {CertificatesDbContext.CertificateCounter}")
            .ToListAsync(ct)).Single();

        var now = time.GetUtcNow().UtcDateTime;
        ImportBatch? batch = null;
        if (fileName is not null)
        {
            batch = new ImportBatch
            {
                FileName = Path.GetFileName(fileName).Length > 260 ? Path.GetFileName(fileName)[..260] : Path.GetFileName(fileName),
                CertificateTypeId = type.Id,
                Count = people.Count,
                FirstNumber = Format(first),
                LastNumber = Format(first + people.Count - 1),
                CreatedUtc = now,
                CreatedByUserId = userId,
            };
            db.ImportBatches.Add(batch);
        }

        var certs = people.Select((p, i) => new Certificate
        {
            Serial = first + i,
            Number = Format(first + i),
            VerifyCode = CertificateRules.NewVerifyCode(),
            CertificateTypeId = type.Id,
            CourseNameEn = type.NameEn,
            CourseNameAr = type.NameAr,
            PersonName = CertificateRules.NormalizeText(p.Name),
            QatarId = CertificateRules.NormalizeQatarId(p.QatarId),
            Nationality = CertificateRules.NormalizeText(p.Nationality),
            IssueDate = date,
            TrainingFrom = p.TrainingFrom,
            TrainingTo = p.TrainingTo,
            CreatedUtc = now,
            CreatedByUserId = userId,
            ImportBatch = batch,
        }).ToList();

        db.Certificates.AddRange(certs);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return certs;
    }

    /// <summary>QIDs (of the given list) that already have an active certificate of this type.</summary>
    public async Task<HashSet<string>> AlreadyIssuedAsync(int typeId, IEnumerable<string> qatarIds, CancellationToken ct)
    {
        var ids = qatarIds.Distinct().ToList();
        var found = new HashSet<string>();
        foreach (var chunk in ids.Chunk(500))
        {
            var hits = await db.Certificates.AsNoTracking()
                .Where(c => c.CertificateTypeId == typeId && !c.IsRevoked && chunk.Contains(c.QatarId))
                .Select(c => c.QatarId).Distinct().ToListAsync(ct);
            found.UnionWith(hits);
        }
        return found;
    }

    /// <summary>Lets an admin continue numbering from an earlier system (e.g. start at 26 after RDSC000025).</summary>
    public async Task SetNextSerialAsync(int next, CancellationToken ct)
    {
        if (next < 1) throw new InvalidOperationException("The next number must be 1 or more.");
        var maxUsed = await db.Certificates.MaxAsync(c => (int?)c.Serial, ct) ?? 0;
        if (next <= maxUsed)
            throw new InvalidOperationException($"{Format(maxUsed)} is already used. The next number must be at least {maxUsed + 1}.");

        await db.NumberCounters.Where(c => c.Name == CertificatesDbContext.CertificateCounter)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.NextValue, next), ct);
    }

    public async Task RevokeAsync(int id, int userId, string? reason, CancellationToken ct)
    {
        var cert = await db.Certificates.SingleAsync(c => c.Id == id, ct);
        if (cert.IsRevoked) return;
        cert.IsRevoked = true;
        cert.RevokedUtc = time.GetUtcNow().UtcDateTime;
        cert.RevokedByUserId = userId;
        cert.RevokeReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        await db.SaveChangesAsync(ct);
    }

    /// <summary>The portal's public address (PublicBaseUrl, or the address it was opened with), without a slash at the end.</summary>
    public string PublicBase(HttpRequest request) =>
        string.IsNullOrWhiteSpace(_opt.PublicBaseUrl)
            ? $"{request.Scheme}://{request.Host}{request.PathBase}"
            : _opt.PublicBaseUrl.TrimEnd('/');

    /// <summary>The link printed in the QR code.</summary>
    public string VerifyUrl(string code, HttpRequest request) => $"{PublicBase(request)}/verify/{code}";
}
