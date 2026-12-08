using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using MySqlConnector;
using ChurchOrganizationSystem.Services;

namespace ChurchOrganizationSystem.Pages.Account;

public class ChangePasswordModel : PageModel
{
    private readonly IConfiguration _configuration;
    private readonly AuditService _audit;

    public ChangePasswordModel(IConfiguration configuration, AuditService audit)
    {
        _configuration = configuration;
        _audit = audit;
    }

    [BindProperty, Required]
    public string CurrentPassword { get; set; } = "";

    [BindProperty, Required, StringLength(100, MinimumLength = 10)]
    public string NewPassword { get; set; } = "";

    [BindProperty, Required, Compare(nameof(NewPassword))]
    public string ConfirmPassword { get; set; } = "";

    public string? ErrorMessage { get; set; }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid)
            return Page();

        var userIdText = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(userIdText, out var userId))
            return Challenge();

        string connectionString = _configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("DefaultConnection was not found.");
        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync();

        const string selectSql = "SELECT password_hash FROM users WHERE user_id=@id AND is_active=1;";
        await using var select = new MySqlCommand(selectSql, connection);
        select.Parameters.AddWithValue("@id", userId);
        var storedHash = Convert.ToString(await select.ExecuteScalarAsync());
        if (string.IsNullOrEmpty(storedHash))
            return Challenge();

        var hasher = new PasswordHasher<ChangePasswordModel>();
        if (hasher.VerifyHashedPassword(this, storedHash, CurrentPassword) == PasswordVerificationResult.Failed)
        {
            ErrorMessage = "The current password is incorrect.";
            return Page();
        }

        var newHash = hasher.HashPassword(this, NewPassword);
        const string updateSql = """
            UPDATE users
            SET password_hash = @hash, security_stamp = @securityStamp
            WHERE user_id = @id AND is_active = 1;
            """;
        await using var update = new MySqlCommand(updateSql, connection);
        update.Parameters.AddWithValue("@hash", newHash);
        update.Parameters.AddWithValue("@securityStamp", Guid.NewGuid().ToString("N"));
        update.Parameters.AddWithValue("@id", userId);
        if (await update.ExecuteNonQueryAsync() != 1)
            return NotFound();

        await _audit.WriteAsync("Account", "Change Password", "The signed-in user changed their password.", userId.ToString());
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        TempData["Message"] = "Your password has been changed. Please sign in again.";
        return RedirectToPage("/Account/Login");
    }
}