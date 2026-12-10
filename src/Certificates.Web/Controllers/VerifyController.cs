using Certificates.Web.Data;
using Certificates.Web.Models;
using Certificates.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace Certificates.Web.Controllers;

/// <summary>
/// Public page the QR code opens. Shows whether the certificate is genuine, with the name of the branch that issued
/// it; the QID is partly hidden.
/// </summary>
[AllowAnonymous, EnableRateLimiting("verify")]
public sealed class VerifyController(CertificatesDbContext db, BranchDirectory branches) : Controller
{
    [HttpGet("verify/{code}")]
    public async Task<IActionResult> Index(string code, CancellationToken ct)
    {
        var clean = (code ?? "").Trim().ToLowerInvariant();
        // No branch filter: every branch's QR codes work, also when the person scanning is signed in to the portal.
        var cert = clean.Length is > 0 and <= 32
            ? await db.Certificates.AsNoTracking().IgnoreQueryFilters().SingleOrDefaultAsync(c => c.VerifyCode == clean, ct)
            : null;

        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        if (cert is null) Response.StatusCode = StatusCodes.Status404NotFound;
        return View(new VerifyViewModel
        {
            Certificate = cert,
            Branch = await branches.GetAsync(cert?.BranchId ?? Branch.MainId, ct),
            MaskedQatarId = cert is null ? null : CertificateRules.MaskQatarId(cert.QatarId),
        });
    }
}
