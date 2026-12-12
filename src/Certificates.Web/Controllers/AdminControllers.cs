using Certificates.Web.Data;
using Certificates.Web.Models;
using Certificates.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Certificates.Web.Controllers;

/// <summary>The list of certificates staff of this branch can choose from (English + Arabic names).</summary>
[Authorize(Policy = "Admin")]
public sealed class CertificateTypesController(CertificatesDbContext db, BranchDirectory branches) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var types = await db.CertificateTypes.AsNoTracking().OrderByDescending(t => t.IsActive).ThenBy(t => t.NameEn).ToListAsync(ct);
        ViewBag.Counts = await db.Certificates.GroupBy(c => c.CertificateTypeId)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var branch = await branches.CurrentAsync(ct);
        ViewBag.BranchName = branch.NameEn;
        ViewBag.UsesCourseCodes = branch.UsesCourseCodes;
        return View(types);
    }

    [HttpGet]
    public async Task<IActionResult> Create(CancellationToken ct) => View("Edit", await FillAsync(new CertificateTypeEditModel(), ct));

    [HttpGet]
    public async Task<IActionResult> Edit(int id, CancellationToken ct)
    {
        var t = await db.CertificateTypes.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (t is null) return NotFound();
        return View(await FillAsync(new CertificateTypeEditModel
        {
            Id = t.Id, NameEn = t.NameEn, NameAr = t.NameAr, DetailsEn = t.DetailsEn, DetailsAr = t.DetailsAr, NumberCode = t.NumberCode, IsActive = t.IsActive,
        }, ct));
    }

    [HttpPost]
    public async Task<IActionResult> Save(CertificateTypeEditModel model, CancellationToken ct)
    {
        await FillAsync(model, ct);
        model.NameEn = (model.NameEn ?? "").Trim();
        model.NameAr = (model.NameAr ?? "").Trim();
        model.DetailsEn = CertificateRules.NormalizeLines(model.DetailsEn);
        model.DetailsAr = CertificateRules.NormalizeLines(model.DetailsAr);
        model.NumberCode = string.IsNullOrWhiteSpace(model.NumberCode) ? null : model.NumberCode.Trim().ToUpperInvariant();
        if (CertificateRules.LineCount(model.DetailsEn) > CertificateRules.MaxDetailLines)
            ModelState.AddModelError(nameof(model.DetailsEn), $"Use at most {CertificateRules.MaxDetailLines} lines.");
        if (CertificateRules.LineCount(model.DetailsAr) > CertificateRules.MaxDetailLines)
            ModelState.AddModelError(nameof(model.DetailsAr), $"Use at most {CertificateRules.MaxDetailLines} lines.");
        if (await db.CertificateTypes.AnyAsync(t => t.NameEn == model.NameEn && t.Id != model.Id, ct))
            ModelState.AddModelError(nameof(model.NameEn), "A certificate with this English name already exists.");
        // The course code is part of the number (DDA/DRTP/2026/A0001); each course counts on its own, so two courses
        // of the branch can't share one.
        if (model.NumberCode is null)
        {
            if (model.UsesCourseCodes) ModelState.AddModelError(nameof(model.NumberCode), "Enter the course code for the numbers (e.g. DRTP).");
        }
        else if (!CertificateRules.IsValidCourseCode(model.NumberCode))
            ModelState.AddModelError(nameof(model.NumberCode), $"Use 2 to {CertificateRules.MaxCourseCodeLength} capital letters or digits, starting with a letter (e.g. DRTP).");
        else if (await db.CertificateTypes.Where(t => t.NumberCode == model.NumberCode && t.Id != model.Id).Select(t => t.NameEn).FirstOrDefaultAsync(ct) is { } other)
            ModelState.AddModelError(nameof(model.NumberCode), $"\"{other}\" already uses this code. Each course needs its own.");
        if (!ModelState.IsValid) return View("Edit", model);

        CertificateType? type;
        if (model.Id == 0)
        {
            type = new CertificateType { BranchId = (await branches.CurrentAsync(ct)).Id };
            db.CertificateTypes.Add(type);
        }
        else
        {
            type = await db.CertificateTypes.SingleOrDefaultAsync(x => x.Id == model.Id, ct);
            if (type is null) return NotFound();
        }

        type.NameEn = model.NameEn;
        type.NameAr = model.NameAr;
        type.DetailsEn = model.DetailsEn;
        type.DetailsAr = model.DetailsAr;
        type.NumberCode = model.NumberCode;
        type.IsActive = model.IsActive;
        await db.SaveChangesAsync(ct);
        TempData["Success"] = $"Saved \"{type.NameEn}\". Certificates already issued keep the name and number they were printed with.";
        return RedirectToAction(nameof(Index));
    }

    private async Task<CertificateTypeEditModel> FillAsync(CertificateTypeEditModel model, CancellationToken ct)
    {
        var branch = await branches.CurrentAsync(ct);
        model.UsesCourseCodes = branch.UsesCourseCodes;
        model.Prefix = branch.NumberPrefix;
        return model;
    }
}

