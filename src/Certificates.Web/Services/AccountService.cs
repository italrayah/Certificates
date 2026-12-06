using Certificates.Web.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Certificates.Web.Services;

/// <summary>Portal logins. Passwords are PBKDF2-hashed (ASP.NET Core PasswordHasher).</summary>
public sealed class AccountService(CertificatesDbContext db, TimeProvider time)
{
    public const int MinPasswordLength = 8;
    private static readonly PasswordHasher<AppUser> Hasher = new();
    private static readonly string DummyHash = Hasher.HashPassword(new AppUser(), Guid.NewGuid().ToString());

    public async Task<AppUser?> ValidateAsync(string userName, string password, CancellationToken ct)
    {
        var name = userName.Trim();
        var user = await db.Users.SingleOrDefaultAsync(u => u.UserName == name, ct);
        if (user is null || !user.IsActive)
        {
            Hasher.VerifyHashedPassword(new AppUser(), DummyHash, password); // same cost either way
            return null;
        }

        var result = Hasher.VerifyHashedPassword(user, user.PasswordHash, password);
        if (result == PasswordVerificationResult.Failed) return null;
        if (result == PasswordVerificationResult.SuccessRehashNeeded) user.PasswordHash = Hasher.HashPassword(user, password);

        user.LastLoginUtc = time.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        return user;
    }

    public async Task<AppUser> CreateAsync(string userName, string displayName, string password, bool isAdmin, CancellationToken ct)
    {
        CheckPassword(password);
        var name = userName.Trim();
        if (name.Length == 0) throw new InvalidOperationException("Enter a user name.");
        if (await db.Users.AnyAsync(u => u.UserName == name, ct)) throw new InvalidOperationException($"User name '{name}' is already taken.");

        var user = new AppUser
        {
            UserName = name,
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? name : displayName.Trim(),
            IsAdmin = isAdmin,
            CreatedUtc = time.GetUtcNow().UtcDateTime,
        };
        user.PasswordHash = Hasher.HashPassword(user, password);
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
        return user;
    }

    public async Task SetPasswordAsync(int userId, string password, CancellationToken ct)
    {
        CheckPassword(password);
        var user = await db.Users.SingleAsync(u => u.Id == userId, ct);
        user.PasswordHash = Hasher.HashPassword(user, password);
        await db.SaveChangesAsync(ct);
    }

    public async Task<bool> VerifyPasswordAsync(int userId, string password, CancellationToken ct)
    {
        var user = await db.Users.SingleAsync(u => u.Id == userId, ct);
        return Hasher.VerifyHashedPassword(user, user.PasswordHash, password) != PasswordVerificationResult.Failed;
    }

    public Task<bool> AnyUsersAsync(CancellationToken ct) => db.Users.AnyAsync(ct);

    private static void CheckPassword(string password)
    {
        if (string.IsNullOrEmpty(password) || password.Length < MinPasswordLength)
            throw new InvalidOperationException($"Password must be at least {MinPasswordLength} characters.");
    }
}
