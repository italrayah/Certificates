using System.Security.Claims;
using Certificates.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Certificates.Web.Services;

/// <summary>
/// The branch the signed-in user works in. Branch staff and branch admins: always their own branch (from their login).
/// Admins of all branches: the branch chosen in the top bar (a cookie), the main branch until they choose.
/// Not signed in (public QR and email pages) or no request (background email sender): no branch, so no filter.
/// </summary>
public sealed class BranchScope(IHttpContextAccessor accessor) : IBranchScope
{
    public const string ClaimType = "branch_id";
    public const string CookieName = "Certificates.Branch";

    public int? BranchId
    {
        get
        {
            var ctx = accessor.HttpContext;
            var user = ctx?.User;
            if (user?.Identity?.IsAuthenticated != true) return null;
            if (int.TryParse(user.FindFirstValue(ClaimType), out var own)) return own;
            return int.TryParse(ctx!.Request.Cookies[CookieName], out var chosen) && chosen > 0 ? chosen : Branch.MainId;
        }
    }

    /// <summary>An admin with no branch of their own: sees every branch (one at a time) and manages branches.</summary>
    public static bool IsAllBranchesAdmin(ClaimsPrincipal user) => user.IsInRole("Admin") && !user.HasClaim(c => c.Type == ClaimType);
}

/// <summary>Branch names, prefixes and designs, read once per request.</summary>
public sealed class BranchDirectory(CertificatesDbContext db, IBranchScope scope)
{
    private List<Branch>? _all;

    public async Task<List<Branch>> AllAsync(CancellationToken ct = default) =>
        _all ??= await db.Branches.AsNoTracking().OrderBy(b => b.Id).ToListAsync(ct);

    /// <summary>The branch the signed-in user works in (the main branch when there is none, e.g. a stale cookie).</summary>
    public async Task<Branch> CurrentAsync(CancellationToken ct = default) => await GetAsync(scope.BranchId ?? Branch.MainId, ct);

    public async Task<Branch> GetAsync(int id, CancellationToken ct = default)
    {
        var all = await AllAsync(ct);
        return all.FirstOrDefault(b => b.Id == id) ?? all.First(b => b.Id == Branch.MainId);
    }
}

/// <summary>
/// The certificate designs the portal can print. Each branch picks one. A design is a Razor partial (the A4 sheet)
/// plus its stylesheet, fonts and the logo shown in the top bar and on its public pages (QR check, email link).
/// The print page always loads certificate.css (toolbar and print rules) and then the design's own stylesheet.
/// </summary>
public static class CertificateDesigns
{
    /// <param name="LogoWide">The logo is wider than tall (shown in a wider tile in the top bar).</param>
    /// <param name="Theme">Portal colour theme while this branch is viewed: a body class in site.css (null = the default maroon and orange).</param>
    /// <param name="ThemeColor">Browser / installed-app title bar colour for that theme.</param>
    public sealed record Design(string Key, string Name, string Partial, string Stylesheet, string FontsUrl, string Logo,
        bool LogoWide = false, string? Theme = null, string ThemeColor = "#6a1a33");

    public const string BaseStylesheet = "~/css/certificate.css";

    public static readonly IReadOnlyList<Design> All =
    [
        new("TemplateB", "Al Rayah – Template B (maroon ribbon, details panel)",
            "~/Views/Certificates/_Sheet.cshtml", BaseStylesheet,
            "https://fonts.googleapis.com/css2?family=Amiri:wght@700&family=Cairo:wght@400;600;700&family=Cinzel+Decorative:wght@700&family=Cormorant+Garamond:ital,wght@1,500&family=Poppins:wght@400;600;700&display=swap",
            "~/images/logo.png"),
        new("Dallah", "Dallah Driving Academy (gold and navy frame)",
            "~/Views/Certificates/_SheetDallah.cshtml", "~/css/certificate-dallah.css",
            "https://fonts.googleapis.com/css2?family=Arimo:wght@400;700&family=Cairo:wght@400;600;700&family=UnifrakturMaguntia&display=swap",
            "~/images/dallah/logo.png", LogoWide: true, Theme: "theme-dallah", ThemeColor: "#0b2a66"),
    ];

    public static Design Get(string? key) => All.FirstOrDefault(d => d.Key == key) ?? All[0];
}