/// <summary>
/// Logins. A branch admin sees and creates only the logins of their own branch. An admin of all branches sees every
/// login and chooses each one's branch (or "all branches" for another such admin).
/// </summary>
[Authorize(Policy = "Admin")]
public sealed class UsersController(CertificatesDbContext db, AccountService accounts, BranchDirectory branches) : Controller
{
    private bool AllBranches => BranchScope.IsAllBranchesAdmin(User);

    /// <summary>Users this admin may manage.</summary>
    private async Task<IQueryable<AppUser>> ManagedAsync(CancellationToken ct)
    {
        if (AllBranches) return db.Users;
        var own = (await branches.CurrentAsync(ct)).Id;
        return db.Users.Where(u => u.BranchId == own);
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct) =>
        View(new UserListViewModel
        {
            Users = await (await ManagedAsync(ct)).AsNoTracking().OrderByDescending(u => u.IsActive).ThenBy(u => u.BranchId).ThenBy(u => u.DisplayName).ToListAsync(ct),
            BranchNames = (await branches.AllAsync(ct)).ToDictionary(b => b.Id, b => b.NameEn),
            AllBranches = AllBranches,
            BranchName = (await branches.CurrentAsync(ct)).NameEn,
        });

    [HttpGet]
    public async Task<IActionResult> Create(CancellationToken ct)
    {
        var model = new UserCreateModel { BranchId = (await branches.CurrentAsync(ct)).Id };
        await FillAsync(model, ct);
        return View(model);
    }

    [HttpPost]
    public async Task<IActionResult> Create(UserCreateModel model, CancellationToken ct)
    {
        if (!AllBranches) model.BranchId = (await branches.CurrentAsync(ct)).Id; // branch admins add to their own branch only
        if (ModelState.IsValid)
        {
            try
            {
                await accounts.CreateAsync(model.UserName, model.DisplayName, model.Password, model.IsAdmin, model.BranchId, ct);
                TempData["Success"] = $"User {model.UserName.Trim()} created.";
                return RedirectToAction(nameof(Index));
            }
            catch (InvalidOperationException ex)
            {
                ModelState.AddModelError("", ex.Message);
            }
        }
        await FillAsync(model, ct);
        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id, CancellationToken ct)
    {
        var u = await (await ManagedAsync(ct)).SingleOrDefaultAsync(x => x.Id == id, ct);
        if (u is null) return NotFound();
        var model = new UserEditModel { Id = u.Id, UserName = u.UserName, CurrentUserName = u.UserName, DisplayName = u.DisplayName, IsAdmin = u.IsAdmin, IsActive = u.IsActive, BranchId = u.BranchId };
        await FillAsync(model, ct);
        return View(model);
    }

