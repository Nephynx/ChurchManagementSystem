using System.Security.Claims;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using MySqlConnector;
using ChurchOrganizationSystem.Services;

namespace ChurchOrganizationSystem.Pages.Account.Users;

[Authorize(Policy = "UserAccountManagement")]
public class EditModel : PageModel
{
    private readonly IConfiguration _configuration;
    private readonly AuditService _audit;
    private readonly IWebHostEnvironment _environment;

    public EditModel(
        IConfiguration configuration,
        AuditService audit,
        IWebHostEnvironment environment)
    {
        _configuration = configuration;
        _audit = audit;
        _environment = environment;
    }

    [BindProperty, Required, StringLength(150, MinimumLength = 2)]
    public string FullName { get; set; } = "";

    [BindProperty, Required, StringLength(50, MinimumLength = 4)]
    public string Username { get; set; } = "";

    [BindProperty, Required]
    public string Role { get; set; } = "Membership Officer";

    [BindProperty]
    public string? NewPassword { get; set; }

    [BindProperty]
    public string? ConfirmPassword { get; set; }

    private string ConnectionString =>
        _configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("DefaultConnection was not found.");

    private bool PreserveDemoAccounts =>
        _environment.IsDevelopment()
        || (_environment.IsEnvironment("Demo")
            && _configuration.GetValue<bool>("DemoAccounts:Enabled"));

    public async Task<IActionResult> OnGetAsync(int id)
    {
        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();

        await using var command = new MySqlCommand(
            "SELECT username, full_name, role FROM users WHERE user_id = @id;",
            connection);
        command.Parameters.AddWithValue("@id", id);

        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
            return NotFound();

        Username = reader.GetString("username");
        FullName = reader.GetString("full_name");
        Role = reader.GetString("role");

        if (IsProtectedDemoAccount(Username))
        {
            TempData["Message"] = "Built-in demo accounts cannot be edited in this environment.";
            return RedirectToPage("/Account/Users");
        }

        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id)
    {
        FullName = (FullName ?? "").Trim();
        Username = (Username ?? "").Trim();
        var hasNewPassword = !string.IsNullOrEmpty(NewPassword);

        if (Username.Any(char.IsWhiteSpace))
            ModelState.AddModelError(nameof(Username), "Username cannot contain spaces.");
        if (!UsersModel.AllowedRoles.Contains(Role))
            ModelState.AddModelError(nameof(Role), "Choose a valid role.");
        if (hasNewPassword && NewPassword!.Length < 10)
            ModelState.AddModelError(nameof(NewPassword), "Password must be at least 10 characters.");
        if (hasNewPassword && NewPassword != ConfirmPassword)
            ModelState.AddModelError(nameof(ConfirmPassword), "Passwords do not match.");
        if (!hasNewPassword && !string.IsNullOrEmpty(ConfirmPassword))
            ModelState.AddModelError(nameof(ConfirmPassword), "Enter a new password first.");

        var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (id.ToString() == currentUserId
            && User.IsInRole("Admin")
            && Role != "Admin")
            ModelState.AddModelError(nameof(Role), "You cannot remove your own administrator role.");
        if (id.ToString() == currentUserId
            && User.IsInRole("Membership Officer")
            && Role != "Membership Officer")
            ModelState.AddModelError(nameof(Role), "You cannot change your own account role.");

        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();

        string previousUsername;
        string previousFullName;
        string previousRole;
        await using (var read = new MySqlCommand(
            "SELECT username, full_name, role FROM users WHERE user_id = @id;",
            connection))
        {
            read.Parameters.AddWithValue("@id", id);
            await using var reader = await read.ExecuteReaderAsync();
            if (!await reader.ReadAsync())
                return NotFound();

            previousUsername = reader.GetString("username");
            previousFullName = reader.GetString("full_name");
            previousRole = reader.GetString("role");
        }

        if (IsProtectedDemoAccount(previousUsername))
        {
            TempData["Message"] = "Built-in demo accounts cannot be edited in this environment.";
            return RedirectToPage("/Account/Users");
        }

        if (!ModelState.IsValid)
            return Page();

        string? passwordHash = null;
        if (hasNewPassword)
        {
            passwordHash = new PasswordHasher<EditModel>().HashPassword(this, NewPassword!);
        }

        await using (var check = new MySqlCommand(
            "SELECT COUNT(*) FROM users WHERE username = @username AND user_id <> @id;",
            connection))
        {
            check.Parameters.AddWithValue("@username", Username);
            check.Parameters.AddWithValue("@id", id);
            if (Convert.ToInt32(await check.ExecuteScalarAsync()) > 0)
            {
                ModelState.AddModelError(nameof(Username), "Username already exists.");
                return Page();
            }
        }

        const string updateSql = """
            UPDATE users
            SET username = @username,
                full_name = @fullName,
                role = @role,
                password_hash = COALESCE(@passwordHash, password_hash),
                security_stamp = @securityStamp
            WHERE user_id = @id;
            """;
        await using var update = new MySqlCommand(updateSql, connection);
        update.Parameters.AddWithValue("@username", Username);
        update.Parameters.AddWithValue("@fullName", FullName);
        update.Parameters.AddWithValue("@role", Role);
        update.Parameters.AddWithValue("@passwordHash", (object?)passwordHash ?? DBNull.Value);
        update.Parameters.AddWithValue("@securityStamp", Guid.NewGuid().ToString("N"));
        update.Parameters.AddWithValue("@id", id);
        if (await update.ExecuteNonQueryAsync() != 1)
            return NotFound();

        await _audit.WriteChangeAsync(
            "User Management",
            "Edit User",
            $"Updated account '{Username}'.",
            id.ToString(),
            new { Username = previousUsername, FullName = previousFullName, Role = previousRole },
            new { Username, FullName, Role, PasswordChanged = hasNewPassword });

        TempData["Message"] = "User account updated.";
        return RedirectToPage("/Account/Users");
    }

    private bool IsProtectedDemoAccount(string username) =>
        PreserveDemoAccounts && LoginModel.IsBuiltInDemoAccount(username);
}
