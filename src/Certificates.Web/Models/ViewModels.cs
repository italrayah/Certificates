using System.ComponentModel.DataAnnotations;
using Certificates.Web.Data;

namespace Certificates.Web.Models;

public sealed class LoginViewModel
{
    [Required, MaxLength(100)] public string UserName { get; set; } = "";
    [Required, MaxLength(200), DataType(DataType.Password)] public string Password { get; set; } = "";
    public string? ReturnUrl { get; set; }
    public string? Error { get; set; }
}

public sealed class ChangePasswordViewModel
{
    [Required, DataType(DataType.Password), Display(Name = "Current password")] public string CurrentPassword { get; set; } = "";
    [Required, DataType(DataType.Password), Display(Name = "New password")] public string NewPassword { get; set; } = "";
    [Required, DataType(DataType.Password), Display(Name = "Repeat new password"), Compare(nameof(NewPassword), ErrorMessage = "The new passwords do not match.")]
    public string ConfirmPassword { get; set; } = "";
}

public sealed class IssueViewModel
{
    [Required(ErrorMessage = "Choose the certificate."), Display(Name = "Certificate")]
    public int? CertificateTypeId { get; set; }

    [Required(ErrorMessage = "Enter the name."), MaxLength(150), Display(Name = "Name (English)")]
    public string PersonName { get; set; } = "";

    [MaxLength(150), Display(Name = "Name (Arabic, optional)")]
    public string? PersonNameAr { get; set; } = ""; // nullable: otherwise MVC makes it required

    [Required(ErrorMessage = "Enter the QID."), MaxLength(20), Display(Name = "QID")]
    public string QatarId { get; set; } = "";

    [Required(ErrorMessage = "Enter the nationality."), MaxLength(100), Display(Name = "Nationality")]
    public string Nationality { get; set; } = "";

    /// <summary>Printed on the certificate. Filled with today + 2 days; staff may change it.</summary>
    [Required(ErrorMessage = "Enter the certificate date."), DataType(DataType.Date), Display(Name = "Certificate date")]
    public DateOnly? IssueDate { get; set; }

    [Required(ErrorMessage = "Enter the training start date."), DataType(DataType.Date), Display(Name = "Training from")]
    public DateOnly? TrainingFrom { get; set; }

    [Required(ErrorMessage = "Enter the training end date."), DataType(DataType.Date), Display(Name = "Training to")]
    public DateOnly? TrainingTo { get; set; }

    /// <summary>Ticked after the warning that this QID already has the same certificate.</summary>
    public bool ConfirmDuplicate { get; set; }

    public List<CertificateType> Types { get; set; } = [];
    public List<Certificate> Existing { get; set; } = [];
    public string NextNumber { get; set; } = "";

    /// <summary>Course-code numbering: the next number of each type (the page shows the chosen one's).</summary>
    public Dictionary<int, string> NextNumbers { get; set; } = [];

    /// <summary>What the number box shows while no certificate is chosen.</summary>
    public string NumberWithoutType { get; set; } = "";
    public DateOnly DefaultIssueDate { get; set; }
    public List<string> NationalitySuggestions { get; set; } = [];
}

public sealed class CertificateListViewModel
{
    public Certificates.Web.Services.HistoryFilter Filter { get; set; } = new();
    public int Page { get; set; } = 1;
    public int TotalCount { get; set; }
    public int PageSize { get; set; }
    public List<Certificates.Web.Services.HistoryRow> Items { get; set; } = [];
    public List<CertificateType> Types { get; set; } = [];
    public List<AppUser> Users { get; set; } = [];
    public int PageCount => Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize));

    public int StatTotal { get; set; }
    public int StatToday { get; set; }
    public int StatMonth { get; set; }
    public int StatCancelled { get; set; }

    /// <summary>Valid (not cancelled) certificates matching the filters, for "Select all N matching".</summary>
    public int MatchingValid { get; set; }
}

/// <summary>One certificate to draw, with the branch that issued it (its design decides how the sheet looks).</summary>
public sealed record SheetViewModel(Certificate Certificate, Branch Branch, string QrSvg, string VerifyUrl)
{
    public Certificates.Web.Services.CertificateDesigns.Design Design => Certificates.Web.Services.CertificateDesigns.Get(Branch.Design);
}

/// <summary>One certificate (Print) or a whole Excel batch (PrintBatch), one A4 page each.</summary>
public sealed class PrintViewModel
{
    public required List<SheetViewModel> Sheets { get; init; }
    public ImportBatch? Batch { get; init; }
    public bool IsAdmin { get; init; }
    public Certificate? Single => Batch is null && !IsPublic ? Sheets[0].Certificate : null;

