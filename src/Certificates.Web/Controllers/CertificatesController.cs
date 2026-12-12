using Certificates.Web.Data;
using Certificates.Web.Models;
using Certificates.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Certificates.Web.Controllers;

/// <summary>
/// Issuing, history and printing. Everything here is limited to the signed-in user's branch by the database filter,
/// so a certificate of another branch is "not found".
/// </summary>
public sealed class CertificatesController(CertificatesDbContext db, CertificateService certificates, BranchDirectory branches,
    Microsoft.Extensions.Options.IOptions<Certificates.Web.Services.Mail.MailOptions> mail) : Controller
{
    private const int PageSize = 50;

    private const int MaxExportRows = 100_000;

    /// <summary>Full history of issued certificates, with filters. Same filters drive the Excel / CSV export.</summary>
    [HttpGet]
    public async Task<IActionResult> Index([FromQuery] HistoryFilter filter, int page = 1, CancellationToken ct = default)
    {
        var zone = certificates.Zone;
        var query = CertificateHistory.Apply(db.Certificates.AsNoTracking(), filter, zone);

        var total = await query.CountAsync(ct);
        page = Math.Clamp(page, 1, Math.Max(1, (int)Math.Ceiling(total / (double)PageSize)));
        var items = await query.OrderByDescending(c => c.Serial).Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(ct);

        // Summary tiles: counted on school (Qatar) days, by when the certificate was issued.
        var localNow = CertificateHistory.ToLocal(DateTime.UtcNow, zone);
        var todayUtc = CertificateHistory.DayStartUtc(DateOnly.FromDateTime(localNow), zone);
        var monthUtc = CertificateHistory.DayStartUtc(new DateOnly(localNow.Year, localNow.Month, 1), zone);
        var all = db.Certificates.AsNoTracking();

        return View(new CertificateListViewModel
        {
            Filter = filter, Page = page, PageSize = PageSize, TotalCount = total,
            Items = await ToRowsAsync(items, ct),
            Types = await db.CertificateTypes.AsNoTracking().OrderBy(t => t.NameEn).ToListAsync(ct),
            // Only people who issued certificates in this branch (admins of all branches may have issued in several).
            Users = await db.Users.AsNoTracking().Where(u => db.Certificates.Any(c => c.CreatedByUserId == u.Id))
                .OrderBy(u => u.DisplayName).ToListAsync(ct),
            StatTotal = await all.CountAsync(c => !c.IsRevoked, ct),
            StatToday = await all.CountAsync(c => !c.IsRevoked && c.CreatedUtc >= todayUtc, ct),
            StatMonth = await all.CountAsync(c => !c.IsRevoked && c.CreatedUtc >= monthUtc, ct),
            StatCancelled = await all.CountAsync(c => c.IsRevoked, ct),
            MatchingValid = await query.CountAsync(c => !c.IsRevoked, ct),
        });
    }

    /// <summary>Downloads every certificate matching the filters (not just the page on screen).</summary>
    [HttpGet]
    public async Task<IActionResult> Export([FromQuery] HistoryFilter filter, string format = "xlsx", CancellationToken ct = default)
    {
        var items = await CertificateHistory.Apply(db.Certificates.AsNoTracking(), filter, certificates.Zone)
            .OrderBy(c => c.Serial).Take(MaxExportRows).ToListAsync(ct);
        var rows = await ToRowsAsync(items, ct);
        string Verify(string code) => certificates.VerifyUrl(code, Request);

        var branch = await certificates.BranchAsync(ct);
        var stamp = CertificateHistory.ToLocal(DateTime.UtcNow, certificates.Zone).ToString("yyyy-MM-dd_HHmm");
        if (format == "csv")
            return File(CertificateHistory.ToCsv(rows, Verify), "text/csv; charset=utf-8", $"Certificates_{branch.NumberPrefix}_{stamp}.csv");

        var summary = $"{branch.NameEn}: {await DescribeAsync(filter, ct)}";
        return File(CertificateHistory.ToXlsx(rows, Verify, summary),
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"Certificates_{branch.NumberPrefix}_{stamp}.xlsx");
    }

    private async Task<List<HistoryRow>> ToRowsAsync(List<Certificate> items, CancellationToken ct)
    {
        var zone = certificates.Zone;
        var userIds = items.Select(c => c.CreatedByUserId).Concat(items.Where(c => c.RevokedByUserId != null).Select(c => c.RevokedByUserId!.Value)).Distinct().ToList();
        var users = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName, ct);
        var batchIds = items.Where(c => c.ImportBatchId != null).Select(c => c.ImportBatchId!.Value).Distinct().ToList();
        var batches = await db.ImportBatches.AsNoTracking().Where(b => batchIds.Contains(b.Id)).ToDictionaryAsync(b => b.Id, b => b.FileName, ct);

        return items.Select(c => new HistoryRow(
            c,
            users.GetValueOrDefault(c.CreatedByUserId, "?"),
            CertificateHistory.ToLocal(c.CreatedUtc, zone),
            c.ImportBatchId is { } b ? $"Excel import #{b} ({batches.GetValueOrDefault(b, "")})" : "New certificate",
            c.RevokedByUserId is { } r ? users.GetValueOrDefault(r, "?") : null,
            c.RevokedUtc is { } ru ? CertificateHistory.ToLocal(ru, zone) : null)).ToList();
    }

    /// <summary>Plain-English list of the filters, written into the export.</summary>
    private async Task<string> DescribeAsync(HistoryFilter f, CancellationToken ct)
    {
        if (!f.IsFiltered) return "All certificates";
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(f.Q)) parts.Add($"search \"{f.Q.Trim()}\"");
        if (f.TypeId is not null) parts.Add("certificate: " + await db.CertificateTypes.Where(t => t.Id == f.TypeId).Select(t => t.NameEn).FirstOrDefaultAsync(ct));
        if (f.UserId is not null) parts.Add("issued by: " + await db.Users.Where(u => u.Id == f.UserId).Select(u => u.DisplayName).FirstOrDefaultAsync(ct));
        if (f.BatchId is not null) parts.Add($"Excel import #{f.BatchId}");
        if (f.Status is "valid" or "cancelled") parts.Add(f.Status);
        if (f.Source is "single" or "excel") parts.Add(f.Source == "excel" ? "from Excel imports" : "from New certificate");
        var field = f.ByCertificateDate ? "certificate date" : "issued";
        if (f.From is not null) parts.Add($"{field} from {CertificateRules.FormatDate(f.From.Value)}");
        if (f.To is not null) parts.Add($"{field} to {CertificateRules.FormatDate(f.To.Value)}");
        return string.Join("; ", parts);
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
        model.PersonNameAr = CertificateRules.NormalizeArabicName(model.PersonNameAr);
        if (model.PersonNameAr.Length > 0 && CertificateRules.CheckArabicName(model.PersonNameAr) is { } nameError)
            ModelState.AddModelError(nameof(model.PersonNameAr), nameError);
        if (model.IssueDate is { } date && certificates.CheckIssueDate(date) is { } dateError)
            ModelState.AddModelError(nameof(model.IssueDate), dateError);
        else if (model is { IssueDate: { } issueDate, TrainingFrom: not null, TrainingTo: not null }
                 && CertificateRules.CheckTrainingPeriod(model.TrainingFrom, model.TrainingTo, issueDate) is { } periodError)
            ModelState.AddModelError(nameof(model.TrainingTo), periodError);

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
                new IssueRequest(model.CertificateTypeId!.Value, model.PersonName, model.PersonNameAr, model.QatarId, model.Nationality,
                    model.TrainingFrom!.Value, model.TrainingTo!.Value, model.IssueDate),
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
        return View(nameof(Print), new PrintViewModel { Sheets = await SheetsAsync([cert], ct), IsAdmin = User.IsInRole("Admin"), MailEnabled = mail.Value.Enabled });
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
        return View(nameof(Print), new PrintViewModel { Sheets = await SheetsAsync(certs, ct), Batch = batch, IsAdmin = User.IsInRole("Admin"), MailEnabled = mail.Value.Enabled });
    }

    /// <summary>
    /// For "Select all N matching" on the History page: every valid (not cancelled) certificate matching the filters,
    /// as [id, number] pairs, up to the most one email can hold.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> SelectIds([FromQuery] HistoryFilter filter, CancellationToken ct)
    {
        var max = Certificates.Web.Services.Mail.MailQueue.MaxCertificatesPerEmail;
        var rows = await CertificateHistory.Apply(db.Certificates.AsNoTracking(), filter, certificates.Zone)
            .Where(c => !c.IsRevoked).OrderBy(c => c.Serial)
            .Select(c => new { c.Id, c.Number }).Take(max + 1).ToListAsync(ct);
        return Json(new
        {
            tooMany = rows.Count > max,
            max,
            items = rows.Take(max).Select(r => new object[] { r.Id, r.Number }),
        });
    }

    /// <summary>The certificates ticked on the History page (up to 200), together on one page with Print and Download PDF.</summary>
    [HttpGet]
    public async Task<IActionResult> PrintSelected(string? ids, CancellationToken ct)
    {
        var selected = (ids ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => int.TryParse(s, out var n) ? n : 0).Where(n => n > 0).Distinct().Take(200).ToList();
        var certs = await db.Certificates.AsNoTracking().Where(c => selected.Contains(c.Id)).OrderBy(c => c.Serial).ToListAsync(ct);
        if (certs.Count == 0) return RedirectToAction(nameof(Index));

        var name = certs.Count == 1 ? $"{certs[0].Number} - {certs[0].PersonName}.pdf" : $"Certificates {certs[0].Number}-{certs[^1].Number} ({certs.Count}).pdf";
        // Same page layout the email link uses: just the certificates, Print and Download PDF.
        return View(nameof(Print), new PrintViewModel
        {
            Sheets = await SheetsAsync(certs, ct),
            IsPublic = true,
            Heading = $"{certs.Count} selected certificate{(certs.Count == 1 ? "" : "s")}",
            PdfFileName = CertificateRules.SafeFileName(name),
            BackUrl = Url.Action(nameof(Index)),
        });
    }

    private async Task<List<SheetViewModel>> SheetsAsync(IEnumerable<Certificate> certs, CancellationToken ct)
    {
        var sheets = new List<SheetViewModel>();
        foreach (var c in certs)
        {
            var url = certificates.VerifyUrl(c.VerifyCode, Request);
            sheets.Add(new SheetViewModel(c, await branches.GetAsync(c.BranchId, ct), QrCodes.Svg(url), url));
        }
        return sheets;
    }

    [HttpPost, Authorize(Policy = "Admin")]
    public async Task<IActionResult> Revoke(int id, string? reason, CancellationToken ct)
    {
        if (!await certificates.RevokeAsync(id, User.GetUserId(), reason, ct)) return NotFound();
        TempData["Success"] = "Certificate cancelled. Scanning its QR code now shows it as cancelled.";
        return RedirectToAction(nameof(Print), new { id });
    }

    private async Task FillAsync(IssueViewModel model, CancellationToken ct)
    {
        var branch = await certificates.BranchAsync(ct);
        model.Types = await db.CertificateTypes.AsNoTracking().Where(t => t.IsActive).OrderBy(t => t.NameEn).ToListAsync(ct);
        model.DefaultIssueDate = certificates.IssueDateForNow();
        // With course-code numbering the number depends on the course chosen (and the year of the certificate date).
        var date = model.IssueDate ?? model.DefaultIssueDate;
        if (branch.UsesCourseCodes)
            foreach (var t in model.Types)
                model.NextNumbers[t.Id] = (await certificates.PreviewNumbersAsync(branch, t, date, 1, ct)).First;
        model.NumberWithoutType = (await certificates.PreviewNumbersAsync(branch, null, date, 1, ct)).First;
        model.NextNumber = model.CertificateTypeId is { } chosen && model.NextNumbers.TryGetValue(chosen, out var n) ? n : model.NumberWithoutType;
        model.NationalitySuggestions = await db.Certificates.AsNoTracking()
            .Select(c => c.Nationality).Distinct().OrderBy(n => n).Take(300).ToListAsync(ct);
    }
}
