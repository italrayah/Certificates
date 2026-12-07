namespace Certificates.Web.Data;

/// <summary>A portal login. Admins manage certificate types, users and settings; staff issue and print.</summary>
public sealed class AppUser
{
    public int Id { get; set; }
    public string UserName { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public bool IsAdmin { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedUtc { get; set; }
    public DateTime? LastLoginUtc { get; set; }
}

/// <summary>A kind of certificate, e.g. "Defensive Driving Course (Motorcycle)". Kept by admins.</summary>
public sealed class CertificateType
{
    public int Id { get; set; }
    public string NameEn { get; set; } = "";
    public string NameAr { get; set; } = "";
    public bool IsActive { get; set; } = true;
    public DateTime CreatedUtc { get; set; }
}

/// <summary>
/// One issued certificate. The course names are copied from the type when issued, so renaming a type
/// later never changes a certificate that was already printed.
/// </summary>
public sealed class Certificate
{
    public int Id { get; set; }
    public int Serial { get; set; }
    public string Number { get; set; } = "";
    public string VerifyCode { get; set; } = "";

    public int CertificateTypeId { get; set; }
    public CertificateType? CertificateType { get; set; }
    public string CourseNameEn { get; set; } = "";
    public string CourseNameAr { get; set; } = "";

    public string PersonName { get; set; } = "";
    public string QatarId { get; set; } = "";
    public string Nationality { get; set; } = "";
    public DateOnly IssueDate { get; set; }

    /// <summary>Training period printed on the certificate. Required for new certificates; empty on older ones.</summary>
    public DateOnly? TrainingFrom { get; set; }
    public DateOnly? TrainingTo { get; set; }

    public DateTime CreatedUtc { get; set; }
    public int CreatedByUserId { get; set; }
    public AppUser? CreatedBy { get; set; }

    /// <summary>Set when the certificate came from an Excel import, so the whole batch can be printed together.</summary>
    public int? ImportBatchId { get; set; }
    public ImportBatch? ImportBatch { get; set; }

    public bool IsRevoked { get; set; }
    public DateTime? RevokedUtc { get; set; }
    public int? RevokedByUserId { get; set; }
    public string? RevokeReason { get; set; }
}

/// <summary>One Excel upload that issued several certificates at once.</summary>
public sealed class ImportBatch
{
    public int Id { get; set; }
    public string FileName { get; set; } = "";
    public int CertificateTypeId { get; set; }
    public CertificateType? CertificateType { get; set; }
    public int Count { get; set; }
    public string FirstNumber { get; set; } = "";
    public string LastNumber { get; set; } = "";
    public DateTime CreatedUtc { get; set; }
    public int CreatedByUserId { get; set; }
    public AppUser? CreatedBy { get; set; }
}

public enum MailStatus
{
    /// <summary>Waiting for the background sender (also used while waiting to retry).</summary>
    Queued = 0,
    Sending = 1,
    Sent = 2,
    /// <summary>Gave up after several tries; staff can press Retry.</summary>
    Failed = 3,
    /// <summary>Test mode on a laptop: saved as a file, not sent.</summary>
    Saved = 4,
}

/// <summary>
/// One email to one address, covering one or more certificates (a whole batch can go to one company address).
/// The email holds a link with <see cref="Token"/>; the recipient opens it to view and download the certificates.
/// </summary>
public sealed class MailOut
{
    public int Id { get; set; }
    public string Token { get; set; } = "";
    public string ToAddress { get; set; } = "";
    public int CertificateCount { get; set; }

    /// <summary>Portal address the link in the email starts with (PublicBaseUrl, or the address staff used).</summary>
    public string LinkBaseUrl { get; set; } = "";

    public int? ImportBatchId { get; set; }
    public DateTime CreatedUtc { get; set; }
    public int CreatedByUserId { get; set; }
    public AppUser? CreatedBy { get; set; }

    public MailStatus Status { get; set; }
    public int Attempts { get; set; }
    public DateTime? NextAttemptUtc { get; set; }
    public DateTime? SentUtc { get; set; }
    public string? LastError { get; set; }

    /// <summary>Times the recipient opened the link (and when last), so staff can see it arrived.</summary>
    public int OpenCount { get; set; }
    public DateTime? LastOpenedUtc { get; set; }

    public List<MailOutItem> Items { get; set; } = [];
}

public sealed class MailOutItem
{
    public int MailOutId { get; set; }
    public int CertificateId { get; set; }
    public Certificate? Certificate { get; set; }
}

/// <summary>Next serial number to hand out. One row per counter (only "Certificate" today).</summary>
public sealed class NumberCounter
{
    public string Name { get; set; } = "";
    public int NextValue { get; set; }
}
