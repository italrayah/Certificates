using Certificates.Web.Data;
using Certificates.Web.Models;
using Certificates.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace Certificates.Web.Controllers;

/// <summary>
/// The link in a certificate email (/c/{token}): no login. One certificate opens straight away with Download PDF;
/// several show a list, opened in parts of <see cref="PartSize"/> so the PDF stays manageable.
/// Cancelled certificates are left out.
/// </summary>
[AllowAnonymous, EnableRateLimiting("verify")]
public sealed class PublicController(CertificatesDbContext db, CertificateService certificates, BranchDirectory branches) : Controller
{
    public const int PartSize = 100;

    [HttpGet("c/{token}")]
    public async Task<IActionResult> Open(string token, CancellationToken ct)
    {
        var mail = await FindAsync(token, ct);
        if (mail is null) return Missing();

        // Count only the recipient's opens: staff checking with "Open link" (signed in) don't count.
        if (User.Identity?.IsAuthenticated != true)
        {
            await db.MailOuts.Where(m => m.Id == mail.Id).ExecuteUpdateAsync(s => s
                .SetProperty(m => m.OpenCount, m => m.OpenCount + 1)
                .SetProperty(m => m.LastOpenedUtc, DateTime.UtcNow), ct);
        }

        var certs = await CertificatesOf(mail.Id).ToListAsync(ct);
        if (certs.Count == 0) return Missing();
        if (certs.Count == 1) return await PrintViewAsync(certs, token, null, null, ct);

        return View("List", new RecipientListViewModel { Token = token, Certificates = certs, PartSize = PartSize, Branch = await branches.GetAsync(mail.BranchId, ct) });
    }

    /// <summary>Part n (1-based) of a multi-certificate email, or one certificate of it (?id=).</summary>
    [HttpGet("c/{token}/print")]
    public async Task<IActionResult> Print(string token, int part = 1, int? id = null, CancellationToken ct = default)
    {
        var mail = await FindAsync(token, ct);
        if (mail is null) return Missing();

        var query = CertificatesOf(mail.Id);
        List<Certificate> certs;
        string? partLabel = null;
        if (id is not null) certs = await query.Where(c => c.Id == id).ToListAsync(ct);
        else
        {
            var total = await query.CountAsync(ct);
            var parts = Math.Max(1, (int)Math.Ceiling(total / (double)PartSize));
            part = Math.Clamp(part, 1, parts);
            certs = await query.Skip((part - 1) * PartSize).Take(PartSize).ToListAsync(ct);
            if (parts > 1) partLabel = $"part {part} of {parts}";
        }
        if (certs.Count == 0) return Missing();
        return await PrintViewAsync(certs, token, Url.Action(nameof(Open), new { token }), partLabel, ct);
    }

    private async Task<IActionResult> PrintViewAsync(List<Certificate> certs, string token, string? backUrl, string? partLabel, CancellationToken ct)
    {
        var sheets = new List<SheetViewModel>();
        foreach (var c in certs)
        {
            var url = certificates.VerifyUrl(c.VerifyCode, Request);
            sheets.Add(new SheetViewModel(c, await branches.GetAsync(c.BranchId, ct), QrCodes.Svg(url), url));
        }
        var first = certs[0];
        var name = certs.Count == 1 ? $"{first.Number} - {first.PersonName}.pdf" : $"Certificates {first.Number}-{certs[^1].Number}.pdf";

        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        return View("~/Views/Certificates/Print.cshtml", new PrintViewModel
        {
            Sheets = sheets,
            IsPublic = true,
            Heading = certs.Count == 1 ? $"{first.Number} · {first.PersonName}" : $"{certs.Count} certificates{(partLabel is null ? "" : $" ({partLabel})")}",
            PdfFileName = string.Concat(name.Split(Path.GetInvalidFileNameChars())),
            BackUrl = backUrl,
        });
    }

    private Task<MailOut?> FindAsync(string token, CancellationToken ct)
    {
        var clean = (token ?? "").Trim().ToLowerInvariant();
        // No branch filter: the secret link works for anyone, also for signed-in staff of another branch.
        return clean.Length is > 0 and <= 40
            ? db.MailOuts.AsNoTracking().IgnoreQueryFilters().SingleOrDefaultAsync(m => m.Token == clean, ct)
            : Task.FromResult<MailOut?>(null);
    }

    private IQueryable<Certificate> CertificatesOf(int mailId) =>
        db.MailOutItems.AsNoTracking().IgnoreQueryFilters().Where(i => i.MailOutId == mailId && !i.Certificate!.IsRevoked)
            .Select(i => i.Certificate!).OrderBy(c => c.Serial);

    private IActionResult Missing()
    {
        Response.StatusCode = StatusCodes.Status404NotFound;
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        return View("Missing");
    }
}