    [HttpPost]
    public async Task<IActionResult> Edit(UserEditModel model, CancellationToken ct)
    {
        var user = await (await ManagedAsync(ct)).SingleOrDefaultAsync(x => x.Id == model.Id, ct);
        if (user is null) return NotFound();
        model.CurrentUserName = user.UserName;
        model.UserName = (model.UserName ?? "").Trim();
        // Users are not split by branch, so the name must be free across every branch (any other login, active or not).
        if (model.UserName.Length > 0 && await db.Users.AnyAsync(u => u.Id != user.Id && u.UserName == model.UserName, ct))
            ModelState.AddModelError(nameof(model.UserName), $"User name '{model.UserName}' is already taken.");

        var isSelf = user.Id == User.GetUserId();
        if (isSelf && (!model.IsActive || !model.IsAdmin))
            ModelState.AddModelError("", "You can't remove your own admin rights or deactivate yourself.");
        // Only an admin of all branches moves logins between branches, and never their own (it would sign them out).
        if (!AllBranches || isSelf) model.BranchId = user.BranchId;
        try { AccountService.CheckBranch(model.IsAdmin, model.BranchId); }
        catch (InvalidOperationException ex) { ModelState.AddModelError(nameof(model.BranchId), ex.Message); }
        if (model.BranchId is not null && (await branches.AllAsync(ct)).All(b => b.Id != model.BranchId))
            ModelState.AddModelError(nameof(model.BranchId), "Choose the branch.");
        if (!ModelState.IsValid)
        {
            await FillAsync(model, ct);
            return View(model);
        }

        var renamed = !string.Equals(user.UserName, model.UserName, StringComparison.Ordinal);
        var oldName = user.UserName;
        user.UserName = model.UserName;
        user.DisplayName = model.DisplayName.Trim();
        user.IsAdmin = model.IsAdmin;
        user.IsActive = model.IsActive;
        user.BranchId = model.BranchId;
        await db.SaveChangesAsync(ct);

        if (!string.IsNullOrEmpty(model.NewPassword))
        {
            try
            {
                await accounts.SetPasswordAsync(user.Id, model.NewPassword, ct);
            }
            catch (InvalidOperationException ex)
            {
                ModelState.AddModelError(nameof(model.NewPassword), ex.Message);
                await FillAsync(model, ct);
                return View(model);
            }
        }

        TempData["Success"] = renamed
            ? $"User {oldName} saved. They now sign in as {user.UserName}."
            : $"User {user.UserName} saved.";
        return RedirectToAction(nameof(Index));
    }

    private async Task FillAsync(UserCreateModel model, CancellationToken ct)
    {
        model.CanChooseBranch = AllBranches;
        model.Branches = await branches.AllAsync(ct);
    }

    private async Task FillAsync(UserEditModel model, CancellationToken ct)
    {
        model.CanChooseBranch = AllBranches && model.Id != User.GetUserId();
        model.Branches = await branches.AllAsync(ct);
    }
}

/// <summary>Numbering of this branch: lets an admin continue from the last number of the old certificates.</summary>
[Authorize(Policy = "Admin")]
public sealed class SettingsController(CertificatesDbContext db, CertificateService certificates, IOptions<CertificateOptions> options) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct) => View(await BuildAsync(null, ct));

    [HttpPost]
    public async Task<IActionResult> Index(SettingsViewModel model, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            try
            {
                await certificates.SetNextSerialAsync(model.NextSerial, ct);
                TempData["Success"] = $"The next certificate will be {certificates.Format(await certificates.BranchAsync(ct), model.NextSerial)}.";
                return RedirectToAction(nameof(Index));
            }
            catch (InvalidOperationException ex)
            {
                ModelState.AddModelError(nameof(model.NextSerial), ex.Message);
            }
        }
        return View(await BuildAsync(model.NextSerial, ct));
    }

    /// <summary>Course-code numbering: where one course's series of a year continues (e.g. A0150 after paper certificates).</summary>
    [HttpPost]
    public async Task<IActionResult> SetSeries(string? seriesCode, int seriesYear, string? seriesNext, CancellationToken ct)
    {
        var code = (seriesCode ?? "").Trim().ToUpperInvariant();
        var next = CertificateRules.ParseCodedSequence(seriesNext);
        try
        {
            if (next is null) throw new InvalidOperationException("Enter the next number as a letter and up to 4 digits, e.g. A0150.");
            await certificates.SetNextCodedAsync(code, seriesYear, next.Value, ct);
            var branch = await certificates.BranchAsync(ct);
            TempData["Success"] = $"The next {code} certificate of {seriesYear} will be {CertificateRules.FormatCodedNumber(branch.NumberPrefix, code, seriesYear, next.Value)}.";
            return RedirectToAction(nameof(Index));
        }
        catch (InvalidOperationException ex)
        {
            ModelState.AddModelError("SeriesNext", ex.Message);
            var model = await BuildAsync(null, ct);
            model.SeriesCode = code;
            model.SeriesYear = seriesYear;
            model.SeriesNext = seriesNext;
            return View(nameof(Index), model);
        }
    }

    private async Task<SettingsViewModel> BuildAsync(int? typed, CancellationToken ct)
    {
        var branch = await certificates.BranchAsync(ct);
        var next = await certificates.GetNextSerialAsync(branch, ct);
        var last = await db.Certificates.OrderByDescending(c => c.Serial).Select(c => c.Number).FirstOrDefaultAsync(ct);
        var o = options.Value;
        var model = new SettingsViewModel
        {
            NextSerial = typed ?? next,
            NextNumberPreview = certificates.Format(branch, next),
            LastIssuedNumber = last,
            BranchName = branch.NameEn,
            Prefix = branch.NumberPrefix,
            UsesCourseCodes = branch.UsesCourseCodes,
            IssueDateOffsetDays = o.IssueDateOffsetDays,
            TimeZone = o.TimeZone,
            PublicBaseUrl = string.IsNullOrWhiteSpace(o.PublicBaseUrl) ? "(not set: uses the address the portal is opened with)" : o.PublicBaseUrl,
        };
        if (branch.UsesCourseCodes)
        {
            var date = certificates.IssueDateForNow();
            model.SeriesYear = date.Year;
            var types = await db.CertificateTypes.AsNoTracking().OrderByDescending(t => t.IsActive).ThenBy(t => t.NameEn).ToListAsync(ct);
            model.TypesWithoutCode = types.Where(t => t.IsActive && t.NumberCode is null).Select(t => t.NameEn).ToList();
            foreach (var t in types.Where(t => t.NumberCode is not null))
            {
                var seq = await certificates.GetNextCodedAsync(branch.Id, t.NumberCode!, date.Year, ct);
                model.Series.Add(new CourseSeriesRow
                {
                    Code = t.NumberCode!,
                    Course = t.NameEn,
                    IsActive = t.IsActive,
                    NextNumber = seq <= CertificateRules.MaxCodedSequence
                        ? CertificateRules.FormatCodedNumber(branch.NumberPrefix, t.NumberCode!, date.Year, seq)
                        : "(series full)",
                });
            }
            model.NextNumberPreview = await certificates.NextNumberLabelAsync(branch, ct);
        }
        return model;
    }
}

