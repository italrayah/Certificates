using System.Text.Json;
using Certificates.Web.Data;
using Certificates.Web.Models;
using Certificates.Web.Services;
using Certificates.Web.Services.Mail;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Certificates.Web.Controllers;

/// <summary>Sending certificates by email (always from the no-reply mailbox) and the log of sent emails.</summary>
public sealed class MailController(CertificatesDbContext db, MailQueue queue, CertificateService certificates) : Controller
{
    private const int PageSize = 50;
    private const long MaxFileBytes = 10 * 1024 * 1024;

    /// <summary>Emails page: every email, newest first, with status.</summary>
    [HttpGet]
    public async Task<IActionResult> Index(string? status, int? batchId, int page = 1, CancellationToken ct = default)
    {
        var query = db.MailOuts.AsNoTracking().Include(m => m.CreatedBy).AsQueryable();
        if (batchId is not null) query = query.Where(m => m.ImportBatchId == batchId);
        query = status switch
        {
            "waiting" => query.Where(m => m.Status == MailStatus.Queued || m.Status == MailStatus.Sending),
            "sent" => query.Where(m => m.Status == MailStatus.Sent || m.Status == MailStatus.Saved),
            "failed" => query.Where(m => m.Status == MailStatus.Failed),
            _ => query,
        };
        var total = await query.CountAsync(ct);
        page = Math.Clamp(page, 1, Math.Max(1, (int)Math.Ceiling(total / (double)PageSize)));
        var items = await query.OrderByDescending(m => m.Id).Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(ct);

        var all = db.MailOuts.AsNoTracking();
        return View(new MailLogViewModel
        {
            Items = items, Status = status, BatchId = batchId, Page = page, PageSize = PageSize, TotalCount = total,
            Waiting = await all.CountAsync(m => m.Status == MailStatus.Queued || m.Status == MailStatus.Sending, ct),
            Sent = await all.CountAsync(m => m.Status == MailStatus.Sent || m.Status == MailStatus.Saved, ct),
            Failed = await all.CountAsync(m => m.Status == MailStatus.Failed, ct),
            Enabled = queue.Enabled,
            TestMode = !HttpContext.RequestServices.GetRequiredService<IMailSender>().SendsForReal,
        });
    }

    [HttpPost]
    public async Task<IActionResult> Retry(int id, CancellationToken ct)
    {
        await queue.RetryAsync(id, ct);
        TempData["Success"] = "The email is back in the queue.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> RetryFailed(CancellationToken ct)
    {
        var n = await db.MailOuts.Where(m => m.Status == MailStatus.Failed)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.Status, MailStatus.Queued).SetProperty(m => m.Attempts, 0)
                .SetProperty(m => m.NextAttemptUtc, (DateTime?)null).SetProperty(m => m.LastError, (string?)null), ct);
        TempData["Success"] = $"{n} failed email{(n == 1 ? "" : "s")} put back in the queue.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>One certificate to one address (certificate page).</summary>
    [HttpPost]
    public async Task<IActionResult> SendOne(int certificateId, string? to, CancellationToken ct)
    {
        var result = await TryQueueAsync([new MailRequest(to ?? "", [certificateId])], null, ct);
        if (result is not null) TempData["Success"] = $"Email to {to!.Trim()} is in the queue. Follow it on the Emails page.";
        return RedirectToAction("Print", "Certificates", new { id = certificateId });
    }

    /// <summary>A whole Excel batch to one address, as one email.</summary>
    [HttpPost]
    public async Task<IActionResult> SendBatch(int batchId, string? to, CancellationToken ct)
    {
        var ids = await db.Certificates.Where(c => c.ImportBatchId == batchId && !c.IsRevoked).OrderBy(c => c.Serial).Select(c => c.Id).ToListAsync(ct);
        var result = await TryQueueAsync([new MailRequest(to ?? "", ids)], batchId, ct);
        if (result is not null) TempData["Success"] = $"One email with {ids.Count} certificates to {to!.Trim()} is in the queue.";
        return RedirectToAction("PrintBatch", "Certificates", new { id = batchId });
    }

