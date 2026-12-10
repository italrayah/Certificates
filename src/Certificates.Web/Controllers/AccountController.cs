using System.Security.Claims;
using Certificates.Web.Models;
using Certificates.Web.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Certificates.Web.Controllers;

public sealed class AccountController(AccountService accounts) : Controller
{
    [HttpGet, AllowAnonymous]
    public IActionResult Login(string? returnUrl = null) => View(new LoginViewModel { ReturnUrl = returnUrl });

    [HttpPost, AllowAnonymous, EnableRateLimiting("login")]
    public async Task<IActionResult> Login(LoginViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            model.Error = "Enter user name and password.";
            model.Password = "";
            return View(model);
        }

        var user = await accounts.ValidateAsync(model.UserName, model.Password, ct);
        if (user is null)
        {
            model.Error = "Wrong user name or password.";
            model.Password = "";
            return View(model);
        }

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.UserName),
            new("display_name", user.DisplayName),
        };
        if (user.IsAdmin) claims.Add(new Claim(ClaimTypes.Role, "Admin"));
        if (user.BranchId is { } branchId) claims.Add(new Claim(BranchScope.ClaimType, branchId.ToString()));

        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme)));

        return Url.IsLocalUrl(model.ReturnUrl) ? LocalRedirect(model.ReturnUrl) : RedirectToAction("Index", "Certificates");
    }

    [HttpPost]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction(nameof(Login));
    }

    [HttpGet, AllowAnonymous]
    public IActionResult Denied() => View();

    [HttpGet]
    public IActionResult ChangePassword() => View(new ChangePasswordViewModel());

    [HttpPost]
    public async Task<IActionResult> ChangePassword(ChangePasswordViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid) return View(model);

        var userId = User.GetUserId();
        if (!await accounts.VerifyPasswordAsync(userId, model.CurrentPassword, ct))
        {
            ModelState.AddModelError(nameof(model.CurrentPassword), "The current password is wrong.");
            return View(model);
        }

        try
        {
            await accounts.SetPasswordAsync(userId, model.NewPassword, ct);
        }
        catch (InvalidOperationException ex)
        {
            ModelState.AddModelError(nameof(model.NewPassword), ex.Message);
            return View(model);
        }

        TempData["Success"] = "Your password has been changed.";
        return RedirectToAction("Index", "Certificates");
    }
}

public static class ClaimsExtensions
{
    public static int GetUserId(this ClaimsPrincipal user) =>
        int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new InvalidOperationException("Not signed in."));
}
