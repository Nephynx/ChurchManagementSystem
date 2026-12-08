using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Hosting;
using MySqlConnector;
using ChurchOrganizationSystem.Services;

namespace ChurchOrganizationSystem.Pages.Account;

public class UserAccountRow
{
    public int UserId { get; set; }
    public string Username { get; set; } = "";
    public string FullName { get; set; } = "";
    public string Role { get; set; } = "";
    public bool IsActive { get; set; }
    public bool IsBuiltInDemoAccount { get; set; }
}

[Authorize(Policy = "UserAccountManagement")]
public class UsersModel : PageModel
{
    public static readonly string[] AllowedRoles =
    [
        "Admin", "Membership Officer", "Activity Coordinator",
        "Attendance Officer", "Finance Officer", "Event Coordinator",
        "Management"
    ];

    private readonly IConfiguration _configuration;
    private readonly AuditService _audit;
    private readonly IWebHostEnvironment _environment;

    public UsersModel(
        IConfiguration configuration,
        AuditService audit,
        IWebHostEnvironment environment)
    {
        _configuration = configuration;
        _audit = audit;
        _environment = environment;
    }

    public List<UserAccountRow> Users { get; set; } = [];
    public bool PreserveDemoAccounts =>
        _environment.IsDevelopment()
        || (_environment.IsEnvironment("Demo")
            && _configuration.GetValue<bool>("DemoAccounts:Enabled"));
    [BindProperty] public string FullName { get; set; } = "";
    [BindProperty] public string Username { get; set; } = "";
    [BindProperty] public string Password { get; set; } = "";
    [BindProperty] public string Role { get; set; } = "Membership Officer";

    private string ConnectionString => _configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("DefaultConnection was not found.");

    public async Task OnGetAsync() => await LoadUsersAsync();

    public async Task<IActionResult> OnPostCreateAsync()
    {
        FullName = FullName.Trim();
        Username = Username.Trim();
        var roles = AllowedRoles;

        if (FullName.Length is < 2 or > 150)
            ModelState.AddModelError(nameof(FullName), "Enter a valid full name.");
        if (Username.Length is < 4 or > 50 || Username.Any(char.IsWhiteSpace))
            ModelState.AddModelError(nameof(Username), "Username must be 4–50 characters without spaces.");
        if (Password.Length < 10)
            ModelState.AddModelError(nameof(Password), "Password must be at least 10 characters.");
        if (!roles.Contains(Role))
            ModelState.AddModelError(nameof(Role), "Choose a valid role.");

        if (!ModelState.IsValid)
        {
            await LoadUsersAsync();
            return Page();
        }

        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using (var check = new MySqlCommand("SELECT COUNT(*) FROM users WHERE username=@u;", connection))
        {
            check.Parameters.AddWithValue("@u", Username);
            if (Convert.ToInt32(await check.ExecuteScalarAsync()) > 0)
            {
                ModelState.AddModelError(nameof(Username), "Username already exists.");
                await LoadUsersAsync();
                return Page();
            }
        }

        var hash = new PasswordHasher<UsersModel>().HashPassword(this, Password);
        const string sql = """
            INSERT INTO users (username, full_name, password_hash, role, is_active, created_at)
            VALUES (@username, @name, @hash, @role, 1, CURRENT_TIMESTAMP);
            """;
        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@username", Username);
        command.Parameters.AddWithValue("@name", FullName);
        command.Parameters.AddWithValue("@hash", hash);
        command.Parameters.AddWithValue("@role", Role);
        await command.ExecuteNonQueryAsync();
        await _audit.WriteChangeAsync(
            "User Management",
            "Create User",
            $"Created {Role} account '{Username}'.",
            command.LastInsertedId.ToString(),
            null,
            new
            {
                Username,
                FullName,
                Role,
                IsActive = true
            });
        TempData["Message"] = "User account created.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostToggleAsync(int id)
    {
        if (id.ToString() == User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value)
        {
            TempData["Message"] = "You cannot deactivate your own account.";
            return RedirectToPage();
        }

        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();
        string username;
        bool wasActive;
        await using (var read = new MySqlCommand(
            "SELECT username, is_active FROM users WHERE user_id=@id;",
            connection))
        {
            read.Parameters.AddWithValue("@id", id);
            await using var reader = await read.ExecuteReaderAsync();
            if (!await reader.ReadAsync())
                return NotFound();
            username = reader.GetString("username");
            wasActive = reader.GetBoolean("is_active");
        }

        if (PreserveDemoAccounts
            && wasActive
            && LoginModel.IsBuiltInDemoAccount(username))
        {
            TempData["Message"] = "Demo accounts must remain active.";
            return RedirectToPage();
        }

        const string updateSql = """
            UPDATE users
            SET is_active = IF(is_active = 1, 0, 1),
                security_stamp = @securityStamp
            WHERE user_id = @id;
            """;
        await using var update = new MySqlCommand(updateSql, connection);
        update.Parameters.AddWithValue("@securityStamp", Guid.NewGuid().ToString("N"));
        update.Parameters.AddWithValue("@id", id);
        await update.ExecuteNonQueryAsync();
        await _audit.WriteChangeAsync(
            "User Management",
            "Toggle Account",
            $"Toggled active status for user ID {id}.",
            id.ToString(),
            new { IsActive = wasActive },
            new { IsActive = !wasActive });
        TempData["Message"] = "Account status updated.";
        return RedirectToPage();
    }

    private async Task LoadUsersAsync()
    {
        Users.Clear();
        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();
        const string sql = """
            SELECT user_id, username, full_name, role, is_active
            FROM users ORDER BY username;
            """;
        await using var command = new MySqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var username = reader.GetString("username");
            Users.Add(new UserAccountRow
            {
                UserId = reader.GetInt32("user_id"),
                Username = username,
                FullName = reader.GetString("full_name"),
                Role = reader.GetString("role"),
                IsActive = reader.GetBoolean("is_active"),
                IsBuiltInDemoAccount = LoginModel.IsBuiltInDemoAccount(username)
            });
        }
    }
}