    /// <summary>Everything matching the History filters, to one address, as one email.</summary>
    [HttpPost]
    public async Task<IActionResult> SendFiltered([FromForm] HistoryFilter filter, string? to, CancellationToken ct)
    {
        var ids = await CertificateHistory.Apply(db.Certificates.AsNoTracking(), filter, certificates.Zone)
            .Where(c => !c.IsRevoked).OrderBy(c => c.Serial).Select(c => c.Id).Take(MailQueue.MaxCertificatesPerEmail + 1).ToListAsync(ct);
        if (ids.Count > MailQueue.MaxCertificatesPerEmail)
            TempData["Error"] = $"More than {MailQueue.MaxCertificatesPerEmail} certificates match: narrow the filters first.";
        else if (ids.Count == 0)
            TempData["Error"] = "No valid certificates match the filters.";
        else if (await TryQueueAsync([new MailRequest(to ?? "", ids)], filter.BatchId, ct) is not null)
            TempData["Success"] = $"One email with {ids.Count} certificate{(ids.Count == 1 ? "" : "s")} to {to!.Trim()} is in the queue.";
        return RedirectToAction("Index", "Certificates", filter.ToRouteValues());
    }

    /// <summary>The certificates ticked on the History page, to one address, as one email.</summary>
    [HttpPost]
    public async Task<IActionResult> SendSelected(string? ids, string? to, string? returnUrl, CancellationToken ct)
    {
        var selected = (ids ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => int.TryParse(s, out var n) ? n : 0).Where(n => n > 0).Distinct().ToList();
        var back = Url.IsLocalUrl(returnUrl) ? returnUrl! : Url.Action("Index", "Certificates")!;

        if (selected.Count == 0) TempData["Error"] = "Tick at least one certificate first.";
        else if (selected.Count > MailQueue.MaxCertificatesPerEmail) TempData["Error"] = $"One email can hold at most {MailQueue.MaxCertificatesPerEmail} certificates.";
        else
        {
            // Keep the certificate-number order in the email; cancelled ones are refused by the queue with a clear message.
            var ordered = new List<int>();
            foreach (var chunk in selected.Chunk(1000))
                ordered.AddRange(await db.Certificates.Where(c => chunk.Contains(c.Id)).OrderBy(c => c.Serial).Select(c => c.Id).ToListAsync(ct));
            if (await TryQueueAsync([new MailRequest(to ?? "", ordered.Count == selected.Count ? ordered : selected)], null, ct) is not null)
            {
                TempData["Success"] = $"One email with {selected.Count} selected certificate{(selected.Count == 1 ? "" : "s")} to {to!.Trim()} is in the queue. Follow it on the Emails page.";
                TempData["ClearSelection"] = true;
            }
        }
        return LocalRedirect(back);
    }

    /// <summary>Excel sheet for "each to its own address", filled with the batch's certificates.</summary>
    [HttpGet]
    public async Task<IActionResult> EmailSheetTemplate(int batchId, CancellationToken ct)
    {
        var certs = await db.Certificates.AsNoTracking().Where(c => c.ImportBatchId == batchId && !c.IsRevoked).OrderBy(c => c.Serial).ToListAsync(ct);
        var batch = await db.ImportBatches.AsNoTracking().SingleOrDefaultAsync(b => b.Id == batchId, ct);
        if (batch is null) return NotFound();
        return File(EmailSheet.Template(certs), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            CertificateRules.SafeFileName($"Emails {batch.FirstNumber} to {batch.LastNumber}.xlsx"));
    }

    [HttpPost, RequestSizeLimit(MaxFileBytes + 1024 * 1024)]
    public async Task<IActionResult> UploadEmails(int batchId, IFormFile? file, CancellationToken ct)
    {
        string? error = null;
        if (file is null || file.Length == 0) error = "Choose the Excel file with the emails.";
        else if (!file.FileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase)) error = "The file must be an Excel .xlsx file.";
        else if (file.Length > MaxFileBytes) error = "The file is larger than 10 MB.";

