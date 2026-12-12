using Certificates.Web.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Certificates.Web.Services;

public sealed record IssueRequest(int CertificateTypeId, string PersonName, string PersonNameAr, string QatarId, string Nationality,
    DateOnly TrainingFrom, DateOnly TrainingTo, DateOnly? IssueDate = null);

/// <summary>One person to issue a certificate to, with their training period.</summary>
public sealed record PersonRow(string Name, string NameAr, string QatarId, string Nationality, DateOnly TrainingFrom, DateOnly TrainingTo);

/// <summary>
/// Issues certificates for the signed-in user's branch: hands out the branch's next number and works out the
/// certificate date. Each branch has its own number series (its prefix and its own counter).
/// </summary>
public sealed class CertificateService(CertificatesDbContext db, BranchDirectory branches, IOptions<CertificateOptions> options, TimeProvider time)
{
    private readonly CertificateOptions _opt = options.Value;

    public TimeZoneInfo Zone => CertificateRules.FindZone(_opt.TimeZone);

    /// <summary>The branch the signed-in user works in.</summary>
    public Task<Branch> BranchAsync(CancellationToken ct) => branches.CurrentAsync(ct);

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

    public string Format(Branch branch, int serial) => CertificateRules.FormatNumber(branch.NumberPrefix, _opt.NumberDigits, serial);

    public async Task<int> GetNextSerialAsync(Branch branch, CancellationToken ct) =>
        await db.NumberCounters.Where(c => c.Name == Branch.CounterName(branch.Id))
            .Select(c => (int?)c.NextValue).SingleOrDefaultAsync(ct) ?? 1;

    /// <summary>
    /// Counter of one course code in one year (course-code numbering). Keyed by the code, not the type, so a code
    /// moved to another type, or given back later, continues its own series and never repeats a number.
    /// </summary>
    public static string CodedCounterName(int branchId, string code, int year) =>
        $"{CertificatesDbContext.CertificateCounter}:{branchId}:{code}:{year}";

    /// <summary>Next place (1 = A0001) in a course code's series for a year.</summary>
    public async Task<int> GetNextCodedAsync(int branchId, string code, int year, CancellationToken ct)
    {
        var name = CodedCounterName(branchId, code, year);
        return await db.NumberCounters.Where(c => c.Name == name).Select(c => (int?)c.NextValue).SingleOrDefaultAsync(ct) ?? 1;
    }

    /// <summary>
    /// The numbers the next <paramref name="count"/> certificates would get, to show before issuing. With course-code
    /// numbering they depend on the course and on the year of the certificate date.
    /// </summary>
    public async Task<(string First, string Last)> PreviewNumbersAsync(Branch branch, CertificateType? type, DateOnly date, int count, CancellationToken ct)
    {
        count = Math.Max(1, count);
        if (!branch.UsesCourseCodes)
        {
            var next = await GetNextSerialAsync(branch, ct);
            return (Format(branch, next), Format(branch, next + count - 1));
        }
        if (type is null || string.IsNullOrEmpty(type.NumberCode))
        {
            var pattern = $"{branch.NumberPrefix}/{(type is null ? "course code" : "(no course code)")}/{date.Year}/…";
            return (pattern, pattern);
        }
        var code = type.NumberCode;
        var first = await GetNextCodedAsync(branch.Id, code, date.Year, ct);
        string At(int seq) => seq <= CertificateRules.MaxCodedSequence
            ? CertificateRules.FormatCodedNumber(branch.NumberPrefix, code, date.Year, seq)
            : "(series full)";
        return (At(first), At(first + count - 1));
    }