    /// <summary>Opened from an email link (no login): no staff buttons.</summary>
    public bool IsPublic { get; init; }
    public string? Heading { get; init; }
    public string? PdfFileName { get; init; }
    public string? BackUrl { get; init; }

    /// <summary>Email is set up, so the "Send by email" boxes are shown to staff.</summary>
    public bool MailEnabled { get; init; }
}

public sealed class RecipientListViewModel
{
    public required string Token { get; init; }
    public required List<Certificate> Certificates { get; init; }
    public required Branch Branch { get; init; }
    public int PartSize { get; init; }
    public int PartCount => Math.Max(1, (int)Math.Ceiling(Certificates.Count / (double)PartSize));
}

public sealed class MailLogViewModel
{
    public List<MailOut> Items { get; set; } = [];
    public string? Status { get; set; }
    public int? BatchId { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
    public int TotalCount { get; set; }
    public int PageCount => Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize));
    public int Waiting { get; set; }
    public int Sent { get; set; }
    public int Failed { get; set; }
    public bool Enabled { get; set; }
    public bool TestMode { get; set; }
}

public sealed class EmailPreviewViewModel
{
    public required ImportBatch Batch { get; init; }
    public required List<Certificates.Web.Services.Mail.EmailSheetRow> Rows { get; init; }
    public required List<Certificates.Web.Services.Mail.MailRequest> Requests { get; init; }
    public string RowsJson { get; init; } = "[]";
    public string? Error { get; set; }
    public int ValidCount => Rows.Count(r => r.IsValid);
    public int SkippedCount => Rows.Count(r => !r.IsValid);
}

public sealed class ImportIndexViewModel
{
    public int? CertificateTypeId { get; set; }
    public string? Error { get; set; }
    public List<CertificateType> Types { get; set; } = [];
    public List<ImportBatch> Batches { get; set; } = [];
}

public sealed class ImportPreviewViewModel
{
    public required CertificateType Type { get; init; }
    public required string FileName { get; init; }
    public required List<Certificates.Web.Services.ImportRow> Rows { get; init; }
    public required List<Certificates.Web.Services.ImportRow> ToIssue { get; init; }
    public bool IncludeAlreadyIssued { get; init; }
    public string FirstNumber { get; init; } = "";
    public string LastNumber { get; init; } = "";
    public DateOnly DefaultIssueDate { get; init; }
    public DateOnly IssueDate { get; init; }

    /// <summary>Training period for every row that has none of its own in the sheet.</summary>
    public DateOnly? TrainingFrom { get; init; }
    public DateOnly? TrainingTo { get; init; }

    /// <summary>Some rows have their own training dates in the sheet (shown in an extra column).</summary>
    public bool AnyOwnPeriod => Rows.Any(r => r.HasOwnPeriod);

    /// <summary>The batch training period is needed: at least one row to issue has no dates of its own.</summary>
    public bool NeedsBatchPeriod => ToIssue.Any(r => r.TrainingFrom is null || r.TrainingTo is null);

    public string RowsJson { get; init; } = "[]";
    public string? Error { get; set; }
    public int ErrorCount => Rows.Count(r => !r.IsValid);

    /// <summary>Rows that will be issued without an Arabic name.</summary>
    public int NoArabicCount => ToIssue.Count(r => r.NameAr.Length == 0);
    public int AlreadyIssuedCount => Rows.Count(r => r.AlreadyIssued);
}

public sealed class VerifyViewModel
{
    public Certificate? Certificate { get; init; }

    /// <summary>The branch that issued the certificate (the main branch when it isn't found).</summary>
    public required Branch Branch { get; init; }
    public string? MaskedQatarId { get; init; }
}

public sealed class CertificateTypeEditModel
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Enter the English name."), MaxLength(200), Display(Name = "Name (English)")]
    public string NameEn { get; set; } = "";

    [Required(ErrorMessage = "Enter the Arabic name."), MaxLength(200), Display(Name = "Name (Arabic)")]
    public string NameAr { get; set; } = "";

    [MaxLength(300, ErrorMessage = "Keep the details under 300 characters."), Display(Name = "Course details (English, optional)")]
    public string? DetailsEn { get; set; }

    [MaxLength(300, ErrorMessage = "Keep the details under 300 characters."), Display(Name = "Course details (Arabic, optional)")]
    public string? DetailsAr { get; set; }

    /// <summary>Course code in the number (DRTP in DDA/DRTP/2026/A0001), for branches that number by course code.</summary>
    [MaxLength(20), Display(Name = "Course code (in the certificate number)")]
    public string? NumberCode { get; set; }

    /// <summary>Filled by the controller: the branch numbers by course code, so the code is asked for (and required).</summary>
    public bool UsesCourseCodes { get; set; }
    public string Prefix { get; set; } = "";

    [Display(Name = "Active (can be issued)")]
    public bool IsActive { get; set; } = true;
}

