using System.Text.Json;
using Certificates.Web.Data;
using Certificates.Web.Models;
using Certificates.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Certificates.Web.Controllers;

/// <summary>Bulk certificates from an Excel sheet: upload → check every row → confirm → print the whole batch.</summary>
public sealed class ImportController(CertificatesDbContext db, CertificateService certificates) : Controller
{
    private const long MaxFileBytes = 10 * 1024 * 1024;

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct) => View(await BuildIndexAsync(new ImportIndexViewModel(), ct));

    [HttpGet]
    public IActionResult Template() =>
        File(ExcelImport.Template(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "Certificates-import-template.xlsx");

    [HttpPost, RequestSizeLimit(MaxFileBytes + 1024 * 1024)]
    public async Task<IActionResult> Upload(int? certificateTypeId, IFormFile? file, CancellationToken ct)
    {
        var model = new ImportIndexViewModel { CertificateTypeId = certificateTypeId };
        if (certificateTypeId is null) model.Error = "Choose the certificate.";
        else if (file is null || file.Length == 0) model.Error = "Choose the Excel file.";
        else if (!file.FileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
            model.Error = "The file must be an Excel .xlsx file. For an old .xls file, open it in Excel and use Save As → Excel Workbook (.xlsx).";
        else if (file.Length > MaxFileBytes) model.Error = "The file is larger than 10 MB.";
        if (model.Error is not null) return View(nameof(Index), await BuildIndexAsync(model, ct));

        var type = await db.CertificateTypes.AsNoTracking().SingleOrDefaultAsync(t => t.Id == certificateTypeId && t.IsActive, ct);
        if (type is null)
        {
            model.Error = "Choose an active certificate.";
            return View(nameof(Index), await BuildIndexAsync(model, ct));
        }

        List<ImportRow> rows;
        try
        {
            await using var stream = file!.OpenReadStream();
            rows = ExcelImport.Read(stream);
        }
        catch (InvalidOperationException ex)
        {
            model.Error = ex.Message;
            return View(nameof(Index), await BuildIndexAsync(model, ct));
        }
        catch (Exception)
        {
            model.Error = "The file could not be read. Make sure it is an Excel .xlsx file and not password protected.";
            return View(nameof(Index), await BuildIndexAsync(model, ct));
        }

        if (rows.Count == 0)
        {
            model.Error = "No rows found. Put Name, Name (Arabic), QID and Nationality in the first sheet (one student per row).";
            return View(nameof(Index), await BuildIndexAsync(model, ct));
        }

        return View("Preview", await BuildPreviewAsync(type, file!.FileName, rows, includeAlreadyIssued: false, issueDate: null, trainingFrom: null, trainingTo: null, ct));
    }

    /// <summary>Same rows again, after ticking or unticking "also issue to students who already have it".</summary>
    [HttpPost]
    public async Task<IActionResult> Recheck(int certificateTypeId, string fileName, string rowsJson, bool includeAlreadyIssued, DateOnly? issueDate,
        DateOnly? trainingFrom, DateOnly? trainingTo, CancellationToken ct)
    {
        var (type, rows) = await ReadPostedAsync(certificateTypeId, rowsJson, ct);
        if (type is null) return RedirectToAction(nameof(Index));
        return View("Preview", await BuildPreviewAsync(type, fileName, rows, includeAlreadyIssued, issueDate, trainingFrom, trainingTo, ct));
    }

    [HttpPost]
    public async Task<IActionResult> Confirm(int certificateTypeId, string fileName, string rowsJson, bool includeAlreadyIssued, DateOnly? issueDate,
        DateOnly? trainingFrom, DateOnly? trainingTo, CancellationToken ct)
    {
        var (type, rows) = await ReadPostedAsync(certificateTypeId, rowsJson, ct);
        if (type is null) return RedirectToAction(nameof(Index));

        // Check everything again: the rows came back from the browser, and others may have issued meanwhile.
        var preview = await BuildPreviewAsync(type, fileName, rows, includeAlreadyIssued, issueDate, trainingFrom, trainingTo, ct);
        if (preview.ToIssue.Count == 0)
        {
            preview.Error = "There are no rows to issue.";
            return View("Preview", preview);
        }
        if (issueDate is null || certificates.CheckIssueDate(issueDate.Value) is not null)
        {
            preview.Error = issueDate is null ? "Enter the certificate date." : certificates.CheckIssueDate(issueDate.Value);
            return View("Preview", preview);
        }
        if (preview.NeedsBatchPeriod && CertificateRules.CheckTrainingPeriod(trainingFrom, trainingTo, issueDate.Value) is { } periodError)
        {
            preview.Error = periodError;
            return View("Preview", preview);
        }

        // A row's own dates (from the sheet) win; the rest get the period typed on this page. Rows with only one
        // of the two dates take the other one from the page.
        var people = preview.ToIssue.Select(r => new PersonRow(r.Name, r.NameAr, r.QatarId, r.Nationality,
            r.TrainingFrom ?? trainingFrom!.Value, r.TrainingTo ?? trainingTo!.Value)).ToList();
        List<Certificate> issued;
        try
        {
            issued = await certificates.IssueManyAsync(type.Id, people, User.GetUserId(), string.IsNullOrWhiteSpace(fileName) ? "import.xlsx" : fileName, issueDate, ct);
        }
        catch (InvalidOperationException ex) // e.g. the course has no code yet for course-code numbering
        {
            preview.Error = ex.Message;
            return View("Preview", preview);
        }

        TempData["Success"] = $"{issued.Count} certificates issued ({issued[0].Number} to {issued[^1].Number}).";
        return RedirectToAction("PrintBatch", "Certificates", new { id = issued[0].ImportBatchId });
    }

    private async Task<(CertificateType? Type, List<ImportRow> Rows)> ReadPostedAsync(int typeId, string? rowsJson, CancellationToken ct)
    {
        var type = await db.CertificateTypes.AsNoTracking().SingleOrDefaultAsync(t => t.Id == typeId && t.IsActive, ct);
        List<PostedRow> posted;
        try { posted = JsonSerializer.Deserialize<List<PostedRow>>(rowsJson ?? "[]") ?? []; }
        catch (JsonException) { posted = []; }
        if (posted.Count == 0 || posted.Count > ExcelImport.MaxRows) return (null, []);
        return (type, posted.Select(p => new ImportRow
        {
            RowNumber = p.Row, Name = p.Name ?? "", NameAr = p.NameAr ?? "", QatarId = p.Qid ?? "", Nationality = p.Nat ?? "", FromText = p.From ?? "", ToText = p.To ?? "",
        }).ToList());
    }

    private async Task<ImportPreviewViewModel> BuildPreviewAsync(CertificateType type, string fileName, List<ImportRow> rows, bool includeAlreadyIssued,
        DateOnly? issueDate, DateOnly? trainingFrom, DateOnly? trainingTo, CancellationToken ct)
    {
        ExcelImport.Validate(rows);
        // A row with its own training dates is checked here (it doesn't depend on the period typed on the page,
        // except for a missing half, which is then taken from the page).
        var date = issueDate ?? certificates.IssueDateForNow();
        foreach (var r in rows.Where(r => r.IsValid && r.HasOwnPeriod))
        {
            var from = r.TrainingFrom ?? trainingFrom;
            var to = r.TrainingTo ?? trainingTo;
            if (from is not null && to is not null && CertificateRules.CheckTrainingPeriod(from, to, date) is { } error)
                r.Errors.Add(error);
        }

        var already = await certificates.AlreadyIssuedAsync(type.Id, rows.Where(r => r.IsValid).Select(r => r.QatarId), ct);
        foreach (var r in rows) r.AlreadyIssued = r.IsValid && already.Contains(r.QatarId);

        var toIssue = rows.Where(r => r.IsValid && (includeAlreadyIssued || !r.AlreadyIssued)).ToList();
        var branch = await certificates.BranchAsync(ct);
        var (firstNumber, lastNumber) = await certificates.PreviewNumbersAsync(branch, type, date, toIssue.Count, ct);
        return new ImportPreviewViewModel
        {
            Type = type,
            FileName = Path.GetFileName(fileName ?? ""),
            Rows = rows,
            ToIssue = toIssue,
            IncludeAlreadyIssued = includeAlreadyIssued,
            FirstNumber = firstNumber,
            LastNumber = lastNumber,
            DefaultIssueDate = certificates.IssueDateForNow(),
            IssueDate = date,
            TrainingFrom = trainingFrom,
            TrainingTo = trainingTo,
            RowsJson = JsonSerializer.Serialize(rows
                .Select(r => new PostedRow { Row = r.RowNumber, Name = r.Name, NameAr = r.NameAr, Qid = r.QatarId, Nat = r.Nationality, From = r.FromText, To = r.ToText })),
        };
    }

    private async Task<ImportIndexViewModel> BuildIndexAsync(ImportIndexViewModel model, CancellationToken ct)
    {
        model.Types = await db.CertificateTypes.AsNoTracking().Where(t => t.IsActive).OrderBy(t => t.NameEn).ToListAsync(ct);
        if (model.CertificateTypeId is null && model.Types.Count == 1) model.CertificateTypeId = model.Types[0].Id;
        model.Batches = await db.ImportBatches.AsNoTracking().Include(b => b.CertificateType).Include(b => b.CreatedBy)
            .OrderByDescending(b => b.Id).Take(20).ToListAsync(ct);
        return model;
    }

    public sealed class PostedRow
    {
        public int Row { get; set; }
        public string? Name { get; set; }
        public string? NameAr { get; set; }
        public string? Qid { get; set; }
        public string? Nat { get; set; }
        public string? From { get; set; }
        public string? To { get; set; }
    }
}
