using Certificates.Web.Data;
using Certificates.Web.Models;
using Certificates.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Certificates.Web.Controllers;

/// <summary>The list of certificates staff can choose from (English + Arabic names).</summary>
[Authorize(Policy = "Admin")]
public sealed class CertificateTypesController(CertificatesDbContext db) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var types = await db.CertificateTypes.AsNoTracking().OrderByDescending(t => t.IsActive).ThenBy(t => t.NameEn).ToListAsync(ct);
        ViewBag.Counts = await db.Certificates.GroupBy(c => c.CertificateTypeId)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        return View(types);
    }

    [HttpGet]
    public IActionResult Create() => View("Edit", new CertificateTypeEditModel());

    [HttpGet]
    public async Task<IActionResult> Edit(int id, CancellationToken ct)
    {
        var t = await db.CertificateTypes.FindAsync([id], ct);
        if (t is null) return NotFound();
        return View(new CertificateTypeEditModel { Id = t.Id, NameEn = t.NameEn, NameAr = t.NameAr, IsActive = t.IsActive });
    }

    [HttpPost]
    public async Task<IActionResult> Save(CertificateTypeEditModel model, CancellationToken ct)
    {
        model.NameEn = (model.NameEn ?? "").Trim();
        model.NameAr = (model.NameAr ?? "").Trim();
        if (await db.CertificateTypes.AnyAsync(t => t.NameEn == model.NameEn && t.Id != model.Id, ct))
            ModelState.AddModelError(nameof(model.NameEn), "A certificate with this English name already exists.");
        if (!ModelState.IsValid) return View("Edit", model);

        CertificateType? type;
        if (model.Id == 0)
        {
            type = new CertificateType();
            db.CertificateTypes.Add(type);
        }
        else
        {
            type = await db.CertificateTypes.FindAsync([model.Id], ct);
            if (type is null) return NotFound();
        }

        type.NameEn = model.NameEn;
        type.NameAr = model.NameAr;
        type.IsActive = model.IsActive;
        await db.SaveChangesAsync(ct);
        TempData["Success"] = $"Saved \"{type.NameEn}\". Certificates already issued keep the name they were printed with.";
        return RedirectToAction(nameof(Index));
    }
}

[Authorize(Policy = "Admin")]
public sealed class UsersController(CertificatesDbContext db, AccountService accounts) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct) =>
        View(await db.Users.AsNoTracking().OrderByDescending(u => u.IsActive).ThenBy(u => u.DisplayName).ToListAsync(ct));

    [HttpGet]
    public IActionResult Create() => View(new UserCreateModel());

    [HttpPost]
    public async Task<IActionResult> Create(UserCreateModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid) return View(model);
        try
        {
            await accounts.CreateAsync(model.UserName, model.DisplayName, model.Password, model.IsAdmin, ct);
        }
        catch (InvalidOperationException ex)
        {
            ModelState.AddModelError("", ex.Message);
            return View(model);
        }
        TempData["Success"] = $"User {model.UserName.Trim()} created.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id, CancellationToken ct)
    {
        var u = await db.Users.FindAsync([id], ct);
        if (u is null) return NotFound();
        return View(new UserEditModel { Id = u.Id, UserName = u.UserName, DisplayName = u.DisplayName, IsAdmin = u.IsAdmin, IsActive = u.IsActive });
    }

    [HttpPost]
    public async Task<IActionResult> Edit(UserEditModel model, CancellationToken ct)
    {
        var user = await db.Users.FindAsync([model.Id], ct);
        if (user is null) return NotFound();
        model.UserName = user.UserName;

        var isSelf = user.Id == User.GetUserId();
        if (isSelf && (!model.IsActive || !model.IsAdmin))
            ModelState.AddModelError("", "You can't remove your own admin rights or deactivate yourself.");
        if (!ModelState.IsValid) return View(model);

        user.DisplayName = model.DisplayName.Trim();
        user.IsAdmin = model.IsAdmin;
        user.IsActive = model.IsActive;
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
                return View(model);
            }
        }

        TempData["Success"] = $"User {user.UserName} saved.";
        return RedirectToAction(nameof(Index));
    }
}

/// <summary>Numbering: lets an admin continue from the last number of the old certificates.</summary>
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
                TempData["Success"] = $"The next certificate will be {certificates.Format(model.NextSerial)}.";
                return RedirectToAction(nameof(Index));
            }
            catch (InvalidOperationException ex)
            {
                ModelState.AddModelError(nameof(model.NextSerial), ex.Message);
            }
        }
        return View(await BuildAsync(model.NextSerial, ct));
    }

    private async Task<SettingsViewModel> BuildAsync(int? typed, CancellationToken ct)
    {
        var next = await certificates.GetNextSerialAsync(ct);
        var last = await db.Certificates.OrderByDescending(c => c.Serial).Select(c => c.Number).FirstOrDefaultAsync(ct);
        var o = options.Value;
        return new SettingsViewModel
        {
            NextSerial = typed ?? next,
            NextNumberPreview = certificates.Format(next),
            LastIssuedNumber = last,
            Prefix = o.NumberPrefix,
            IssueDateOffsetDays = o.IssueDateOffsetDays,
            TimeZone = o.TimeZone,
            PublicBaseUrl = string.IsNullOrWhiteSpace(o.PublicBaseUrl) ? "(not set: uses the address the portal is opened with)" : o.PublicBaseUrl,
        };
    }
}

[AllowAnonymous]
public sealed class HomeController : Controller
{
    public IActionResult Error() => View();
}
