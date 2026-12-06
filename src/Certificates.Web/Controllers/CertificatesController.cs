using Certificates.Web.Data;
using Certificates.Web.Models;
using Certificates.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Certificates.Web.Controllers;

public sealed class CertificatesController(CertificatesDbContext db, CertificateService certificates) : Controller
{
    private const int PageSize = 50;

    [HttpGet]
    public async Task<IActionResult> Index(string? q, int? typeId, int? batchId, int page = 1, CancellationToken ct = default)
    {
        var query = db.Certificates.AsNoTracking().Include(c => c.CreatedBy).AsQueryable();
        if (batchId is not null) query = query.Where(c => c.ImportBatchId == batchId);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            var digits = CertificateRules.NormalizeQatarId(term);
            query = query.Where(c => c.Number.Contains(term) || c.PersonName.Contains(term)
                                     || (digits.Length >= 4 && c.QatarId.Contains(digits)));
        }
        if (typeId is not null) query = query.Where(c => c.CertificateTypeId == typeId);

        var total = await query.CountAsync(ct);
        page = Math.Clamp(page, 1, Math.Max(1, (int)Math.Ceiling(total / (double)PageSize)));
        var items = await query.OrderByDescending(c => c.Serial).Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(ct);

        // Summary tiles: counted on school (Qatar) days, by when the certificate was issued.
        var zone = certificates.Zone;
        var localNow = TimeZoneInfo.ConvertTime(DateTime.UtcNow, zone);
        var todayUtc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(localNow.Date, DateTimeKind.Unspecified), zone);
        var monthUtc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(new DateTime(localNow.Year, localNow.Month, 1), DateTimeKind.Unspecified), zone);
        var all = db.Certificates.AsNoTracking();

        return View(new CertificateListViewModel
        {
            Q = q, TypeId = typeId, BatchId = batchId, Page = page, PageSize = PageSize, TotalCount = total, Items = items,
            Types = await db.CertificateTypes.AsNoTracking().OrderBy(t => t.NameEn).ToListAsync(ct),
            StatTotal = await all.CountAsync(c => !c.IsRevoked, ct),
            StatToday = await all.CountAsync(c => !c.IsRevoked && c.CreatedUtc >= todayUtc, ct),
            StatMonth = await all.CountAsync(c => !c.IsRevoked && c.CreatedUtc >= monthUtc, ct),
            StatCancelled = await all.CountAsync(c => c.IsRevoked, ct),
        });
    }

    [HttpGet]
    public async Task<IActionResult> Create(int? typeId, CancellationToken ct)
    {
        var model = new IssueViewModel { CertificateTypeId = typeId };
        await FillAsync(model, ct);
        if (model.CertificateTypeId is null && model.Types.Count == 1) model.CertificateTypeId = model.Types[0].Id;
        model.IssueDate = model.DefaultIssueDate;
        return View(model);
    }

    [HttpPost]
    public async Task<IActionResult> Create(IssueViewModel model, CancellationToken ct)
    {
        var qid = CertificateRules.NormalizeQatarId(model.QatarId);
        if (!string.IsNullOrWhiteSpace(model.QatarId) && !CertificateRules.IsValidQatarId(qid))
            ModelState.AddModelError(nameof(model.QatarId), "QID must be 11 digits.");
        if (model.IssueDate is { } date && certificates.CheckIssueDate(date) is { } dateError)
            ModelState.AddModelError(nameof(model.IssueDate), dateError);

        if (ModelState.IsValid && !model.ConfirmDuplicate)
        {
            model.Existing = await certificates.FindExistingAsync(model.CertificateTypeId!.Value, qid, ct);
            if (model.Existing.Count > 0)
                ModelState.AddModelError("", "This QID already has this certificate. Tick the box below to issue another one.");
        }

        if (!ModelState.IsValid)
        {
            await FillAsync(model, ct);
            return View(model);
        }

        try
        {
            var cert = await certificates.IssueAsync(
                new IssueRequest(model.CertificateTypeId!.Value, model.PersonName, model.QatarId, model.Nationality, model.IssueDate),
                User.GetUserId(), ct);
            TempData["Success"] = $"Certificate {cert.Number} issued.";
            return RedirectToAction(nameof(Print), new { id = cert.Id });
        }
        catch (InvalidOperationException ex)
        {
            ModelState.AddModelError("", ex.Message);
            await FillAsync(model, ct);
            return View(model);
        }
    }

    /// <summary>The certificate itself, sized for A4 landscape. Print or "Save as PDF" from the browser.</summary>
    [HttpGet]
    public async Task<IActionResult> Print(int id, CancellationToken ct)
    {
        var cert = await db.Certificates.AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, ct);
        if (cert is null) return NotFound();
        return View(nameof(Print), new PrintViewModel { Sheets = [Sheet(cert)], IsAdmin = User.IsInRole("Admin") });
    }

    /// <summary>All certificates of one Excel import, one page each, to print in one go.</summary>
    [HttpGet]
    public async Task<IActionResult> PrintBatch(int id, bool includeCancelled = false, CancellationToken ct = default)
    {
        var batch = await db.ImportBatches.AsNoTracking().SingleOrDefaultAsync(b => b.Id == id, ct);
        if (batch is null) return NotFound();
        var certs = await db.Certificates.AsNoTracking()
            .Where(c => c.ImportBatchId == id && (includeCancelled || !c.IsRevoked))
            .OrderBy(c => c.Serial).ToListAsync(ct);
        if (certs.Count == 0) return RedirectToAction(nameof(Index), new { batchId = id });
        return View(nameof(Print), new PrintViewModel { Sheets = certs.Select(Sheet).ToList(), Batch = batch, IsAdmin = User.IsInRole("Admin") });
    }

    private SheetViewModel Sheet(Certificate c)
    {
        var url = certificates.VerifyUrl(c.VerifyCode, Request);
        return new SheetViewModel(c, QrCodes.Svg(url), url);
    }

    [HttpPost, Authorize(Policy = "Admin")]
    public async Task<IActionResult> Revoke(int id, string? reason, CancellationToken ct)
    {
        await certificates.RevokeAsync(id, User.GetUserId(), reason, ct);
        TempData["Success"] = "Certificate cancelled. Scanning its QR code now shows it as cancelled.";
        return RedirectToAction(nameof(Print), new { id });
    }

    private async Task FillAsync(IssueViewModel model, CancellationToken ct)
    {
        model.Types = await db.CertificateTypes.AsNoTracking().Where(t => t.IsActive).OrderBy(t => t.NameEn).ToListAsync(ct);
        model.NextNumber = certificates.Format(await certificates.GetNextSerialAsync(ct));
        model.DefaultIssueDate = certificates.IssueDateForNow();
        model.NationalitySuggestions = await db.Certificates.AsNoTracking()
            .Select(c => c.Nationality).Distinct().OrderBy(n => n).Take(300).ToListAsync(ct);
    }
}
