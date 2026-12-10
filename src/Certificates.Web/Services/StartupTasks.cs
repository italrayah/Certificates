using Certificates.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Certificates.Web.Services;

public static class StartupTasks
{
    /// <summary>
    /// Applies EF migrations (Database:MigrateOnStartup, default true), adds the first certificate type when there
    /// are none, and creates the first admin from Seed:AdminUserName / Seed:AdminPassword when there are no users.
    /// </summary>
    public static async Task InitializeDatabaseAsync(this WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var config = sp.GetRequiredService<IConfiguration>();
        var logger = sp.GetRequiredService<ILoggerFactory>().CreateLogger("Startup");
        var db = sp.GetRequiredService<CertificatesDbContext>();

        if (config.GetValue("Database:MigrateOnStartup", true))
        {
            await db.Database.MigrateAsync();
            logger.LogInformation("Database migrations applied");
        }

        if (!await db.CertificateTypes.AnyAsync())
        {
            db.CertificateTypes.Add(new CertificateType
            {
                BranchId = Branch.MainId,
                NameEn = "Defensive Driving Course (Motorcycle)",
                NameAr = "دورة القيادة الدفاعية (للدراجة النارية)",
            });
            await db.SaveChangesAsync();
            logger.LogInformation("First certificate type added");
        }

        // Every branch needs its number counter (added with the branch; this only repairs a missing one).
        var certificates = sp.GetRequiredService<CertificateService>();
        foreach (var branchId in await db.Branches.Select(b => b.Id).ToListAsync())
            await certificates.EnsureCounterAsync(branchId, CancellationToken.None);

        var accounts = sp.GetRequiredService<AccountService>();
        if (await accounts.AnyUsersAsync(CancellationToken.None)) return;

        var userName = config["Seed:AdminUserName"];
        var password = config["Seed:AdminPassword"];
        if (string.IsNullOrWhiteSpace(userName) || string.IsNullOrWhiteSpace(password)
            || password.StartsWith("CHANGE-ME", StringComparison.OrdinalIgnoreCase))
        {
            // Never create an admin with the template's placeholder password.
            logger.LogWarning("No portal users exist. Set Seed:AdminUserName and a real Seed:AdminPassword (user-secrets or appsettings.Production.json) and restart.");
            return;
        }

        await accounts.CreateAsync(userName, config["Seed:AdminDisplayName"] ?? userName, password, isAdmin: true, branchId: null, CancellationToken.None);
        logger.LogInformation("First admin {UserName} created from Seed settings", userName);
    }
}