/// <summary>
/// Branches (admins of all branches only): each with its own names, number prefix and certificate design. Also the
/// branch switch in the top bar.
/// </summary>
[Authorize(Policy = "AllBranches")]
public sealed class BranchesController(CertificatesDbContext db, CertificateService certificates, BranchDirectory branches) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var list = new List<BranchListItem>();
        foreach (var b in await branches.AllAsync(ct))
        {
            list.Add(new BranchListItem
            {
                Branch = b,
                Certificates = await db.Certificates.IgnoreQueryFilters().CountAsync(c => c.BranchId == b.Id, ct),
                Types = await db.CertificateTypes.IgnoreQueryFilters().CountAsync(t => t.BranchId == b.Id && t.IsActive, ct),
                Users = await db.Users.CountAsync(u => u.BranchId == b.Id && u.IsActive, ct),
                NextNumber = await certificates.NextNumberLabelAsync(b, ct),
            });
        }
        return View(list);
    }

    [HttpGet]
    public IActionResult Create() => View("Edit", new BranchEditModel { Design = CertificateDesigns.All[0].Key, NumberStyle = NumberStyles.Plain });

    [HttpGet]
    public async Task<IActionResult> Edit(int id, CancellationToken ct)
    {
        var b = await db.Branches.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (b is null) return NotFound();
        return View(new BranchEditModel
        {
            Id = b.Id, NameEn = b.NameEn, NameAr = b.NameAr, NumberPrefix = b.NumberPrefix, NumberStyle = b.NumberStyle, Design = b.Design,
            IssuedCount = await db.Certificates.IgnoreQueryFilters().CountAsync(c => c.BranchId == b.Id, ct),
        });
    }

    [HttpPost]
    public async Task<IActionResult> Save(BranchEditModel model, CancellationToken ct)
    {
        model.NameEn = (model.NameEn ?? "").Trim();
        model.NameAr = (model.NameAr ?? "").Trim();
        model.NumberPrefix = (model.NumberPrefix ?? "").Trim().ToUpperInvariant();

        Branch? branch = null;
        if (model.Id != 0)
        {
            branch = await db.Branches.SingleOrDefaultAsync(x => x.Id == model.Id, ct);
            if (branch is null) return NotFound();
            model.IssuedCount = await db.Certificates.IgnoreQueryFilters().CountAsync(c => c.BranchId == branch.Id, ct);
        }
        var prefixChanged = branch is not null && branch.NumberPrefix != model.NumberPrefix;
        var styleChanged = branch is not null && branch.NumberStyle != model.NumberStyle;
        if (!NumberStyles.IsKnown(model.NumberStyle))
            ModelState.AddModelError(nameof(model.NumberStyle), "Choose how the numbers look.");

        // The prefix can change at any time: it applies to new certificates only. Issued certificates keep the number
        // they were printed with (stored in full), and the branch's counter only goes up, so its own numbers never repeat.
        if (!CertificateRules.IsValidPrefix(model.NumberPrefix))
            ModelState.AddModelError(nameof(model.NumberPrefix), "Use 2 to 10 capital letters or digits, starting with a letter (e.g. RDSC).");
        else if (await db.Branches.AnyAsync(b => b.NumberPrefix == model.NumberPrefix && b.Id != model.Id, ct))
            ModelState.AddModelError(nameof(model.NumberPrefix), "Another branch already uses this prefix. Each branch needs its own.");
        // A prefix another branch used before (its old certificates still carry it) could repeat one of their numbers.
        // The prefix is letters and digits only (checked above), so it is safe inside LIKE.
        else if (await db.Certificates.IgnoreQueryFilters()
                     .AnyAsync(c => c.BranchId != model.Id && (EF.Functions.Like(c.Number, model.NumberPrefix + "[0-9]%")
                                                               || EF.Functions.Like(c.Number, model.NumberPrefix + "/%")), ct))
            ModelState.AddModelError(nameof(model.NumberPrefix), "Certificates of another branch already carry this prefix (from before). Choose a different one.");
        if (CertificateDesigns.All.All(d => d.Key != model.Design))
            ModelState.AddModelError(nameof(model.Design), "Choose the design.");
        if (await db.Branches.AnyAsync(b => b.NameEn == model.NameEn && b.Id != model.Id, ct))
            ModelState.AddModelError(nameof(model.NameEn), "Another branch already has this name.");
        if (!ModelState.IsValid) return View("Edit", model);

        if (branch is null)
        {
            branch = new Branch { CreatedUtc = DateTime.UtcNow };
            db.Branches.Add(branch);
        }
        branch.NameEn = model.NameEn;
        branch.NameAr = model.NameAr;
        branch.NumberPrefix = model.NumberPrefix;
        branch.NumberStyle = model.NumberStyle;
        branch.Design = model.Design;
        await db.SaveChangesAsync(ct);
        await certificates.EnsureCounterAsync(branch.Id, ct);

        // Course-code numbering needs a code on every course of the branch before it can issue.
        var missingCodes = branch.UsesCourseCodes
            ? await db.CertificateTypes.IgnoreQueryFilters().CountAsync(t => t.BranchId == branch.Id && t.IsActive && t.NumberCode == null, ct)
            : 0;
        var codesHint = missingCodes > 0
            ? $" {missingCodes} certificate type{(missingCodes == 1 ? " has" : "s have")} no course code yet: switch to the branch and add one under Certificate types (e.g. DRTP) before issuing."
            : "";
        TempData["Success"] = model.Id == 0
            ? $"Branch \"{branch.NameEn}\" added. Switch to it (top bar) to add its certificate types; then add its staff under Users." + codesHint
            : prefixChanged || styleChanged
                ? $"Branch \"{branch.NameEn}\" saved. The next certificate will be {await certificates.NextNumberLabelAsync(branch, ct)}; certificates already issued keep their numbers." + codesHint
                : $"Branch \"{branch.NameEn}\" saved." + codesHint;
        return RedirectToAction(nameof(Index));
    }

    /// <summary>The branch switch in the top bar: the pages then show that branch only.</summary>
    [HttpPost]
    public async Task<IActionResult> Switch(int id, string? returnUrl, CancellationToken ct)
    {
        if ((await branches.AllAsync(ct)).Any(b => b.Id == id))
        {
            Response.Cookies.Append(BranchScope.CookieName, id.ToString(), new CookieOptions
            {
                HttpOnly = true, IsEssential = true, SameSite = SameSiteMode.Lax, Secure = Request.IsHttps,
                Expires = DateTimeOffset.UtcNow.AddDays(30),
            });
        }
        // Pages of one certificate or import belong to the old branch: go to the history instead.
        var back = Url.IsLocalUrl(returnUrl) && !returnUrl!.Contains("/Print", StringComparison.OrdinalIgnoreCase) && !returnUrl.Contains("/Edit", StringComparison.OrdinalIgnoreCase)
            ? returnUrl : Url.Action("Index", "Certificates")!;
        return LocalRedirect(back);
    }
}

[AllowAnonymous]
public sealed class HomeController : Controller
{
    public IActionResult Error() => View();
}