public sealed class UserCreateModel
{
    [Required, MaxLength(100), Display(Name = "User name")] public string UserName { get; set; } = "";
    [Required, MaxLength(150), Display(Name = "Full name")] public string DisplayName { get; set; } = "";
    [Required, DataType(DataType.Password)] public string Password { get; set; } = "";
    [Display(Name = "Admin (manages certificate types, users and numbering of the branch)")] public bool IsAdmin { get; set; }

    /// <summary>The branch the user works in; empty = all branches (admins only).</summary>
    [Display(Name = "Branch")] public int? BranchId { get; set; }

    /// <summary>Filled by the controller: branches the signed-in admin may choose from (only for admins of all branches).</summary>
    public List<Branch> Branches { get; set; } = [];
    public bool CanChooseBranch { get; set; }
}

public sealed class UserEditModel
{
    public int Id { get; set; }

    /// <summary>The login name. History links to the user's id, so renaming keeps everything they issued.</summary>
    [Required, MaxLength(100), Display(Name = "User name")] public string UserName { get; set; } = "";

    /// <summary>The name as saved, for the page heading while the form shows an edited one.</summary>
    public string CurrentUserName { get; set; } = "";
    [Required, MaxLength(150), Display(Name = "Full name")] public string DisplayName { get; set; } = "";
    [Display(Name = "Admin")] public bool IsAdmin { get; set; }
    [Display(Name = "Active (can log in)")] public bool IsActive { get; set; }
    [DataType(DataType.Password), Display(Name = "New password (leave empty to keep)")] public string? NewPassword { get; set; }

    [Display(Name = "Branch")] public int? BranchId { get; set; }
    public List<Branch> Branches { get; set; } = [];
    public bool CanChooseBranch { get; set; }
}

public sealed class UserListViewModel
{
    public List<AppUser> Users { get; set; } = [];
    public Dictionary<int, string> BranchNames { get; set; } = [];

    /// <summary>The signed-in admin manages every branch (sees all users and their branch).</summary>
    public bool AllBranches { get; set; }
    public string BranchName { get; set; } = "";
}

/// <summary>Add or edit a branch (admins of all branches).</summary>
public sealed class BranchEditModel
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Enter the English name."), MaxLength(150), Display(Name = "Name (English)")]
    public string NameEn { get; set; } = "";

    [Required(ErrorMessage = "Enter the Arabic name."), MaxLength(150), Display(Name = "Name (Arabic)")]
    public string NameAr { get; set; } = "";

    [Required(ErrorMessage = "Enter the number prefix."), MaxLength(10), Display(Name = "Certificate number prefix")]
    public string NumberPrefix { get; set; } = "";

    /// <summary><see cref="Certificates.Web.Services.NumberStyles"/>: Plain (RDSC000025) or Coded (DDA/DRTP/2026/A0001).</summary>
    [Required(ErrorMessage = "Choose how the numbers look."), Display(Name = "Number format")]
    public string NumberStyle { get; set; } = Certificates.Web.Services.NumberStyles.Plain;

    [Required(ErrorMessage = "Choose the design."), Display(Name = "Certificate design")]
    public string Design { get; set; } = "";

    /// <summary>Certificates already issued: the prefix can no longer change.</summary>
    public int IssuedCount { get; set; }
}

public sealed class BranchListItem
{
    public required Branch Branch { get; init; }
    public int Certificates { get; init; }
    public int Types { get; init; }
    public int Users { get; init; }
    public string NextNumber { get; init; } = "";
}

public sealed class SettingsViewModel
{
    [Range(1, int.MaxValue), Display(Name = "Next certificate number")]
    public int NextSerial { get; set; }

    public string BranchName { get; set; } = "";
    public string Prefix { get; set; } = "";
    public string NextNumberPreview { get; set; } = "";
    public string? LastIssuedNumber { get; set; }
    public int IssueDateOffsetDays { get; set; }
    public string TimeZone { get; set; } = "";
    public string PublicBaseUrl { get; set; } = "";

    /// <summary>The branch numbers by course code (DDA/DRTP/2026/A0001): one series per course and year.</summary>
    public bool UsesCourseCodes { get; set; }
    public List<CourseSeriesRow> Series { get; set; } = [];

    /// <summary>Active types without a course code: they can't be issued until one is added.</summary>
    public List<string> TypesWithoutCode { get; set; } = [];

    /// <summary>The "continue a course's series" form.</summary>
    public string? SeriesCode { get; set; }
    public int SeriesYear { get; set; }
    public string? SeriesNext { get; set; }
}

public sealed class CourseSeriesRow
{
    public string Code { get; init; } = "";
    public string Course { get; init; } = "";
    public bool IsActive { get; init; }
    public string NextNumber { get; init; } = "";
}