    /// <summary>The next number of a branch, for lists: with course codes, that of its first course (and how many more).</summary>
    public async Task<string> NextNumberLabelAsync(Branch branch, CancellationToken ct)
    {
        if (!branch.UsesCourseCodes) return Format(branch, await GetNextSerialAsync(branch, ct));
        var date = IssueDateForNow();
        var coded = (await db.CertificateTypes.IgnoreQueryFilters().AsNoTracking()
                .Where(t => t.BranchId == branch.Id && t.IsActive && t.NumberCode != null)
                .OrderBy(t => t.NameEn).ToListAsync(ct))
            .DistinctBy(t => t.NumberCode).ToList();
        if (coded.Count == 0) return $"{branch.NumberPrefix}/(course code)/{date.Year}/A0001";
        var first = (await PreviewNumbersAsync(branch, coded[0], date, 1, ct)).First;
        return coded.Count == 1 ? first : $"{first} (+{coded.Count - 1} more course{(coded.Count == 2 ? "" : "s")})";
    }

    /// <summary>Highest place used in a course code's series for a year, under any prefix the branch had (0 = none).</summary>
    public async Task<int> MaxCodedUsedAsync(int branchId, string code, int year, CancellationToken ct)
    {
        // The code is letters and digits only (checked when saved), so it is safe inside LIKE.
        var pattern = $"%/{code}/{year}/%";
        var numbers = await db.Certificates.IgnoreQueryFilters()
            .Where(c => c.BranchId == branchId && EF.Functions.Like(c.Number, pattern))
            .Select(c => c.Number).ToListAsync(ct);
        return numbers.Select(n => CertificateRules.ParseCodedSequence(n[(n.LastIndexOf('/') + 1)..]) ?? 0).DefaultIfEmpty(0).Max();
    }

    /// <summary>
    /// Lets an admin continue a course's series from an earlier system (e.g. start 2026 at A0150 after paper
    /// certificates). It can't go back to a number already used.
    /// </summary>
    public async Task SetNextCodedAsync(string code, int year, int next, CancellationToken ct)
    {
        var branch = await BranchAsync(ct);
        if (!branch.UsesCourseCodes) throw new InvalidOperationException("This branch doesn't number by course code.");
        if (!CertificateRules.IsValidCourseCode(code)) throw new InvalidOperationException("Choose the course code.");
        if (year is < 2000 or > 2100) throw new InvalidOperationException("Enter the year.");
        if (next is < 1 or > CertificateRules.MaxCodedSequence) throw new InvalidOperationException("Enter the next number as a letter and up to 4 digits, e.g. A0150.");
        var maxUsed = await MaxCodedUsedAsync(branch.Id, code, year, ct);
        if (next <= maxUsed)
            throw new InvalidOperationException($"{CertificateRules.FormatCodedNumber(branch.NumberPrefix, code, year, maxUsed)} is already used. " +
                $"The next number must be at least {CertificateRules.FormatCodedSequence(Math.Min(maxUsed + 1, CertificateRules.MaxCodedSequence))}.");

        var name = CodedCounterName(branch.Id, code, year);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await EnsureCounterRowAsync(name, ct);
        await db.NumberCounters.Where(c => c.Name == name).ExecuteUpdateAsync(s => s.SetProperty(c => c.NextValue, next), ct);
        await tx.CommitAsync(ct);
    }

    /// <summary>Adds a counter row starting at 1 when missing; the lock makes two first issues at once wait for each other.</summary>
    private Task EnsureCounterRowAsync(string name, CancellationToken ct) =>
        db.Database.ExecuteSqlAsync(
            $"IF NOT EXISTS (SELECT 1 FROM dbo.NumberCounters WITH (UPDLOCK, HOLDLOCK) WHERE Name = {name}) INSERT INTO dbo.NumberCounters (Name, NextValue) VALUES ({name}, 1)", ct);

    /// <summary>Active (not revoked) certificates of the same type already issued to this QID.</summary>
    public Task<List<Certificate>> FindExistingAsync(int typeId, string qatarId, CancellationToken ct) =>
        db.Certificates.AsNoTracking()
            .Where(c => c.CertificateTypeId == typeId && c.QatarId == qatarId && !c.IsRevoked)
            .OrderByDescending(c => c.Id).ToListAsync(ct);

