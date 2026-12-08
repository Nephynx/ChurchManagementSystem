using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using ChurchOrganizationSystem.Services;

namespace ChurchOrganizationSystem.Pages.Account;

public class LogoutModel : PageModel
{
    private readonly AuditService _audit;
    public LogoutModel(AuditService audit) => _audit = audit;

    public async Task<IActionResult> OnPostAsync()
    {
        var username = User.Identity?.Name ?? "Unknown";
        await _audit.WriteAsync("Account", "Logout", $"User '{username}' logged out.");
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToPage("Login");
    }
}
