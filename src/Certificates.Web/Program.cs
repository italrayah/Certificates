using System.Threading.RateLimiting;
using Certificates.Web.Data;
using Certificates.Web.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

// Same date and number handling on every PC and server, whatever its Windows language (e.g. Arabic on the server):
// form dates are read as yyyy-MM-dd and certificate dates are printed in English.
System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = System.Globalization.CultureInfo.InvariantCulture;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

var connectionString = config.GetConnectionString("Certificates")
    ?? throw new InvalidOperationException("ConnectionStrings:Certificates is not configured.");
// Each signed-in user only sees their branch's certificates (filter in CertificatesDbContext).
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IBranchScope, BranchScope>();
builder.Services.AddScoped<BranchDirectory>();
builder.Services.AddDbContext<CertificatesDbContext>(o => o.UseSqlServer(connectionString));
builder.Services.Configure<CertificateOptions>(config.GetSection(CertificateOptions.Section));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<CertificateService>();
builder.Services.AddScoped<AccountService>();

// Certificate emails from the no-reply mailbox, sent in the background (same Microsoft 365 setup as the complaints
// portal). "Graph" sends for real, "Folder" saves .html files (laptop testing), "Off" refuses to send.
builder.Services.Configure<Certificates.Web.Services.Mail.MailOptions>(config.GetSection(Certificates.Web.Services.Mail.MailOptions.Section));
var mailMode = config["Mail:Mode"] ?? "Off";
if (mailMode.Equals("Graph", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddHttpClient(Certificates.Web.Services.Mail.GraphMailSender.HttpClientName, http => http.Timeout = TimeSpan.FromSeconds(30));
    builder.Services.AddSingleton<Certificates.Web.Services.Mail.IMailSender, Certificates.Web.Services.Mail.GraphMailSender>();
}
else if (mailMode.Equals("Folder", StringComparison.OrdinalIgnoreCase))
    builder.Services.AddSingleton<Certificates.Web.Services.Mail.IMailSender, Certificates.Web.Services.Mail.FolderMailSender>();
else
    builder.Services.AddSingleton<Certificates.Web.Services.Mail.IMailSender, Certificates.Web.Services.Mail.DisabledMailSender>();
builder.Services.AddScoped<Certificates.Web.Services.Mail.MailQueue>();
builder.Services.AddScoped<Certificates.Web.Services.Mail.MailProcessor>();
if (!mailMode.Equals("Off", StringComparison.OrdinalIgnoreCase))
    builder.Services.AddHostedService<Certificates.Web.Services.Mail.MailWorker>();

builder.Services.AddControllersWithViews(o => o.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.LoginPath = "/Account/Login";
        o.LogoutPath = "/Account/Logout";
        o.AccessDeniedPath = "/Account/Denied";
        o.Cookie.Name = "Certificates.Auth";
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Lax;
        o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        o.ExpireTimeSpan = TimeSpan.FromHours(10);
        o.SlidingExpiration = true;
        // A user an admin has deactivated, or whose admin rights or branch changed, is signed out on the next request.
        o.Events.OnValidatePrincipal = async ctx =>
        {
            var idText = ctx.Principal?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
            var db = ctx.HttpContext.RequestServices.GetRequiredService<CertificatesDbContext>();
            var user = int.TryParse(idText, out var id)
                ? await db.Users.AsNoTracking().Where(u => u.Id == id).Select(u => new { u.IsActive, u.IsAdmin, u.BranchId }).SingleOrDefaultAsync()
                : null;
            var claimsAdmin = ctx.Principal!.IsInRole("Admin");
            var claimsBranch = ctx.Principal.FindFirst(BranchScope.ClaimType)?.Value;
            if (user is null || !user.IsActive || user.IsAdmin != claimsAdmin || user.BranchId?.ToString() != claimsBranch)
            {
                ctx.RejectPrincipal();
                await ctx.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            }
        };
    });

// Every page needs a login unless marked [AllowAnonymous] (login page and the public QR verify page).
builder.Services.AddAuthorization(o =>
{
    o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
    o.AddPolicy("Admin", p => p.RequireRole("Admin"));
    // Admins without a branch of their own: manage the branches themselves.
    o.AddPolicy("AllBranches", p => p.RequireAssertion(ctx => BranchScope.IsAllBranchesAdmin(ctx.User)));
});

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("login", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
    o.AddPolicy("verify", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
    app.UseHttpsRedirection();
}

// Static files are public (login page needs them). The app manifest gets its proper type, and the service worker
// is always checked for updates so a new version of the portal reaches installed apps.
var contentTypes = new Microsoft.AspNetCore.StaticFiles.FileExtensionContentTypeProvider();
contentTypes.Mappings[".webmanifest"] = "application/manifest+json";
app.UseStaticFiles(new StaticFileOptions
{
    ContentTypeProvider = contentTypes,
    OnPrepareResponse = ctx =>
    {
        if (ctx.File.Name is "sw.js" or "manifest.webmanifest")
            ctx.Context.Response.Headers.CacheControl = "no-cache";
    },
});
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute("default", "{controller=Certificates}/{action=Index}/{id?}");

await app.InitializeDatabaseAsync();
app.Run();