        List<EmailSheetRow> rows = [];
        if (error is null)
        {
            try
            {
                await using var s = file!.OpenReadStream();
                rows = EmailSheet.Read(s);
                if (rows.Count == 0) error = "No rows found in the sheet.";
            }
            catch (InvalidOperationException ex) { error = ex.Message; }
            catch (Exception) { error = "The file could not be read. Make sure it is an Excel .xlsx file."; }
        }
        if (!await db.ImportBatches.AnyAsync(b => b.Id == batchId, ct)) return NotFound(); // not this branch's import
        if (error is not null)
        {
            TempData["Error"] = error;
            return RedirectToAction("PrintBatch", "Certificates", new { id = batchId });
        }

        return View("Preview", await BuildPreviewAsync(batchId, rows, ct));
    }

    [HttpPost]
    public async Task<IActionResult> ConfirmEmails(int batchId, string rowsJson, CancellationToken ct)
    {
        if (!await db.ImportBatches.AnyAsync(b => b.Id == batchId, ct)) return NotFound();
        List<EmailSheetRow> rows;
        try
        {
            rows = (JsonSerializer.Deserialize<List<PostedEmailRow>>(rowsJson ?? "[]") ?? [])
                .Take(EmailSheet.MaxRows)
                .Select(p => new EmailSheetRow { RowNumber = p.Row, Number = p.Number ?? "", QatarId = p.Qid ?? "", Email = p.Email ?? "" }).ToList();
        }
        catch (JsonException) { rows = []; }

        var preview = await BuildPreviewAsync(batchId, rows, ct);
        if (preview.Requests.Count == 0)
        {
            preview.Error = "There is nothing to send.";
            return View("Preview", preview);
        }

        var queued = await TryQueueAsync(preview.Requests, batchId, ct);
        if (queued is null)
        {
            preview.Error = TempData["Error"] as string;
            return View("Preview", preview);
        }
        TempData["Success"] = $"{queued.Count} email{(queued.Count == 1 ? "" : "s")} ({preview.ValidCount} certificates) are in the queue. They go out about {Math.Max(1, (int)Math.Ceiling(queued.Count / 25.0))} minute(s) from now.";
        return RedirectToAction(nameof(Index), new { batchId });
    }

    private async Task<EmailPreviewViewModel> BuildPreviewAsync(int batchId, List<EmailSheetRow> rows, CancellationToken ct)
    {
        var batch = await db.ImportBatches.AsNoTracking().SingleAsync(b => b.Id == batchId, ct);
        var certs = await db.Certificates.AsNoTracking().Where(c => c.ImportBatchId == batchId).ToListAsync(ct);
        EmailSheet.Match(rows, certs);
        var requests = EmailSheet.Group(rows);
        return new EmailPreviewViewModel
        {
            Batch = batch,
            Rows = rows,
            Requests = requests,
            RowsJson = JsonSerializer.Serialize(rows.Select(r => new PostedEmailRow { Row = r.RowNumber, Number = r.Number, Qid = r.QatarId, Email = r.Email })),
        };
    }

    private async Task<List<MailOut>?> TryQueueAsync(IReadOnlyList<MailRequest> requests, int? batchId, CancellationToken ct)
    {
        try
        {
            return await queue.QueueAsync(requests, User.GetUserId(), certificates.PublicBase(Request), batchId, ct);
        }
        catch (Exception ex) when (ex is InvalidOperationException or MailNotSentException)
        {
            TempData["Error"] = ex.Message;
            return null;
        }
    }

    public sealed class PostedEmailRow
    {
        public int Row { get; set; }
        public string? Number { get; set; }
        public string? Qid { get; set; }
        public string? Email { get; set; }
    }
}