    public async Task<Certificate> IssueAsync(IssueRequest req, int userId, CancellationToken ct) =>
        (await IssueManyAsync(req.CertificateTypeId,
            [new PersonRow(req.PersonName, req.PersonNameAr, req.QatarId, req.Nationality, req.TrainingFrom, req.TrainingTo)],
            userId, null, req.IssueDate, ct)).Single();

    /// <summary>
    /// Issues one certificate per person, with consecutive numbers of the branch, all or nothing. When
    /// <paramref name="fileName"/> is given (Excel import) the certificates are grouped in an <see cref="ImportBatch"/>
    /// for printing together. <paramref name="issueDate"/> is the date printed on all of them; null means the default.
    /// </summary>
    public async Task<List<Certificate>> IssueManyAsync(int typeId, IReadOnlyList<PersonRow> people, int userId, string? fileName, DateOnly? issueDate, CancellationToken ct)
    {
        if (people.Count == 0) throw new InvalidOperationException("There is nobody to issue a certificate to.");
        var date = issueDate ?? IssueDateForNow();
        if (CheckIssueDate(date) is { } dateError) throw new InvalidOperationException(dateError);
        var branch = await BranchAsync(ct);
        var type = await db.CertificateTypes.SingleOrDefaultAsync(t => t.Id == typeId && t.IsActive && t.BranchId == branch.Id, ct)
            ?? throw new InvalidOperationException("Choose an active certificate type.");
        var coded = branch.UsesCourseCodes;
        var code = type.NumberCode ?? "";
        if (coded && !CertificateRules.IsValidCourseCode(code))
            throw new InvalidOperationException($"\"{type.NameEn}\" has no course code for its numbers yet (e.g. DRTP). An admin must add it under Certificate types.");

        foreach (var p in people)
        {
            if (!CertificateRules.IsValidQatarId(CertificateRules.NormalizeQatarId(p.QatarId)))
                throw new InvalidOperationException($"QID '{p.QatarId}' must be 11 digits.");
            if (string.IsNullOrWhiteSpace(p.Name) || string.IsNullOrWhiteSpace(p.Nationality))
                throw new InvalidOperationException("Name and nationality are required.");
            // The Arabic name is optional; when given it must be in Arabic letters.
            if (CertificateRules.NormalizeArabicName(p.NameAr) is { Length: > 0 } ar && CertificateRules.CheckArabicName(ar) is { } nameError)
                throw new InvalidOperationException($"{p.Name}: {nameError}");
            if (CertificateRules.CheckTrainingPeriod(p.TrainingFrom, p.TrainingTo, date) is { } periodError)
                throw new InvalidOperationException($"{p.Name}: {periodError}");
        }

        // The counter update and the inserts share one transaction, so a failed save never skips numbers.
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var counter = Branch.CounterName(branch.Id);
        var first = (await db.Database.SqlQuery<int>(
            $"UPDATE dbo.NumberCounters SET NextValue = NextValue + {people.Count} OUTPUT deleted.NextValue AS [Value] WHERE Name = {counter}")
            .ToListAsync(ct)).SingleOrDefault();
        if (first == 0) throw new InvalidOperationException($"The numbering of {branch.NameEn} is not set up. An admin must open Numbering once.");

        // Course-code numbering: the branch counter above still runs (it keeps the order of all its certificates);
        // the printed number comes from the course code's own series for the year of the certificate date.
        var codedFirst = 0;
        if (coded)
        {
            var name = CodedCounterName(branch.Id, code, date.Year);
            await EnsureCounterRowAsync(name, ct);
            codedFirst = (await db.Database.SqlQuery<int>(
                $"UPDATE dbo.NumberCounters SET NextValue = NextValue + {people.Count} OUTPUT deleted.NextValue AS [Value] WHERE Name = {name}")
                .ToListAsync(ct)).Single();
            if (codedFirst + people.Count - 1 > CertificateRules.MaxCodedSequence)
                throw new InvalidOperationException($"The {code} numbers of {date.Year} are used up (the last is Z9999).");
        }
        string NumberAt(int i) => coded
            ? CertificateRules.FormatCodedNumber(branch.NumberPrefix, code, date.Year, codedFirst + i)
            : Format(branch, first + i);

        var now = time.GetUtcNow().UtcDateTime;
        ImportBatch? batch = null;
        if (fileName is not null)
        {
            batch = new ImportBatch
            {
                BranchId = branch.Id,
                FileName = Path.GetFileName(fileName).Length > 260 ? Path.GetFileName(fileName)[..260] : Path.GetFileName(fileName),
                CertificateTypeId = type.Id,
                Count = people.Count,
                FirstNumber = NumberAt(0),
                LastNumber = NumberAt(people.Count - 1),
                CreatedUtc = now,
                CreatedByUserId = userId,
            };
            db.ImportBatches.Add(batch);
        }

        var certs = people.Select((p, i) => new Certificate
        {
            BranchId = branch.Id,
            Serial = first + i,
            Number = NumberAt(i),
            VerifyCode = CertificateRules.NewVerifyCode(),
            CertificateTypeId = type.Id,
            CourseNameEn = type.NameEn,
            CourseNameAr = type.NameAr,
            CourseDetailsEn = type.DetailsEn,
            CourseDetailsAr = type.DetailsAr,
            PersonName = CertificateRules.NormalizeText(p.Name),
            PersonNameAr = CertificateRules.NormalizeArabicName(p.NameAr) is { Length: > 0 } nameAr ? nameAr : null,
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

    /// <summary>
    /// Lets an admin continue the branch's numbering from an earlier system (e.g. start at 26 after RDSC000025).
    /// Creates the branch's counter if it doesn't exist yet.
    /// </summary>
    public async Task SetNextSerialAsync(int next, CancellationToken ct)
    {
        if (next < 1) throw new InvalidOperationException("The next number must be 1 or more.");
        var branch = await BranchAsync(ct);
        var maxUsed = await db.Certificates.Where(c => c.BranchId == branch.Id).MaxAsync(c => (int?)c.Serial, ct) ?? 0;
        if (next <= maxUsed)
            throw new InvalidOperationException($"{Format(branch, maxUsed)} is already used. The next number must be at least {maxUsed + 1}.");

        await EnsureCounterAsync(branch.Id, ct);
        await db.NumberCounters.Where(c => c.Name == Branch.CounterName(branch.Id))
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.NextValue, next), ct);
    }

    /// <summary>Adds a branch's number counter (starting at 1) when it doesn't exist.</summary>
    public async Task EnsureCounterAsync(int branchId, CancellationToken ct)
    {
        var name = Branch.CounterName(branchId);
        if (await db.NumberCounters.AnyAsync(c => c.Name == name, ct)) return;
        db.NumberCounters.Add(new NumberCounter { Name = name, NextValue = 1 });
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Cancels a certificate of the user's branch. Returns false when there is no such certificate.</summary>
    public async Task<bool> RevokeAsync(int id, int userId, string? reason, CancellationToken ct)
    {
        var cert = await db.Certificates.SingleOrDefaultAsync(c => c.Id == id, ct);
        if (cert is null) return false;
        if (cert.IsRevoked) return true;
        cert.IsRevoked = true;
        cert.RevokedUtc = time.GetUtcNow().UtcDateTime;
        cert.RevokedByUserId = userId;
        cert.RevokeReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        await db.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>The portal's public address (PublicBaseUrl, or the address it was opened with), without a slash at the end.</summary>
    public string PublicBase(HttpRequest request) =>
        string.IsNullOrWhiteSpace(_opt.PublicBaseUrl)
            ? $"{request.Scheme}://{request.Host}{request.PathBase}"
            : _opt.PublicBaseUrl.TrimEnd('/');

    /// <summary>The link printed in the QR code.</summary>
    public string VerifyUrl(string code, HttpRequest request) => $"{PublicBase(request)}/verify/{code}";
}
